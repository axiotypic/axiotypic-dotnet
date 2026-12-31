// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Statistics.Bayesian;

/// <summary>A fold's training model and the scoring rule to apply after checking its posterior.</summary>
public sealed class ValidationModel
{
    private readonly Func<JointDraw, ValidationUnit, double>? _joint;

    internal ValidationModel(ValidationSplit split, CompiledModel training, ObservedFactor heldOut, Expr? mean) =>
        (Split, Training, HeldOut, Mean) = (split, training, heldOut, mean);

    internal ValidationModel(ValidationSplit split, CompiledModel training, Func<JointDraw, ValidationUnit, double> joint) =>
        (Split, Training, _joint) = (split, training, joint);

    internal ObservedFactor? HeldOut { get; }
    internal Expr? Mean { get; }
    /// <summary>Gets whether the fit uses the priors and inputs of the full model, which nothing calculated again.</summary>
    internal bool KeepsInputs { get; set; }

    /// <summary>Gets the partition used to build the training model.</summary>
    public ValidationSplit Split { get; }
    /// <summary>Gets the model excluding the held-out responses.</summary>
    public CompiledModel Training { get; }

    internal double[] Score(Posterior fit, IReadOnlyList<ValidationUnit> units, CancellationToken token)
    {
        if (HeldOut is not null)
        {
            return Training.ScoreUnits(fit, HeldOut, units, token);
        }

        var scores = new double[units.Count];
        var joint = new double[checked(fit.Chains * fit.Draws)];
        for (var i = 0; i < units.Count; i++)
        {
            var index = 0;
            for (var chain = 0; chain < fit.Chains; chain++)
            {
                for (var draw = 0; draw < fit.Draws; draw++)
                {
                    token.ThrowIfCancellationRequested();
                    var value = _joint!(fit.GetDraw(chain, draw), units[i]);
                    if (!double.IsFinite(value))
                    {
                        throw new ArithmeticException($"Invalid joint log density for unit {units[i].Unit} at chain {chain}, draw {draw}.");
                    }

                    joint[index++] = value;
                }
            }

            scores[i] = LogSumKernels.LogSumExp(joint) - Math.Log(joint.Length);
            if (!double.IsFinite(scores[i]))
            {
                throw new ArithmeticException($"Invalid log predictive density for unit {units[i].Unit}.");
            }
        }

        return scores;
    }
}
