// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Microsoft.Extensions.Options;

namespace Axiotypic.Cosmos.ChangeFeed.Tests;

/// <summary>
/// Gives the same options for every name, and does not validate them.
/// </summary>
internal sealed class FixedOptions(ChangeFeedHostOptions options) : IOptionsMonitor<ChangeFeedHostOptions>
{
    public ChangeFeedHostOptions CurrentValue => options;

    public ChangeFeedHostOptions Get(string? name)
    {
        return options;
    }

    public IDisposable? OnChange(Action<ChangeFeedHostOptions, string?> listener)
    {
        return null;
    }
}
