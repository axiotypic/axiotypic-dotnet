// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Statistics.Modeling;
using Axiotypic.Statistics.Modeling.Plans;

namespace Axiotypic.Statistics.Bayesian;

/// <summary>The bound study that the rows of a score come from. It holds no draws and no data.</summary>
/// <param name="StudyId">The name of the study.</param>
/// <param name="Revision">The version of its data.</param>
/// <param name="KeyColumn">The column of the row keys. Two columns can have the same keys on different rows.</param>
/// <param name="SuccessesColumn">The column of the successes. It is apart from the trials, because one text of both can fit two pairs.</param>
/// <param name="TrialsColumn">The column of the trials.</param>
/// <param name="MethodId">The name of the method that made the draws.</param>
/// <param name="HasPassed">Whether the draws passed every part of the check in the plan. A part that could not run is no pass.</param>
internal sealed record ScoredStudy(string StudyId, string Revision, string KeyColumn, string SuccessesColumn, string TrialsColumn,
    string MethodId, bool HasPassed)
{
    /// <summary>Gets whether a caller replaced a value of the score. Such a value can be for any row of any study.</summary>
    public bool HasSuppliedValues { get; init; }

    public static ScoredStudy From(BoundAnalysis bound, string methodId, SamplingCheck check)
    {
        var response = bound.Plan.Description.Response;
        return new(bound.Data.StudyId, bound.Data.Revision, bound.Plan.Sample!.KeyColumn, response.Successes.Name, response.Trials.Name,
            methodId, check.Passed);
    }

    /// <summary>Says why two scores cannot be of the same rows of the same study, or gives null if the studies agree.</summary>
    /// <remarks>The rows themselves have their own check. Two scores without a study leave its identity to the caller.</remarks>
    public static string? FindMismatch(ScoredStudy? first, ScoredStudy? second)
    {
        if (first is null || second is null)
        {
            return first == second ? null
                : "One score comes from a bound study and the other does not, so nothing shows that both have the rows of that study.";
        }

        return first.StudyId != second.StudyId
            ? $"The scores come from different studies, {PlanText.Show(first.StudyId)} and {PlanText.Show(second.StudyId)}."
            : first.Revision != second.Revision
            ? $"The scores come from different versions of {PlanText.Show(first.StudyId)}, {PlanText.Show(first.Revision)} and {PlanText.Show(second.Revision)}."
            : first.KeyColumn != second.KeyColumn
            ? $"The row keys come from different columns, {PlanText.Show(first.KeyColumn)} and {PlanText.Show(second.KeyColumn)}."
            : first.SuccessesColumn != second.SuccessesColumn
            ? $"The successes come from different columns, {PlanText.Show(first.SuccessesColumn)} and {PlanText.Show(second.SuccessesColumn)}."
            : first.TrialsColumn != second.TrialsColumn
            ? $"The trials come from different columns, {PlanText.Show(first.TrialsColumn)} and {PlanText.Show(second.TrialsColumn)}."
            : first.HasSuppliedValues || second.HasSuppliedValues
            ? "A score has values from WithExactRefits, and nothing shows that they are for the rows of its study. RefitFlagged calculates them from those rows."
            : Array.Find([first, second], study => !study.HasPassed) is { } failed
            ? $"The draws of {PlanText.Show(failed.MethodId)} did not pass the check in their plan, so their score is not reliable." : null;
    }
}
