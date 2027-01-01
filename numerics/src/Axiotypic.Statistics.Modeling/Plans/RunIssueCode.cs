// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Statistics.Modeling.Plans;

/// <summary>What a check of a study against a plan found.</summary>
public enum RunIssueCode
{
    /// <summary>The plan lacks a sample rule, a unit for a numeric input, or both an estimand and a population.</summary>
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

    /// <summary>The rows do not determine a contrast or a population cell's logit, even with permission to extrapolate.</summary>
    EstimandUnsupported,

    /// <summary>A profile lies outside the values that the study observed.</summary>
    OutsideObservedRange,

    /// <summary>The request replicates a run of another plan, and does not say why the plan was changed.</summary>
    PlanChangeUnexplained,

    /// <summary>The request says why the plan was changed, and the plan is that of the run that the study replicates.</summary>
    PlanUnchanged,

    /// <summary>The plan differs from that of the run that the study replicates, and the request says why.</summary>
    PlanChanged,

    /// <summary>The request replicates a run of a study with the same name.</summary>
    SameStudy,

    /// <summary>
    /// The study has the same counts as the one that it replicates. It can be a copy with other keys, or the counts can be equal
    /// by chance.
    /// </summary>
    SuspectedReuse,

    /// <summary>
    /// The plan has no grid, or the earlier plan did not describe the same one. The check can miss a copy of the earlier study,
    /// such as one with other keys or another order.
    /// </summary>
    ReuseNotChecked,

    /// <summary>A method would draw some of the same random numbers as a method of the run that the study replicates.</summary>
    StreamOverlap,

    /// <summary>The request repeats a run of another plan.</summary>
    ReplayPlanChanged,

    /// <summary>The request repeats a run of a study with another name, or of another version of its data.</summary>
    ReplayStudyChanged,

    /// <summary>The row count or a fingerprint differs from the record that the request replays.</summary>
    ReplayRowsChanged,

    /// <summary>
    /// The check cannot tell whether a method would draw some of the random numbers of the run that the study replicates. One
    /// of the two plans does not say which ones its method draws, or only one of them says that the method draws any.
    /// </summary>
    StreamIdentityUnknown,

    /// <summary>The later of two records does not replicate the earlier one, so nothing says that the two studies are independent.</summary>
    NotAReplication,

    /// <summary>A method gave no estimate for one of the runs to compare.</summary>
    EstimateUnavailable,

    /// <summary>An estimate does not have what a comparison needs or answers another question, or the numbers are too large.</summary>
    EstimateNotComparable,

    /// <summary>A comparison needs the draws of both studies. It has none for one of them, or not the ones that its record describes.</summary>
    DrawsUnavailable,

    /// <summary>The request analyzes a run again with a study of another name, or with another version of its data.</summary>
    ReanalysisStudyChanged,

    /// <summary>The request analyzes a run again, and the rows are not those of that run, or a column of its plan cannot be read.</summary>
    ReanalysisRowsChanged,

    /// <summary>The request analyzes a run again with the same plan and the same seed, which is a replay.</summary>
    ReanalysisUnchanged,
}
