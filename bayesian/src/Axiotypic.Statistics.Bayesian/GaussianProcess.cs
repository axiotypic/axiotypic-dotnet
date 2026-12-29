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

/// <summary>An exact latent Gaussian process with mean zero on a finite set of real inputs.</summary>
public sealed class GaussianProcess
{
    private readonly Dictionary<double, int> _index;
    private readonly Expr _unique;

    internal GaussianProcess(Dictionary<double, int> index, Expr unique, Expr values)
        => (_index, _unique, Values) = (index, unique, values);

    /// <summary>Gets the latent values in the original input order. Repeated inputs share a value.</summary>
    public Expr Values { get; }

    /// <summary>Looks up latent values, including repeats, at points in the declared joint support.</summary>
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

    /// <summary>Conditions on a Gaussian response with fixed hyperparameters and a constant mean.</summary>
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
