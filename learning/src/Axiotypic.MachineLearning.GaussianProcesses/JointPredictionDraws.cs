// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.MachineLearning.GaussianProcesses;

/// <summary>Independent draws, each containing the predictions for all queries together.</summary>
/// <remarks>Each draw uses one kernel and one variance scale for all queries, so a difference, a sum or an average within a
/// draw has the right uncertainty. Do not mix queries from different draws.</remarks>
public sealed class JointPredictionDraws
{
    private readonly double[] _values;
    private readonly int[] _candidates;
    private readonly double[] _varianceScales;

    internal JointPredictionDraws(double[] values, int[] candidates, double[] varianceScales)
    {
        _values = values;
        _candidates = candidates;
        _varianceScales = varianceScales;
    }

    /// <summary>Number of draws.</summary>
    public int Count => _candidates.Length;

    /// <summary>Kernel that each draw used, as a zero-based index into
    /// <see cref="UnknownScaleGaussianProcessModel.Candidates"/>.</summary>
    public ReadOnlySpan<int> Candidates => _candidates;

    /// <summary>The sampled variance multiplier for each draw.</summary>
    /// <remarks>For draw i, <c>VarianceScales[i]</c> is the sampled variance, while the candidate's
    /// <see cref="KernelCandidate.VarianceScale"/> is a parameter of its distribution. Multiply
    /// the sampled value by <see cref="UnknownScaleGaussianProcessModel.RelativeNoiseVariance"/>
    /// for the measurement noise variance in that draw.</remarks>
    public ReadOnlySpan<double> VarianceScales => _varianceScales;

    /// <summary>Returns one draw, with one value per query row.</summary>
    /// <param name="index">Zero-based draw number, less than <see cref="Count"/>.</param>
    /// <returns>A read-only view in query order. For example, <c>draws.Draw(3)[0]</c> is the value
    /// for the first query in the fourth draw. The view does not copy the values.</returns>
    /// <exception cref="ArgumentOutOfRangeException">There is no such draw.</exception>
    public ReadOnlySpan<double> Draw(int index)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(index);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(index, _candidates.Length);
        var width = _values.Length / _candidates.Length;
        return _values.AsSpan(index * width, width);
    }
}
