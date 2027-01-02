// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Numerics.RandomNumbers;

namespace Axiotypic.Statistics.Bayesian;

/// <summary>Calibration checks on the values returned by <see cref="PointwiseLogLikelihood.LooPit"/>.</summary>
/// <remarks>
/// Each check leaves out the rows marked with <see cref="LooPitValue.HasNoTrials"/>. Supply a uniform for these rows too.
/// At least one row must have trials.
/// </remarks>
public static class LooPitExtensions
{
    /// <summary>Checks continuous leave-one-out predictions at the 5% level.</summary>
    /// <remarks>Use the total number of predictions per observation across all chains for <paramref name="draws"/>.</remarks>
    public static CalibrationReport CheckCalibration(this IReadOnlyList<LooPitValue> values, int draws, ulong seed) =>
        values.CheckCalibration(draws, seed, 0.05);

    /// <summary>Checks continuous leave-one-out predictions, preserving every Pareto k warning.</summary>
    /// <param name="values">The PIT values from simulated continuous responses.</param>
    /// <param name="draws">The number of predictions per observation across all chains.</param>
    /// <param name="seed">Seed for the independent uniforms that correct for the finite number of predictions.</param>
    /// <param name="level">The significance level, strictly between 0 and 0.5.</param>
    /// <remarks>For counts, pass the uniforms used by <see cref="PointwiseLogLikelihood.LooPit"/> instead of a seed.</remarks>
    public static CalibrationReport CheckCalibration(this IReadOnlyList<LooPitValue> values, int draws, ulong seed,
        double level) => Check(values, draws, new Philox(seed), default, level);

    /// <summary>Checks leave-one-out predictions at the 5% level using one uniform per observation.</summary>
    /// <remarks>For counts, pass the same uniforms as for <see cref="PointwiseLogLikelihood.LooPit"/>.</remarks>
    public static CalibrationReport CheckCalibration(this IReadOnlyList<LooPitValue> values, int draws,
        ReadOnlySpan<double> uniforms) => values.CheckCalibration(draws, uniforms, 0.05);

    /// <summary>Checks leave-one-out predictions using one uniform per observation, preserving every Pareto k warning.</summary>
    /// <param name="values">The PIT values from simulated responses.</param>
    /// <param name="draws">The number of predictions per observation across all chains.</param>
    /// <param name="uniforms">For counts, reuse the uniforms passed to <see cref="PointwiseLogLikelihood.LooPit"/>.
    /// For densities, supply independent uniforms between zero and one.</param>
    /// <param name="level">The significance level, strictly between 0 and 0.5.</param>
    public static CalibrationReport CheckCalibration(this IReadOnlyList<LooPitValue> values, int draws,
        ReadOnlySpan<double> uniforms, double level) => Check(values, draws, null, uniforms, level);

    private static CalibrationReport Check(IReadOnlyList<LooPitValue> values, int draws, Philox? random,
        ReadOnlySpan<double> uniforms, double level)
    {
        ArgumentNullException.ThrowIfNull(values);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(draws);
        CalibrationReport.CheckLevel(level);
        if (values.Count == 0)
        {
            throw new ArgumentException("Supply at least one PIT value.", nameof(values));
        }

        if (values.All(row => row.HasNoTrials))
        {
            throw new ArgumentException("No observation has trials, so there is nothing to check.", nameof(values));
        }

        if (random is null && uniforms.Length != values.Count)
        {
            throw new ArgumentException("Supply one uniform for each PIT value.", nameof(uniforms));
        }

        var corrected = new double[values.Count];
        for (var i = 0; i < corrected.Length; i++)
        {
            var share = values[i].Value;
            if (share is not (>= 0 and <= 1))
            {
                throw new ArgumentOutOfRangeException(nameof(values), $"Invalid PIT value at position {i}.");
            }

            var uniform = random?.NextDouble() ?? uniforms[i];
            if (uniform is not (>= 0 and <= 1))
            {
                throw new ArgumentOutOfRangeException(nameof(uniforms), $"Invalid uniform at position {i}.");
            }

            corrected[i] = CalibrationReport.Correct(share, draws, uniform);
        }

        return new CalibrationReport(corrected, level, i => values[i].HasNoTrials, values);
    }
}
