// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Statistics.Bayesian;

public sealed partial class CompiledModel
{
    private readonly ObservedFactor[] _observations;
    internal object DensityId { get; }

    /// <inheritdoc cref="Model.LogLikelihood(Posterior, string, CancellationToken)"/>
    public PointwiseLogLikelihood LogLikelihood(Posterior source, string name,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        cancellationToken.ThrowIfCancellationRequested();
        CheckTrainingData(source);
        CheckDensity(source);
        var observed = FindObserved(name);
        var inputs = Bind(source, cancellationToken);
        var width = observed.Terms.Length;
        var values = new double[checked(source.Chains * source.Draws * width)];
        EvaluateTerms(source, inputs, [(name, observed.Terms)],
            (index, _, terms) => terms.CopyTo(values.AsSpan(index * width)), cancellationToken);
        return new PointwiseLogLikelihood(source, observed, values);
    }

    private ObservedFactor FindObserved(string name) => _observations.FirstOrDefault(o => o.Name == name)
        ?? throw new ArgumentException($"No observed likelihood named '{name}'.", nameof(name));

    private static void CheckTrainingData(Posterior source)
    {
        if (source.DensityId is null)
        {
            throw new InvalidOperationException("TrainingDataRequired. These draws come from a file, which does not keep the " +
                "training data. Evaluate the log likelihood on the original fit, and add it with WithLogLikelihoods before " +
                "you save. Then get it from the reloaded draws with Posterior.LogLikelihood.");
        }
    }

    private void CheckDensity(Posterior source)
    {
        if (source.DensityId != DensityId)
        {
            throw new ArgumentException("Use posterior draws from this fitted density.", nameof(source));
        }
    }

    // Average the joint likelihood. Averaging each row first would give a different group score.
    internal double ScoreOmitted(Posterior source, ObservedFactor heldOut, CancellationToken token)
    {
        ArgumentNullException.ThrowIfNull(source);
        token.ThrowIfCancellationRequested();
        CheckDensity(source);
        var inputs = Bind(source, token);
        var joint = new double[checked(source.Chains * source.Draws)];
        EvaluateTerms(source, inputs, [(heldOut.Name, heldOut.Terms)],
            (index, _, terms) => joint[index] = PredictiveScore.Total(terms), token);
        token.ThrowIfCancellationRequested();
        var value = LogSumKernels.LogSumExp(joint) - Math.Log(joint.Length);
        if (!double.IsFinite(value) || (heldOut.Kind == LikelihoodKind.Probability && joint.Max() > 0))
        {
            throw new ArithmeticException("The refit gave an invalid held-out log score.");
        }

        // Rounding in log-sum-exp can put a probability of one just above one.
        return heldOut.Kind == LikelihoodKind.Probability ? Math.Min(value, 0) : value;
    }

    internal double[] ScoreUnits(Posterior source, ObservedFactor heldOut, IReadOnlyList<ValidationUnit> units, CancellationToken token)
    {
        if (units.Count == 1)
        {
            return [ScoreOmitted(source, heldOut, token)];
        }

        // Reduce rows within each unit before averaging over draws. Keep only one draw's terms.
        CheckDensity(source);
        var inputs = Bind(source, token);
        var terms = new double[units.Max(unit => unit.Positions.Length)];
        var joint = new double[units.Count];
        var sums = new double[units.Count];
        EvaluateTerms(source, inputs, [(heldOut.Name, heldOut.Terms)], (index, _, values) =>
        {
            for (var i = 0; i < units.Count; i++)
            {
                var positions = units[i].Positions;
                for (var j = 0; j < positions.Length; j++)
                {
                    terms[j] = values[positions[j]];
                }

                joint[i] = PredictiveScore.Total(terms.AsSpan(0, positions.Length));
                if (heldOut.Kind == LikelihoodKind.Probability && joint[i] > 0)
                {
                    throw new ArithmeticException("The validation fit gave an invalid held-out log probability.");
                }
            }

            if (index == 0)
            {
                joint.CopyTo(sums, 0);
            }
            else
            {
                LogSumKernels.LogAddExp(sums, joint, sums);
            }
        }, token);

        var scale = Math.Log(checked(source.Chains * source.Draws));
        for (var i = 0; i < sums.Length; i++)
        {
            var score = sums[i] - scale;
            if (!double.IsFinite(score))
            {
                throw new ArithmeticException("The validation fit gave an invalid held-out log score.");
            }

            sums[i] = heldOut.Kind == LikelihoodKind.Probability ? Math.Min(score, 0) : score;
        }

        return sums;
    }

    // Sensitivity uses the same terms as LogLikelihood, but only needs their sum at each draw.
    private void EvaluateTerms(ParameterDraws source, VariableDraws[] inputs, (string Name, Expr Terms)[] factors,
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
