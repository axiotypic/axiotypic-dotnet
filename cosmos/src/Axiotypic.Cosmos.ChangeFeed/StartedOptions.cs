// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Cosmos.ChangeFeed;

/// <summary>
/// Holds the options that a processor started with, for its health check. It is a singleton whose key is the processor
/// name.
/// </summary>
internal sealed class StartedOptions
{
    private volatile ChangeFeedHostOptions? _value;

    /// <summary>
    /// Gets or sets the host's own copy of the options, or null before the host starts. Do not change the copy.
    /// </summary>
    public ChangeFeedHostOptions? Value
    {
        get => _value;
        set => _value = value;
    }
}
