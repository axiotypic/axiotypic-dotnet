// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Cosmos.ChangeFeed;

/// <summary>
/// Holds the options that a processor's host started with, so that the health check uses the same ones. It is a keyed
/// singleton whose key is the processor name.
/// </summary>
internal sealed class ChangeFeedStartupOptions
{
    // The host sets it on one thread, and health checks read it on others.
    private volatile ChangeFeedHostOptions? _value;

    /// <summary>
    /// Gets or sets the host's own copy of the options, which nothing may change, or <see langword="null"/> if the
    /// host has not started.
    /// </summary>
    public ChangeFeedHostOptions? Value
    {
        get => _value;
        set => _value = value;
    }
}
