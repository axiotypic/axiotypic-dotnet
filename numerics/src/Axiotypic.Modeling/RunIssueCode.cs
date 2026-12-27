// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Modeling;

/// <summary>What a check of a study against a plan found.</summary>
public enum RunIssueCode
{
    /// <summary>The plan has no estimand, no sample rule, or no unit for a numeric input.</summary>
    PlanIncomplete,

    /// <summary>The plan needs a grid, and the request has none.</summary>
    ExpectedGridRequired,

    /// <summary>The request has a grid, and the plan has no rule that uses it.</summary>
    ExpectedGridUnused,

    /// <summary>A column is absent, occurs more than once, or has a type that the plan does not use.</summary>
    ColumnUnavailable,

    /// <summary>The study gives no unit for a column, or a different one from the plan.</summary>
    UnitMismatch,

    /// <summary>A row has no value in a column that the plan uses.</summary>
    MissingValue,

    /// <summary>Two rows have the same key.</summary>
    DuplicateRowKey,

    /// <summary>
    /// A count is not a whole number from zero up, there are more successes than trials, a number is not finite, or a row
    /// key is blank.
    /// </summary>
    InvalidValue,

    /// <summary>A row or the grid has a category that is not a level in the plan.</summary>
    UnexpectedLevel,

    /// <summary>No row has a pair of a group and a value that the grid has.</summary>
    MissingCell,

    /// <summary>More than one row has the same pair of a group and a value.</summary>
    DuplicateCell,

    /// <summary>A row has a pair of a group and a value that the grid does not have.</summary>
    UnexpectedCell,

    /// <summary>A row has a different number of trials from the grid.</summary>
    TrialCountMismatch,

    /// <summary>The columns of the model cannot be calculated from this study.</summary>
    DesignUnavailable,

    /// <summary>The plan learns a center or a divisor from each study, so a coefficient can have another meaning in each.</summary>
    TransformLearned,

    /// <summary>No row with trials has a category that an estimand needs.</summary>
    RequiredGroupMissing,

    /// <summary>The rows do not determine an estimand. Permission to extrapolate does not change this.</summary>
    EstimandUnsupported,

    /// <summary>A profile lies outside the values that the study observed.</summary>
    OutsideObservedRange,
}
