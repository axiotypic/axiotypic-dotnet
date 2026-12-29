// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics;
using System.Runtime.CompilerServices;
using Axiotypic.Numerics;
using Axiotypic.Statistics.GaussianProcesses;

namespace Axiotypic.Statistics.Bayesian;

// Exact and approximate curves use first-appearance order. Many distinct doubles can have the same default hash,
// so use the seeded comparer both to index a curve and to check for repeats before conditioning.
internal static class CurveInputs
{
    internal static (Dictionary<double, int> Index, double[] Points, int[] Rows) Group(ReadOnlySpan<double> inputs)
    {
        if (inputs.IsEmpty)
        {
            throw new ArgumentException("Supply one or more inputs.", nameof(inputs));
        }

        var index = new Dictionary<double, int>(SeededEqualityComparer<double>.Instance);
        var rows = new int[inputs.Length];
        var points = new List<double>();
        for (var i = 0; i < inputs.Length; i++)
        {
            if (index.TryAdd(inputs[i], points.Count))
            {
                rows[i] = points.Count;
                points.Add(inputs[i]);
            }
            else
            {
                rows[i] = index[inputs[i]];
            }
        }

        return (index, points.ToArray(), rows);
    }

    internal static bool HasRepeats(double[] inputs) =>
        inputs.Distinct(SeededEqualityComparer<double>.Instance).Count() != inputs.Length;
}

/// <summary>A prior for a curve with jointly normal values at the declared inputs.</summary>
/// <remarks>
/// At fixed covariance settings the prior mean is zero at each input.
/// The latent values describe the curve before measurement noise. A covariance function, also called a
/// kernel, describes how values at two inputs vary together. For the squared exponential kernel, nearby
/// inputs tend to have similar values. A longer length scale keeps them correlated over greater distances.
/// </remarks>
public sealed class GaussianProcess
{
    private readonly Dictionary<double, int> _index;
    private readonly Expr _unique;

    internal GaussianProcess(Dictionary<double, int> index, Expr unique, Expr values)
        => (_index, _unique, Values) = (index, unique, values);

    /// <summary>Gets the latent values in the original input order. Repeated inputs share a value.</summary>
    public Expr Values { get; }

    /// <summary>Looks up curve values at inputs supplied when declaring the process. Inputs may repeat.</summary>
    /// <exception cref="ArgumentException">There is no input, or one is not among the declared points.</exception>
    public Expr At(ReadOnlySpan<double> inputs)
    {
        if (inputs.IsEmpty)
        {
            throw new ArgumentException("Supply one or more inputs.", nameof(inputs));
        }

        var rows = new int[inputs.Length];
        for (var i = 0; i < inputs.Length; i++)
        {
            if (!_index.TryGetValue(inputs[i], out rows[i]))
            {
                throw new ArgumentException("Include every requested point when declaring the latent process.", nameof(inputs));
            }
        }

        return Functions.Gather(_unique, rows);
    }

    /// <summary>Looks up latent values at points of any number type, after converting them to doubles.</summary>
    /// <remarks>
    /// The conversion can round, for example a large <see cref="long"/> or a <see cref="decimal"/>.
    /// The process converts its inputs in the same way, so the same number finds the same point.
    /// </remarks>
    /// <exception cref="ArgumentException">
    /// There is no input, or one is missing, not finite, out of range for a double or not among the declared points.
    /// </exception>
    [OverloadResolutionPriority(-1)]
    public Expr At<T>(ReadOnlySpan<T> inputs) where T : struct, INumberBase<T> =>
        At(NumericValues.ToDoubles(inputs, nameof(inputs)));

    /// <summary>Uses observed data to predict a curve with a constant prior mean and fixed covariance settings.</summary>
    /// <param name="inputs">One finite input per measurement. The process copies the training inputs.</param>
    /// <param name="observed">Measurements in input order. The process copies these before subtracting the mean.</param>
    /// <param name="lengthScale">Positive distance scale in input units.</param>
    /// <param name="variance">Positive variance of the curve at a point before observing data.</param>
    /// <param name="noiseVariance">Variance of the independent measurement errors, zero or greater.</param>
    /// <param name="mean">Expected curve value before observing data.</param>
    /// <param name="kernel">How covariance depends on the distance between inputs.</param>
    /// <param name="jitter">Nonnegative adjustment added to the training covariance diagonal for stability.</param>
    /// <returns>A fitted process that reuses the training calculation for new queries.</returns>
    /// <exception cref="ArgumentException">
    /// The inputs or settings are invalid, the observations do not match, or repeated inputs have neither noise
    /// nor jitter.
    /// </exception>
    /// <exception cref="InvalidOperationException">The training covariance cannot be factored.</exception>
    /// <exception cref="ArithmeticException">The training calculation gives a nonfinite result.</exception>
    /// <example>
    /// Predict at the midpoint between two readings. The measurement error has standard deviation 0.2,
    /// so a new reading has 0.04 more variance than the underlying curve.
    /// <code language="csharp">
    /// using Axiotypic.Statistics.Bayesian;
    /// var curve = GaussianProcess.Condition([0.0, 1.0], [1.2, 0.8],
    ///     lengthScale: 1, variance: 1, noiseVariance: 0.04);
    /// var latent = curve.PredictLatent([0.5]);
    /// var reading = curve.PredictObservations([0.5]);
    /// System.Console.WriteLine(reading.Variance[0] - latent.Variance[0]);
    /// </code>
    /// <code language="fsharp">
    /// open System
    /// open Axiotypic.Statistics.Bayesian
    ///
    /// let curve =
    ///     GaussianProcess.Condition(
    ///         ReadOnlySpan [| 0.; 1. |], ReadOnlySpan [| 1.2; 0.8 |],
    ///         lengthScale = 1., variance = 1., noiseVariance = 0.04)
    /// let latent = curve.PredictLatent(ReadOnlySpan [| 0.5 |])
    /// let reading = curve.PredictObservations(ReadOnlySpan [| 0.5 |])
    /// printfn "%g" (reading.Variance[0] - latent.Variance[0])  // 0.04
    /// </code>
    /// </example>
    public static ConditionedGaussianProcess Condition(ReadOnlySpan<double> inputs, ReadOnlySpan<double> observed,
        double lengthScale, double variance, double noiseVariance, double mean = 0,
        GaussianProcessKernel kernel = GaussianProcessKernel.SquaredExponential, double jitter = 0)
    {
        if (!double.IsFinite(mean))
        {
            throw new ArgumentOutOfRangeException(nameof(mean));
        }

        var residual = observed.ToArray();
        for (var i = 0; i < residual.Length; i++)
        {
            residual[i] -= mean;
        }

        return new ConditionedGaussianProcess(inputs, residual, new StationaryCovariance(lengthScale, variance, kernel),
            noiseVariance, jitter, mean);
    }
}
