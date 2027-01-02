// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.DataFrames;
using Axiotypic.Statistics.Modeling;

namespace Axiotypic.Causal.Modeling;

/// <summary>Binds a regression formula to the set of a checked adjustment formula.</summary>
// A second BindOutcome in OutcomeBinder would stop callers of that class from leaving out types that C# and F# infer.
public static class AdjustmentBinder
{
    /// <summary>
    /// Binds a comparison from a checked adjustment formula. The predictors must match its variables exactly, as for the
    /// same set in <see cref="RegressionChecks.AdjustFor"/>.
    /// </summary>
    /// <remarks>
    /// The formula establishes a graph criterion only. The binding still checks the actual predictors, treatment levels,
    /// missing values and data support.
    /// </remarks>
    /// <exception cref="ArgumentNullException">The adjustment, formula or frame is null.</exception>
    /// <exception cref="ArgumentException">
    /// The mapping is invalid, or the formula cannot bind the columns of the frame. The second error names the frame.
    /// </exception>
    public static OutcomeBinding BindOutcome(this AdjustmentFormula adjustment, RegressionFormula formula,
        IReadOnlyDataFrame frame, VariableMap? map = null)
    {
        ArgumentNullException.ThrowIfNull(adjustment);
        return OutcomeBinder.Bind(adjustment.Question, adjustment.Variables, formula, frame, map);
    }
}
