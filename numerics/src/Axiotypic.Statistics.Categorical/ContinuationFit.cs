// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Statistics.Modeling;
using Axiotypic.Statistics.Modeling.Tables;
using Axiotypic.Statistics.Regression;

namespace Axiotypic.Statistics.Categorical;

/// <summary>A joint fit factored into sequential binary likelihoods.</summary>
public sealed class ContinuationFit
{
    private readonly int[] _order;

    internal ContinuationFit(CategoricalResponseSpec spec, int[] order, BinomialFit[] stages)
    {
        Spec = spec;
        _order = order;
        Stages = Array.AsReadOnly(stages);
    }

    /// <summary>Gets the original rows and class axis.</summary>
    public CategoricalResponseSpec Spec { get; }

    /// <summary>Gets the class indices in risk-set order, with the final remainder last.</summary>
    public ReadOnlySpan<int> Order => _order;

    /// <summary>Gets each conditional fit, omitting rows with an empty risk set at that stage.</summary>
    public IReadOnlyList<BinomialFit> Stages { get; }

    /// <summary>Gets the joint log likelihood including all binomial coefficients.</summary>
    public double LogLikelihood => Stages.Sum(stage => stage.LogLikelihood);

    /// <summary>Gets the sum of stage deviances against the saturated multinomial likelihood.</summary>
    public double Deviance => Stages.Sum(stage => stage.Deviance);

    /// <summary>Predicts joint probabilities by row, in the original class order within each row.</summary>
    /// <exception cref="ArgumentException">The rows are incomplete or use another schema.</exception>
    /// <exception cref="OverflowException">A stage logit or the length of the result overflows.</exception>
    public double[] Predict(DesignMatrix rows)
    {
        ArgumentNullException.ThrowIfNull(rows);
        if (rows.Schema != Spec.Design.Schema || rows.Missing.Count != 0)
            throw new ArgumentException("Supply complete rows from the training schema.", nameof(rows));
        var result = new double[checked(rows.RowCount * _order.Length)];
        var remaining = Enumerable.Repeat(1.0, rows.RowCount).ToArray();
        for (var stage = 0; stage < Stages.Count; stage++)
        {
            var fit = Stages[stage];
            var logits = fit.Specification.LinearPredictor(rows, fit.Coefficients);
            for (var i = 0; i < rows.RowCount; i++)
            {
                // Evaluate both tails so a near-certain event can still leave a small remainder.
                var small = Math.Exp(-Math.Abs(logits[i]));
                var large = remaining[i] / (1 + small);
                result[i * _order.Length + _order[stage]] = logits[i] < 0 ? large * small : large;
                remaining[i] = logits[i] < 0 ? large : large * small;
            }
        }
        for (var i = 0; i < rows.RowCount; i++)
            result[i * _order.Length + _order[^1]] = remaining[i];
        return result;
    }
}
