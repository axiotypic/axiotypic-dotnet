// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Statistics.Modeling.Plans;

/// <summary>One thing that a check found, and where.</summary>
/// <remarks>
/// A message gives the row of a repeated key or of an unknown category, and not the key or the category. It can still quote
/// a number from the study, such as an age or a count, so keep it as private as the data.
/// </remarks>
public sealed class RunIssue
{
    // A plan can come from someone else, so the name of a column or an estimand can also have control characters.
    internal RunIssue(RunIssueCode code, string message, bool isBlocking = true) =>
        (Code, Message, IsBlocking) = (code, PlanText.ForRecord(message), isBlocking);

    /// <summary>Gets the kind of issue.</summary>
    public RunIssueCode Code { get; }

    /// <summary>Gets what the issue is about.</summary>
    public IssueScope Scope => Code switch
    {
        RunIssueCode.StreamOverlap or RunIssueCode.StreamIdentityUnknown => IssueScope.Method,
        RunIssueCode.PlanChanged or RunIssueCode.SuspectedReuse or RunIssueCode.ReuseNotChecked or RunIssueCode.NotAReplication or
            RunIssueCode.EstimateUnavailable or RunIssueCode.EstimateNotComparable or RunIssueCode.DrawsUnavailable => IssueScope.Comparison,
        _ => IssueScope.Plan,
    };

    /// <summary>Gets whether the issue stops what <see cref="Scope"/> names. If not, it is a note to report.</summary>
    public bool IsBlocking { get; }

    /// <summary>Gets a description of the issue for a person, in English and in the same form in every culture.</summary>
    /// <remarks>Messages can shorten long names. The properties that identify the column, estimand or method keep the full names.</remarks>
    public string Message { get; }

    /// <summary>Gets the column, or null if the issue is not about one column.</summary>
    public string? Column { get; internal init; }

    /// <summary>Gets the zero-based row, or null if the issue is not about one row.</summary>
    public int? Row { get; internal init; }

    /// <summary>Gets the name of the estimand, or null if the issue is not about one.</summary>
    public string? EstimandId { get; internal init; }

    /// <summary>Gets the name of the method, or null if the issue is not about one.</summary>
    public string? MethodId { get; internal init; }

    /// <summary>Gets whether the issue stops the study from being bound to the plan.</summary>
    internal bool StopsBinding => IsBlocking && Scope == IssueScope.Plan;

    /// <summary>Gives the kind of issue and its description.</summary>
    public override string ToString() => $"{Code}: {PlanText.Escape(Message)}";
}
