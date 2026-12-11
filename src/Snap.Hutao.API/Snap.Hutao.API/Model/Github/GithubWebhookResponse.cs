// Copyright (c) DGP Studio. All rights reserved.
// Licensed under the MIT license.

namespace Snap.Hutao.API.Model.Github;

public sealed class GithubWebhookResponse
{
    [JsonPropertyName("message")]
    public string Message { get; set; } = default!;
}