// Copyright (c) DGP Studio. All rights reserved.
// Licensed under the MIT license.

namespace Snap.Hutao.API.Model.Github;

public sealed class Asset
{
    [JsonPropertyName("name")]
    public string Name { get; set; } = default!;

    [JsonPropertyName("browser_download_url")]
    public string BrowserDownloadUrl { get; set; } = default!;
}