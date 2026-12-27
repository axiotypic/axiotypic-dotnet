// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Bayesian;

public sealed partial class CompiledModel
{
    private readonly ObservedFactor[] _observations;
    internal object DensityId { get; }

    /// <summary>Evaluates only the selected likelihood in [chain, draw, observation] order.</summary>
    /// <remarks>Use the fitted density and retain its parameters. A row of counts or measurements is one observation.</remarks>
    public PointwiseLogLikelihood LogLikelihood(Posterior source, string name,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        cancellationToken.ThrowIfCancellationRequested();
        if (source.DensityId is null)
        {
            throw new InvalidOperationException("TrainingDataRequired. These draws come from a file, which does not keep the " +
                "training data. Evaluate the log likelihood on the original fit, and add it with WithLogLikelihoods before " +
                "you save. Then get it from the reloaded draws with Posterior.LogLikelihood.");
        }

        CheckDensity(source);
        var observed = _observations.FirstOrDefault(o => o.Name == name)
            ?? throw new ArgumentException($"No observed likelihood named '{name}'.", nameof(name));
        var inputs = Bind(source, cancellationToken);
        var width = observed.Terms.Length;
        var values = new double[checked(source.Chains * source.Draws * width)];
        EvaluateTerms(source, inputs, [(name, observed.Terms)],
            (index, _, terms) => terms.CopyTo(values.AsSpan(index * width)), cancellationToken);
        return new PointwiseLogLikelihood(source, observed, values);
    }

    private void CheckDensity(Posterior source)
    {
        if (source.DensityId != DensityId)
        {
            throw new ArgumentException("Use posterior draws from this fitted density.", nameof(source));
        }
    }

    // Sensitivity uses the same terms as LogLikelihood, but only needs their sum at each draw.
    private void EvaluateTerms(Posterior source, VariableDraws[] inputs, (string Name, Expr Terms)[] factors,
        Action<int, int, ReadOnlySpan<double>> record, CancellationToken cancellationToken)
    {
        var plan = CompileSteps(Array.ConvertAll(factors, f => f.Terms), out var size, out _, out var offsets);
        var position = new double[CoordinateCount];
        var workspace = new double[size];
        var index = 0;
        for (var c = 0; c < source.Chains; c++)
        {
            for (var d = 0; d < source.Draws; d++)
            {
                cancellationToken.ThrowIfCancellationRequested();
                RestorePosition(inputs, position, c, d);
                Run(plan, position, workspace);

                for (var i = 0; i < factors.Length; i++)
                {
                    var terms = workspace.AsSpan(offsets[i], factors[i].Terms.Length);
                    for (var row = 0; row < terms.Length; row++)
                    {
                        if (!double.IsFinite(terms[row]))
                        {
                            throw new ArithmeticException($"Invalid '{factors[i].Name}' at chain {c}, draw {d}, observation {row}.");
                        }
                    }

                    record(index, i, terms);
                }

                index++;
            }
        }
    }
}
