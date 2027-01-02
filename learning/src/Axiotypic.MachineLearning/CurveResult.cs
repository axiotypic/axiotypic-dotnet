// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Runtime.InteropServices;

namespace Axiotypic.MachineLearning;

/// <summary>Scores on the same test splits at each setting or training fraction. No winner is chosen.</summary>
/// <typeparam name="TSetting">The setting or requested training fraction.</typeparam>
/// <typeparam name="TModel">The type of each optional fitted model.</typeparam>
public sealed class CurveResult<TSetting, TModel>
{
    private readonly LabelRule? _labels;

    internal CurveResult(ulong seed, CurvePoint<TSetting, TModel>[] points, LabelRule? labels)
    {
        _labels = labels;
        Seed = seed;
        Points = ImmutableCollectionsMarshal.AsImmutableArray(points);
    }

    /// <summary>Gets the label that the scored probabilities are about, or null unless the plan is a classifier for two
    /// labels.</summary>
    /// <remarks>Scores count this label as 1 and the other as 0. Every point has the same two labels, but a setting can
    /// change the threshold.</remarks>
    public double? PositiveLabel => _labels?.PositiveLabel;

    /// <summary>Gets the other label, or null unless the plan is a classifier for two labels.</summary>
    public double? NegativeLabel => _labels?.NegativeLabel;

    /// <summary>Gets the seed for replaying the settings, splits, subsets and fits.</summary>
    public ulong Seed { get; }

    /// <summary>Gets the points in draw order for a validation curve or increasing fraction for a learning curve.</summary>
    public IReadOnlyList<CurvePoint<TSetting, TModel>> Points { get; }
}
