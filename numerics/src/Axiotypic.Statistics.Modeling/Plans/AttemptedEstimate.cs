// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Statistics.Modeling.Plans;

/// <summary>What one method of one attempt answered, or why there is no answer to compare. It never changes.</summary>
public sealed class AttemptedEstimate
{
    internal AttemptedEstimate(StudyAttempt attempt, string? methodId, ReportedEffect? effect, RunIssue? issue) =>
        (Attempt, MethodId, Effect, Issue) = (attempt, methodId, effect, issue);

    /// <summary>Gets the attempt.</summary>
    public StudyAttempt Attempt { get; }

    /// <summary>Gets the name of the method, or null if the attempt asked no method for the estimand.</summary>
    public string? MethodId { get; }

    /// <summary>Gets the estimate, or null if <see cref="Issue"/> says why there is none.</summary>
    public ReportedEffect? Effect { get; }

    /// <summary>Gets why there is no estimate to compare, or null if there is one.</summary>
    /// <remarks>
    /// The code is <see cref="RunIssueCode.EstimateUnavailable"/> if the attempt gave none, and
    /// <see cref="RunIssueCode.EstimateNotComparable"/> if it answered another question. The record still has that answer.
    /// </remarks>
    public RunIssue? Issue { get; }
}
