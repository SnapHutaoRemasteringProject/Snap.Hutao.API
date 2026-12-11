// Copyright (c) DGP Studio. All rights reserved.
// Licensed under the MIT license.

using Snap.Hutao.API.Model.Context;
using Snap.Hutao.API.Model.Entity;
using Snap.Hutao.API.Model.Entity.Unlocker;
using Snap.Hutao.API.Model.Response;
using Snap.Hutao.API.Model.Static;
using Snap.Hutao.API.Option;
using Swashbuckle.AspNetCore.Annotations;
using System.Buffers.Binary;

namespace Snap.Hutao.API.Controller;

[ApiController]
[Route("")]
[ApiExplorerSettings(GroupName = "Misc")]
public class APIController : ControllerBase
{
    private const string QualityHeader = "x-hutao-quality";
    private const string HighQualityValue = "High";

    private static readonly TimeSpan StaticSizeFetchTimeout = TimeSpan.FromSeconds(10);

    private readonly AppOptions appOptions;
    private readonly AppDbContext appDbContext;
    private readonly IHttpClientFactory httpClientFactory;
    private readonly ILogger<APIController> logger;

    public APIController(AppOptions appOptions, AppDbContext appDbContext, IHttpClientFactory httpClientFactory, ILogger<APIController> logger)
    {
        this.appOptions = appOptions;
        this.appDbContext = appDbContext;
        this.httpClientFactory = httpClientFactory;
        this.logger = logger;
    }

    [HttpGet("git-repository/all")]
    [SwaggerOperation(
        Summary = "Returns the registered Git repositories",
        Description = """
            Returns every Git repository entry known to the server.

            Query fields:
            - name: optional; when present only repositories whose name contains it are returned.

            Response data fields:
            - name: the repository name.
            - friendly_name: the display name of the repository.
            - https_url: the HTTPS clone URL.
            - web_url: the browsable web URL.
            - type: the repository category.

            Caller notes:
            - An omitted name returns the complete list.
            - The result is not paginated, so cache it on the caller side if it is requested often.
            """)]
    public async Task<IActionResult> GetAllGitRepositories([FromQuery] string? name = null)
    {
        IQueryable<GitRepository> query = appDbContext.GitRepositories;

        if (!string.IsNullOrEmpty(name))
        {
            query = query.Where(r => r.Name.Contains(name));
        }

        List<GitRepository> gitRepositories = await query
            .ToListAsync()
            .ConfigureAwait(false);

        return Response<List<GitRepository>>.Success("OK", gitRepositories);
    }

    [HttpGet("static/raw/{category}/{fileName}")]
    [SwaggerOperation(
        Summary = "Redirects to a raw static image",
        Description = """
            Redirects to the static image host with a 302 response.

            Request fields:
            - category: the image category, for example AvatarIcon.
            - fileName: the image file name, for example UI_AvatarIcon_Ayaka.png.

            Caller notes:
            - Send x-hutao-quality: High to receive the compressed image. Any other value,
              or an omitted header, returns the original image.
            - The response target depends on that header, so cache the images themselves,
              never the redirect.
            """)]
    public IActionResult GetImage(string category, string fileName)
    {
        string baseUrl = IsHighQualityRequested()
            ? appOptions.GetLowRawBaseUrl()
            : appOptions.GetRawBaseUrl();

        return RedirectStatic(baseUrl, category, fileName);
    }

    [HttpGet("static/zip/{fileName}")]
    [SwaggerOperation(
        Summary = "Redirects to a static resource archive",
        Description = """
            Redirects to the static archive host with a 302 response.

            Request fields:
            - fileName: the archive name ending in .zip, for example ItemIcon.zip.

            Caller notes:
            - Send x-hutao-quality: High to receive the compressed archive. Any other value,
              or an omitted header, returns the original archive.
            - Client versions that predate the quality option keep receiving the original
              archive because they do not send the header.
            """)]
    public IActionResult GetZip(string fileName)
    {
        string baseUrl = IsHighQualityRequested()
            ? appOptions.GetLowZipBaseUrl()
            : appOptions.GetZipBaseUrl();

        return RedirectStatic(baseUrl, fileName);
    }

    [HttpGet("static/metadata/GenshinMetadata.{lang}.hutaobin")]
    [SwaggerOperation(
        Summary = "Redirects to a localized Genshin metadata bundle",
        Description = """
            Redirects to the static metadata host with a 302 response.

            Request fields:
            - lang: the locale name of the bundle, for example CHS or EN.

            Caller notes:
            - The value of lang must match the published file name exactly.
            - The bundle itself is served by the static host; only the redirect is produced here.
            """)]
    public IActionResult GetGenshinMetadata(string lang)
    {
        string fileName = $"GenshinMetadata.{Uri.EscapeDataString(lang)}.hutaobin";
        return RedirectMetadata(fileName);
    }

    [HttpGet("static/metadata/GenshinMetadata.hutaobin")]
    [SwaggerOperation(
        Summary = "Redirects to the combined Genshin metadata bundle",
        Description = """
            Redirects to the static metadata host with a 302 response.

            Caller notes:
            - This bundle contains every locale and is much larger than a localized bundle,
              so a normal client start should use a localized bundle instead.
            - This path has no lang segment and is routed separately from the localized route.
            """)]
    public IActionResult GetGenshinMetadataBundle()
    {
        return RedirectMetadata("GenshinMetadata.hutaobin");
    }

    [HttpGet("static/size")]
    [SwaggerOperation(
        Summary = "Returns the download size of the static resource archives",
        Description = """
            Returns the size manifest published next to the static files.

            Response data fields:
            - original_full: original quality with the full archive set.
            - original_minimum: original quality with the reduced archive set.
            - tiny_full: compressed quality with the full archive set.
            - tiny_minimum: compressed quality with the reduced archive set.

            Caller notes:
            - All sizes are in bytes.
            - A manifest that has not been published yet yields zeros, so callers must
              tolerate a 0 B result.
            """)]
    public async Task<IActionResult> GetSize(CancellationToken token)
    {
        string sizeUrl = appOptions.GetStaticSizeUrl();

        using CancellationTokenSource timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(token);
        timeoutCts.CancelAfter(StaticSizeFetchTimeout);

        try
        {
            using HttpClient httpClient = httpClientFactory.CreateClient();
            using HttpResponseMessage response = await httpClient
                .GetAsync(sizeUrl, HttpCompletionOption.ResponseHeadersRead, timeoutCts.Token)
                .ConfigureAwait(false);

            if (response.IsSuccessStatusCode)
            {
                StaticResourceSizeInformation? information = await response.Content
                    .ReadFromJsonAsync<StaticResourceSizeInformation>(timeoutCts.Token)
                    .ConfigureAwait(false);

                if (information is not null)
                {
                    return Response<StaticResourceSizeInformation>.Success("OK", information);
                }

                logger.LogWarning("The static resource size manifest {Url} contains no usable data.", sizeUrl);
            }
            else
            {
                logger.LogWarning("Fetching the static resource size manifest {Url} returned {StatusCode}.", sizeUrl, (int)response.StatusCode);
            }
        }
        catch (Exception ex) when (ex is HttpRequestException or OperationCanceledException or JsonException)
        {
            logger.LogWarning(ex, "Fetching the static resource size manifest {Url} failed.", sizeUrl);
        }

        // Keep the endpoint usable while the manifest is not published yet.
        return Response<StaticResourceSizeInformation>.Success("OK", new StaticResourceSizeInformation());
    }

    [HttpGet("mgnt/am-i-banned")]
    [SwaggerOperation(
        Summary = "Checks whether the current game UID is banned",
        Description = """
            Returns the ban state for the UID encoded in the x-hutao-island-identifier header.

            Request fields:
            - x-hutao-island-identifier: base64 of the client-generated UID identifier.
              Both the legacy UTF-16 encoding and the newer transformed encoding are accepted.

            Response data fields:
            - retcode: 0 when the UID is not banned; BannedUid when it is.
            - message: the ban reason when the UID is banned.

            Caller notes:
            - The header must be present and decode to a 9-digit or longer game UID.
            - The result reflects the current database state, so do not cache it long-term.
            """)]
    public IActionResult CheckIfBanned()
    {
        if (!HttpContext.Request.Headers.TryGetValue("x-hutao-island-identifier", out var identifier)
            || !TryDecodeIslandIdentifier(identifier.ToString(), out string uid))
        {
            return Response<object>.Fail(ReturnCode.InvalidUploadData, "Invalid UID");
        }

        UnlockerBanned? banned = appDbContext.UnlockerBanned.FirstOrDefault(item => item.Uid == uid);
        if (banned is not null)
        {
            return Response<object>.Fail(ReturnCode.BannedUid, banned.Reason);
        }

        return Response<object>.Success("OK");
    }

    [HttpGet("ip")]
    public async Task<IActionResult> GetIpInformation()
    {
        string? ipAddress = HttpContext.Connection.RemoteIpAddress?.ToString();
        ipAddress ??= "Unknown";

        string division = "Unknown";
        if (!IsLocalIp(ipAddress))
        {
            try
            {
                using HttpClient httpClient = httpClientFactory.CreateClient();
                string url = $"http://ip-api.com/json/{ipAddress}?fields=status,country,regionName,city";
                HttpResponseMessage response = await httpClient.GetAsync(url).ConfigureAwait(false);
                if (response.IsSuccessStatusCode)
                {
                    string json = await response.Content.ReadAsStringAsync().ConfigureAwait(false);
                    using JsonDocument doc = JsonDocument.Parse(json);
                    JsonElement root = doc.RootElement;
                    if (root.TryGetProperty("status", out JsonElement status) && status.GetString() == "success")
                    {
                        if (root.TryGetProperty("city", out JsonElement city))
                        {
                            division = city.GetString() ?? "Unknown";
                        }
                    }
                }
            }
            catch
            {
            }
        }

        var ipInfo = new IPInformation
        {
            Ip = ipAddress,
            Division = division,
        };

        return Response<IPInformation>.Success("OK", ipInfo);
    }

    [HttpGet("ips")]
    public string GetIpString()
    {
        string? ipAddress = HttpContext.Connection.RemoteIpAddress?.ToString();

        return ipAddress ?? "Unknown";
    }

    private static bool TryDecodeIslandIdentifier(string identifier, out string uid)
    {
        uid = string.Empty;

        byte[] data;
        try
        {
            data = Convert.FromBase64String(identifier);
        }
        catch (FormatException)
        {
            return false;
        }

        // Legacy clients send the UID as raw UTF-16LE code units.
        string legacy = Encoding.Unicode.GetString(data);
        if (IsGameUid(legacy))
        {
            uid = legacy;
            return true;
        }

        // New clients XOR every UTF-16 code unit with a key whose low byte is fixed to 0x9B,
        // then rotate the result right by 12 bits. Game UIDs are ASCII digits, so the
        // unknown high byte of the key cancels out and only the low byte needs restoring.
        if (data.Length is >= 18 and <= 64 && data.Length % 2 is 0)
        {
            Span<char> chars = stackalloc char[data.Length / 2];
            for (int i = 0; i < chars.Length; i++)
            {
                ushort value = BinaryPrimitives.ReadUInt16LittleEndian(data.AsSpan(i * 2, 2));
                ushort rotated = (ushort)((value << 12) | (value >> 4));
                chars[i] = (char)((rotated & 0xFF) ^ 0x9B);
            }

            string transformed = new(chars);
            if (IsGameUid(transformed))
            {
                uid = transformed;
                return true;
            }
        }

        return false;
    }

    private static bool IsGameUid(string value)
    {
        return value.Length >= 9 && value.All(char.IsAsciiDigit);
    }

    private static bool IsHighQuality(string value)
    {
        return string.Equals(value, HighQualityValue, StringComparison.OrdinalIgnoreCase);
    }

    private static bool IsLocalIp(string ip)
    {
        if (ip == "::1" || ip == "127.0.0.1")
        {
            return true;
        }

        if (ip.StartsWith("192.168.") || ip.StartsWith("10.") || ip.StartsWith("172.16."))
        {
            return true;
        }

        return false;
    }

    private bool IsHighQualityRequested()
    {
        if (Request.Headers.TryGetValue(QualityHeader, out var header) && IsHighQuality(header.ToString()))
        {
            return true;
        }

        // Query fallback keeps the choice testable without a custom header.
        return IsHighQuality(Request.Query["quality"].ToString());
    }

    private IActionResult RedirectStatic(string baseUrl, params string[] segments)
    {
        // The redirect target depends on a request header, so shared caches must not reuse
        // one variant for every caller.
        Response.Headers["Vary"] = QualityHeader;
        return Redirect($"{baseUrl}/{string.Join('/', segments)}");
    }

    private IActionResult RedirectMetadata(string fileName)
    {
        return Redirect($"{appOptions.GetMetadataBaseUrl()}/{fileName}");
    }
}
