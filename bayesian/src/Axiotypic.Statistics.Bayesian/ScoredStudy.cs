// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Statistics.Modeling;
using Axiotypic.Statistics.Modeling.Plans;

namespace Axiotypic.Statistics.Bayesian;

/// <summary>The bound study that the rows of a score come from. It holds no draws and no data.</summary>
/// <param name="StudyId">The name of the study.</param>
/// <param name="Revision">The version of its data.</param>
/// <param name="KeyColumn">The column of the row keys. Two columns can have the same keys on different rows.</param>
/// <param name="MethodId">The name of the method that made the draws.</param>
/// <param name="HasPassed">Whether the draws passed every part of the check in the plan. A part that could not run is no pass.</param>
internal sealed record ScoredStudy(string StudyId, string Revision, string KeyColumn, string MethodId, bool HasPassed)
{
    public static ScoredStudy From(BoundAnalysis bound, string methodId, SamplingCheck check) =>
        new(bound.Data.StudyId, bound.Data.Revision, bound.Plan.Sample!.KeyColumn, methodId, check.Passed);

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
            : Array.Find([first, second], study => !study.HasPassed) is { } failed
            ? $"The draws of {PlanText.Show(failed.MethodId)} did not pass the check in their plan, so their score is not reliable." : null;
    }
}
