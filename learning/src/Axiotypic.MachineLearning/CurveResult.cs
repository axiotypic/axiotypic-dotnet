// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Runtime.InteropServices;

namespace Axiotypic.MachineLearning;

/// <summary>Scores on the same test splits at each setting or training fraction. No winner is chosen.</summary>
/// <typeparam name="TSetting">The setting or requested training fraction.</typeparam>
/// <typeparam name="TModel">The type of each optional fitted model.</typeparam>
public sealed class CurveResult<TSetting, TModel>
{
    internal CurveResult(ulong seed, CurvePoint<TSetting, TModel>[] points)
    {
        Seed = seed;
        Points = ImmutableCollectionsMarshal.AsImmutableArray(points);
    }

    /// <summary>Gets the seed for replaying the settings, splits, subsets and fits.</summary>
    public ulong Seed { get; }

    /// <summary>Gets the points in draw order for a validation curve or increasing fraction for a learning curve.</summary>
    public IReadOnlyList<CurvePoint<TSetting, TModel>> Points { get; }
}
