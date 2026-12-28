// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.MachineLearning;

/// <summary>A selection or nested evaluation together with the settings tried, in candidate order.</summary>
/// <typeparam name="TSettings">The settings used to construct one plan.</typeparam>
/// <typeparam name="TResult">The report from comparing the plans or evaluating their selection.</typeparam>
public sealed class SearchResult<TSettings, TResult>
{
    internal SearchResult(ulong seed, IReadOnlyList<TSettings> settings, TResult result)
    {
        Seed = seed;
        Settings = settings;
        Result = result;
    }

    /// <summary>Gets the run seed for replaying the settings, partitions and fits.</summary>
    public ulong Seed { get; }

    /// <summary>Gets the settings by zero-based candidate index, shared by every outer fold in nested evaluation.</summary>
    public IReadOnlyList<TSettings> Settings { get; }

    /// <summary>Gets the same report that comparing the corresponding list of plans would give.</summary>
    public TResult Result { get; }
}
