// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Numerics.Distributions;
using Axiotypic.Numerics.GaussianProcesses;

namespace Axiotypic.Bayesian;

public sealed partial class Model
{
    /// <summary>Conditions a named marginal Gaussian process at each joint parameter draw.</summary>
    /// <remarks>Returns mean, latentVariance and observationVariance in query order. Supply a seed
    /// to include one joint latent curve and its noisy observations as latent and observed. Supply
    /// the mean at the query inputs when the training mean is a vector. For updated or resampled
    /// draws, keep the fitted model's density unchanged and retain its parameters.</remarks>
    /// <exception cref="ArgumentException">
    /// The draws do not match the model, or the original in-memory fit belongs to a different density.
    /// </exception>
    public Predictions PredictGaussianProcess(string name, ParameterDraws source, ReadOnlySpan<double> query,
        Expr? queryMean = null, ulong? seed = null, CancellationToken cancellationToken = default)
    {
        if (queryMean?.Owner is { } owner && owner != _owner)
        {
            throw new ArgumentException("Use a query mean from this model.", nameof(queryMean));
        }

        return Compile().PredictGaussianProcess(name, source, query, queryMean, seed, cancellationToken);
    }
}

public sealed partial class CompiledModel
{
    internal Predictions PredictGaussianProcess(string name, ParameterDraws source, ReadOnlySpan<double> query,
        Expr? queryMean, ulong? seed, CancellationToken token)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        ArgumentNullException.ThrowIfNull(source);
        token.ThrowIfCancellationRequested();
        var ordinal = Array.FindIndex(_observations, x => x.Name == name);
        if (ordinal < 0 || _observations[ordinal].Terms.Process is not { } process)
        {
            throw new ArgumentException("Supply the name of a marginalized Gaussian process.", nameof(name));
        }

        if (HasDifferentFittedDensity(source))
        {
            throw new ArgumentException("The original fit and this model have different densities. " +
                "Use the original model with its fitted density or refit the changed model.", nameof(source));
        }

        if (query.IsEmpty || !VectorKernels.AllFinite(query))
        {
            throw new ArgumentException("Supply one or more finite query points.", nameof(query));
        }

        var observed = _observations[ordinal];
        var mean = queryMean ?? observed.ProcessMean!;
        if (mean.Length != 1 && (queryMean is null || mean.Length != query.Length))
        {
            throw new ArgumentException("Supply a scalar mean or one value per query point.", nameof(queryMean));
        }

        var inputs = Bind(source, token);
        if (source.IsReloaded)
        {
            CheckSavedDensity(source, inputs, token);
        }

        var residual = observed.Terms.Left!;
        var plan = CompileSteps([residual, observed.Terms.Right!, mean], out var size, out _, out var offsets);
        var workspace = new double[size];
        var position = new double[CoordinateCount];
        var dimension = new Dimension("query", query.Length);
        var variables = new List<VariableDraws>();
        var means = Variable("mean", true);
        var latentVariance = Variable("latentVariance", true);
        var observationVariance = Variable("observationVariance", true);
        var latent = seed.HasValue ? Variable("latent", false) : null;
        var simulated = seed.HasValue ? Variable("observed", false) : null;
        var buffer = new double[query.Length];
        for (var chain = 0; chain < source.Chains; chain++)
        {
            for (var draw = 0; draw < source.Draws; draw++)
            {
                token.ThrowIfCancellationRequested();
                if (source.SkipPrediction(chain, draw, seed.HasValue))
                {
                    foreach (var variable in variables)
                    {
                        variable.MarkExcluded(chain, draw);
                    }

                    continue;
                }

                RestorePosition(inputs, position, chain, draw);
                Run(plan, position, workspace);

                var parameters = workspace.AsSpan(offsets[1], 3);
                try
                {
                    var kernel = new StationaryCovariance(parameters[0], parameters[1], process.Kernel);
                    var fit = new ConditionedGaussianProcess(process.Inputs, workspace.AsSpan(offsets[0], residual.Length),
                        kernel, parameters[2], process.Jitter, 0);
                    var prediction = fit.PredictCore(query, seed.HasValue, false, workspace.AsSpan(offsets[2], mean.Length));
                    means.Store(chain, draw, prediction.Mean, ParameterTransform.Identity);
                    latentVariance.Store(chain, draw, prediction.Variance, ParameterTransform.Identity);
                    for (var i = 0; i < buffer.Length; i++)
                    {
                        buffer[i] = prediction.Variance[i] + fit.NoiseVariance;
                    }

                    observationVariance.Store(chain, draw, buffer, ParameterTransform.Identity);
                    if (seed.HasValue)
                    {
                        var index = (long)chain * source.Draws + draw;
                        var rng = InferenceStreams.Create(seed.Value, InferenceOperation.GaussianProcess, source.UpdateCount, index);
                        // Reserve a disjoint range of 2^128 Philox blocks per observed response.
                        rng.AdvanceBlocks(0, high: (uint)ordinal);
                        var sample = prediction.Sample(rng);
                        latent!.Store(chain, draw, sample, ParameterTransform.Identity);
                        var sd = Math.Sqrt(fit.NoiseVariance);
                        for (var i = 0; i < sample.Length; i++)
                        {
                            sample[i] += sd * NormalDistribution.Standard.Sample(rng);
                        }

                        simulated!.Store(chain, draw, sample, ParameterTransform.Identity);
                    }
                }
                catch (Exception error) when (error is ArgumentException or InvalidOperationException or ArithmeticException)
                {
                    // A prior draw can hold parameters that sampling would have rejected.
                    throw new ArithmeticException(
                        $"Cannot predict Gaussian process '{name}' at chain {chain}, draw {draw}. {error.Message}", error);
                }
            }
        }

        return new Predictions(source, seed, variables.ToArray());

        VariableDraws Variable(string label, bool deterministic)
        {
            var variable = new VariableDraws(source.Chains, source.Draws, label, dimension.Length, dimension, null, deterministic);
            variables.Add(variable);
            return variable;
        }
    }
}
