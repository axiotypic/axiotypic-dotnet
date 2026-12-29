// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Statistics.GaussianProcesses;

namespace Axiotypic.Statistics.Bayesian;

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

    /// <summary>Adds the joint Gaussian log likelihood of the observations, averaging over possible curves.</summary>
    /// <remarks>
    /// This approach avoids sampling the curve values explicitly when the measurements have independent
    /// Gaussian errors. The observations share a curve, so the likelihood scores them together.
    /// The mean can be a scalar or a value per observation. Supply both the curve variance and the noise
    /// variance in squared response units. Jitter adds a fixed amount to the training covariance diagonal only.
    /// </remarks>
    /// <exception cref="ArgumentException">
    /// Inputs are invalid, observations or expressions do not match the inputs or model, the name is in use,
    /// or repeated inputs have zero constant noise variance and zero jitter.
    /// </exception>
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
        if (inputs.IsEmpty || !Numerics.VectorKernels.AllFinite(inputs))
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
