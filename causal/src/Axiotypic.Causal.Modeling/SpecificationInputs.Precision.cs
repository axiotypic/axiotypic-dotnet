// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Statistics.Modeling;

namespace Axiotypic.Causal.Modeling;

internal sealed partial class SpecificationInputs
{
    private const string LeastSquares = "least squares in a linear model with independent errors";

    /// <summary>
    /// Advises on one change at a time to a valid set: removing an input, or adding an observed variable.
    /// Call this after every other finding, because a failed or unverified report gives no advice.
    /// </summary>
    /// <remarks>
    /// Theorems 3.4 and 3.9 of Henckel, Perković and Maathuis, as numbered in https://arxiv.org/abs/1907.02435v2, say that
    /// neither change raises the large-sample variance of the treatment coefficient, and that the set stays valid without
    /// the input. They cover least squares with an intercept and one linear term for each variable. Without an intercept,
    /// or with a product or a factor of several columns, following the advice can raise the variance.
    /// </remarks>
    public void CheckPrecision(AdjustmentFormula formula)
    {
        var question = formula.Question;
        var (treatment, outcome, set) = (question.Treatment, question.Outcome, formula.Variables);
        if (_spec.Response.Family != Family.Gaussian || _spec.Link != Link.Identity || !HasOneLinearTermForEachInput()
            || _diagnostics.Any(d => d.Severity != ModelSeverity.Advisory))
        {
            return;
        }

        // The two sets are the same for every variable left out, so search from the treatment and the outcome once each.
        var members = set.ToHashSet();
        var nearTreatment = _graph.FindConnected(treatment, set);
        var nearOutcome = _graph.FindConnected(outcome, [treatment, .. set]);
        foreach (var variable in _graph.Variables)
        {
            if (members.Contains(variable))
            {
                DagVariable[] rest = [.. set.Where(v => v != variable)];
                if (_graph.IsDSeparated(variable, outcome, [treatment, .. rest])
                    && !_graph.IsDSeparated(variable, treatment, rest))
                {
                    Add(new(ModelCode.PrecisionCost,
                        "This input is likely to make the treatment coefficient less precise. If the graph is right, " +
                        $"{LeastSquares} is at least as precise without it in large samples. If you doubt the graph, you can " +
                        "have reason to keep it, because it might block a path that the graph leaves out. " +
                        "Change one variable at a time and check again.",
                        [variable], ModelSeverity.Advisory, NameOf(variable)));
                }
            }
            else if (!variable.IsLatent && variable != treatment && variable != outcome
                && !nearTreatment.Contains(variable) && nearOutcome.Contains(variable)
                // Never recommend a set that the check of the graph has not passed.
                && question.CheckAdjustment([.. set, variable]).Report.Passed)
            {
                Add(new(ModelCode.PrecisionGain,
                    "Adding this variable is likely to make the treatment coefficient more precise. If the graph is right, " +
                    $"{LeastSquares} is at least as precise with one linear term for it in large samples. " +
                    "Change one variable at a time and check again.",
                    [variable], ModelSeverity.Advisory));
            }
        }
    }

    // A factor of two levels has one column. Beside an intercept, that column is a linear term.
    private bool HasOneLinearTermForEachInput()
    {
        var terms = _spec.Design.Schema.Terms;
        return terms.Any(term => term.Kind == TermKind.Intercept)
            && terms.All(term => term.Kind != TermKind.Interaction && term.ColumnIndices.Count == 1);
    }
}
