// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Statistics.Modeling.Tables;

namespace Axiotypic.Statistics.Categorical;

/// <summary>The fitted counts of a log-linear model whose margins equal the given ones.</summary>
/// <remarks>
/// Different tables can have the same margins. They have the same fitted counts, but not the same residuals, deviance, Pearson
/// statistic or likelihood, so this type has none of those. If you have the cells, use <see cref="LogLinear"/>.
/// </remarks>
public sealed class MarginFit
{
    private readonly double[] _means;

    internal MarginFit(MarginProblem problem, IpfOptions options, long bytes, int rank, double[] means,
        SweepDiagnostics diagnostics)
    {
        Problem = problem;
        Options = options;
        EstimatedWorkspaceBytes = bytes;
        Rank = rank;
        _means = means;
        Diagnostics = diagnostics;
    }

    /// <summary>Gets the request, with the axes, margins, support and offset.</summary>
    public MarginProblem Problem { get; }

    /// <summary>Gets the requested controls.</summary>
    public IpfOptions Options { get; }

    /// <summary>Gets the estimated buffer size used for admission, in bytes.</summary>
    public long EstimatedWorkspaceBytes { get; }

    /// <summary>Gets the number of independent parameters of the log means, including the intercept.</summary>
    /// <remarks>This uses <see cref="Regression.DesignRank.DefaultTolerance"/>, unless the possible cells are every combination
    /// of some levels. The rank then comes from a formula.</remarks>
    public int Rank { get; }

    /// <summary>Gets the number of possible cells less the rank.</summary>
    public int DegreesOfFreedom => Problem.PossibleCells - Rank;

    /// <summary>Gets the fitted counts in full table order, zero in impossible cells.</summary>
    public ReadOnlySpan<double> FittedCounts => _means;

    /// <summary>Gets the margin errors after each sweep.</summary>
    public SweepDiagnostics Diagnostics { get; }

    /// <summary>Normalizes across the specified axis in full cell order. A profile with no possible cell gives NaN.</summary>
    /// <remarks>Use the axis object from <see cref="MarginProblem.Axes"/>.</remarks>
    /// <exception cref="ArgumentException">The axis is not one of those objects.</exception>
    public double[] ConditionalProbabilities(TableAxis axis) => TableProbabilities.ForAllLevels(Problem.Axes, _means, axis);

    /// <summary>Gets the probability of one event key in the order of the complementary axes.</summary>
    /// <exception cref="ArgumentException">The axis is not from the request, or the key is not one of its levels.</exception>
    public double[] ConditionalProbabilities<T>(TableAxis axis, T eventKey) where T : notnull, IEquatable<T> =>
        TableProbabilities.ForEvent(Problem.Axes, _means, axis, eventKey);
}
