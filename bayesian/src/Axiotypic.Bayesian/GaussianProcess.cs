// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics;
using System.Runtime.CompilerServices;
using Axiotypic.Numerics;
using Axiotypic.Numerics.GaussianProcesses;

namespace Axiotypic.Bayesian;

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

/// <summary>An exact, zero-mean latent Gaussian process on a finite set of real inputs.</summary>
public sealed class GaussianProcess
{
    private readonly Dictionary<double, int> _index;
    private readonly Expr _unique;

    internal GaussianProcess(Dictionary<double, int> index, Expr unique, Expr values)
        => (_index, _unique, Values) = (index, unique, values);

    /// <summary>Gets the latent values in the original input order. Repeated inputs share a value.</summary>
    public Expr Values { get; }

    /// <summary>Looks up latent values, including repeats, at points in the declared joint support.</summary>
    public Expr At(ReadOnlySpan<double> inputs)
    {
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
    /// <exception cref="ArgumentException">A value is missing, not finite or out of range for a double.</exception>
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

public sealed partial class Model
{
    /// <summary>Declares an exact latent curve using one independent standard normal per distinct input.</summary>
    /// <remarks>The latent values are retained under name and the independent coordinates under name.z.
    /// Variance and optional diagonal jitter are in squared response units.</remarks>
    public GaussianProcess GaussianProcess(string name, ReadOnlySpan<double> inputs, Expr lengthScale, Expr variance,
        GaussianProcessKernel kernel = GaussianProcessKernel.SquaredExponential, double jitter = 0)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        var parameters = ProcessParameters(inputs, lengthScale, variance, kernel, jitter);
        CheckAvailable(name);
        var (index, points, map) = CurveInputs.Group(inputs);
        var node = new GaussianProcessNode(name, points, kernel, jitter, latent: true);
        var z = Parameter(name + ".z", new Normal(0, 1), new Dimension("input", points.Length));
        var unique = new Expr(Operation.GaussianProcess, points.Length, z, parameters) { Process = node };
        var rows = new Expr(Operation.Gather, map.Length, unique, indices: map,
            dimension: new Dimension("input", inputs.Length) { HasTrainingRows = true });
        var values = Deterministic(name, rows);
        _outputs[^1] = _outputs[^1] with { IsCurve = true };
        return new GaussianProcess(index, unique, values);
    }

    /// <summary>Integrates out a Gaussian process and adds one joint Gaussian log likelihood.</summary>
    /// <remarks>Noise is an observation variance. Jitter is an explicit, fixed adjustment to the training
    /// covariance only. The mean may be scalar or have one entry per observation.</remarks>
    public void ObserveGaussianProcess(string name, ReadOnlySpan<double> inputs, ReadOnlySpan<double> observed,
        Expr lengthScale, Expr variance, Expr noiseVariance, Expr? mean = null,
        GaussianProcessKernel kernel = GaussianProcessKernel.SquaredExponential, double jitter = 0)
    {
        var parameters = ProcessParameters(inputs, lengthScale, variance, kernel, jitter);
        CheckProcessParameter(noiseVariance, nameof(noiseVariance), allowZero: true);
        mean ??= Expr.Constant(0);
        if (observed.Length != inputs.Length || (mean.Length != 1 && mean.Length != inputs.Length) ||
            (mean.Owner is not null && mean.Owner != _owner))
        {
            throw new ArgumentException("Supply an observation and a compatible model mean for each input.");
        }

        var data = Expr.Constant(observed, nameof(observed));
        var node = new GaussianProcessNode(name, inputs.ToArray(), kernel, jitter, latent: false);
        if (node.Repeated && jitter == 0 && noiseVariance.Data is [0])
        {
            throw new ArgumentException("Repeated training inputs require observation noise or explicit jitter.", nameof(inputs));
        }

        var all = new Expr(Operation.Concat, 3, parameters, noiseVariance);
        var terms = new Expr(Operation.GaussianProcess, 1, data - mean, all) { Process = node };
        Reserve(name);
        _outcomes.Add(new(name, inputs.Length, mean, ProcessTerms: terms));
        _observations.Add(new(name, "GaussianProcess", LikelihoodKind.Density, terms, data.Data!, null, mean));
        AddFactor(terms);
    }

    private Expr ProcessParameters(ReadOnlySpan<double> inputs, Expr lengthScale, Expr variance,
        GaussianProcessKernel kernel, double jitter)
    {
        if (inputs.IsEmpty || !VectorKernels.AllFinite(inputs))
        {
            throw new ArgumentException("Supply one or more finite inputs.", nameof(inputs));
        }

        if (!Enum.IsDefined(kernel))
        {
            throw new ArgumentOutOfRangeException(nameof(kernel));
        }

        if (!(jitter >= 0) || !double.IsFinite(jitter))
        {
            throw new ArgumentOutOfRangeException(nameof(jitter));
        }

        CheckProcessParameter(lengthScale, nameof(lengthScale));
        CheckProcessParameter(variance, nameof(variance));
        return Functions.Concat(lengthScale, variance);
    }

    private void CheckProcessParameter(Expr value, string name, bool allowZero = false)
    {
        ArgumentNullException.ThrowIfNull(value, name);
        if (value.Length != 1 || (value.Owner is not null && value.Owner != _owner))
        {
            throw new ArgumentException("Supply a scalar expression from this model.", name);
        }

        if (value.Operation == Operation.Constant && (allowZero ? value.Data![0] < 0 : value.Data![0] <= 0))
        {
            throw new ArgumentOutOfRangeException(name);
        }
    }
}
