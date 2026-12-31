// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Statistics.Modeling.Tables;

namespace Axiotypic.Statistics.Categorical;

/// <summary>Fitted counts whose margins equal the given ones, where those margins force some possible cells to zero.</summary>
/// <remarks>
/// The fit leaves out the forced zeros and fits the same model to the other cells. The counts equal those of an
/// <see cref="ExtendedTableFit"/> for any table with these margins. The margins do not determine a deviance or a likelihood, so
/// this type has none.
/// </remarks>
public sealed class ExtendedMarginFit
{
    private readonly double[] _means;

    internal ExtendedMarginFit(MarginProblem problem, IpfOptions options, SupportResult.Found support, long bytes,
        int nominalRank, int faceRank, double[] means, SweepDiagnostics diagnostics)
    {
        Problem = problem;
        Options = options;
        Support = support;
        EstimatedWorkspaceBytes = bytes;
        NominalRank = nominalRank;
        FaceRank = faceRank;
        _means = means;
        Diagnostics = diagnostics;
    }

    /// <summary>Gets the original request. Its support has only the impossible cells.</summary>
    public MarginProblem Problem { get; }

    /// <summary>Gets the requested controls.</summary>
    public IpfOptions Options { get; }

    /// <summary>Gets the proof of which possible cells have a fitted count of zero.</summary>
    public SupportResult.Found Support { get; }

    /// <summary>Gets the estimated buffer size for both models and the fit, in bytes.</summary>
    /// <remarks>The search for forced zeros ends before these buffers exist. It has its own estimate.</remarks>
    public long EstimatedWorkspaceBytes { get; }

    /// <summary>Gets the number of independent parameters for all the possible cells, including the intercept.</summary>
    public int NominalRank { get; }

    /// <summary>Gets the number of independent parameters for the cells with positive fitted counts.</summary>
    /// <remarks>This uses <see cref="Regression.DesignRank.DefaultTolerance"/>.</remarks>
    public int FaceRank { get; }

    /// <summary>Gets the number of possible cells less <see cref="NominalRank"/>.</summary>
    public int NominalDegreesOfFreedom => Problem.PossibleCells - NominalRank;

    /// <summary>Gets the number of cells with positive fitted counts less <see cref="FaceRank"/>.</summary>
    public int FaceDegreesOfFreedom => Problem.PossibleCells - Support.ForcedZeros.Length - FaceRank;

    /// <summary>Gets the fitted counts in full table order. They are zero in forced zeros and in impossible cells.</summary>
    public ReadOnlySpan<double> FittedCounts => _means;

    /// <summary>Gets the margin errors after each sweep over the cells with positive fitted counts.</summary>
    public SweepDiagnostics Diagnostics { get; }

    /// <summary>Normalizes across the specified axis in full cell order. A profile with no positive fitted count gives NaN.
    /// </summary>
    /// <remarks>Use the axis object from <see cref="MarginProblem.Axes"/>.</remarks>
    /// <exception cref="ArgumentException">The axis is not one of those objects.</exception>
    public double[] ConditionalProbabilities(TableAxis axis) => TableProbabilities.ForAllLevels(Problem.Axes, _means, axis);

    /// <summary>Gets the probability of one event key in the order of the complementary axes.</summary>
    /// <exception cref="ArgumentException">The axis is not from the request, or the key is not one of its levels.</exception>
    public double[] ConditionalProbabilities<T>(TableAxis axis, T eventKey) where T : notnull, IEquatable<T> =>
        TableProbabilities.ForEvent(Problem.Axes, _means, axis, eventKey);
}
