// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Globalization;
using System.Runtime.InteropServices;
using System.Text;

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

/// <summary>One thing that a check found, and where.</summary>
/// <remarks>
/// A message gives the row of a repeated key or of an unknown category, and not the key or the category. It can still quote
/// a number from the study, such as an age or a count, so keep it as private as the data.
/// </remarks>
public sealed class RunIssue
{
    // A plan can come from someone else, so the name of a column or an estimand can also have control characters.
    internal RunIssue(RunIssueCode code, string message, bool isBlocking = true) =>
        (Code, Message, IsBlocking) = (code, PlanText.Escape(message), isBlocking);

    /// <summary>Gets the kind of issue.</summary>
    public RunIssueCode Code { get; }

    /// <summary>Gets whether the issue stops the study from being bound to the plan. If not, it is a note to report.</summary>
    public bool IsBlocking { get; }

    /// <summary>Gets a description of the issue for a person, in English and in the same form in every culture.</summary>
    public string Message { get; }

    /// <summary>Gets the column, or null if the issue is not about one column.</summary>
    public string? Column { get; internal init; }

    /// <summary>Gets the zero-based row, or null if the issue is not about one row.</summary>
    public int? Row { get; internal init; }

    /// <summary>Gets the name of the estimand, or null if the issue is not about one.</summary>
    public string? EstimandId { get; internal init; }

    /// <summary>Gives the kind of issue and its description.</summary>
    public override string ToString() => $"{Code}: {Message}";
}

/// <summary>The result of checking a study against a plan. No model has been fitted.</summary>
public sealed class PlanCheck
{
    // Enough to show what is wrong. Issues has all of them.
    private const int MostInMessage = 5;

    internal PlanCheck(RunIssue[] issues) => Issues = ImmutableCollectionsMarshal.AsImmutableArray(issues);

    /// <summary>Gets every issue. The same plan, study and request always give the same issues in the same order.</summary>
    public IReadOnlyList<RunIssue> Issues { get; }

    /// <summary>Gets whether the study can be bound to the plan. Notes can remain in <see cref="Issues"/>.</summary>
    public bool IsValid => !Issues.Any(issue => issue.IsBlocking);

    /// <summary>Throws an exception that describes the first blocking issues, if there are any.</summary>
    /// <exception cref="InvalidOperationException">The study cannot be bound to the plan. The message can quote the study.</exception>
    public void ThrowIfInvalid()
    {
        var blocking = Issues.Where(issue => issue.IsBlocking).ToArray();
        if (blocking.Length == 0)
        {
            return;
        }

        var message = new StringBuilder("The study cannot be bound to the plan.");
        foreach (var issue in blocking.Take(MostInMessage))
        {
            message.Append(' ').Append(issue);
        }

        if (blocking.Length > MostInMessage)
        {
            message.Append(CultureInfo.InvariantCulture, $" There are {blocking.Length - MostInMessage} more in Issues.");
        }

        throw new InvalidOperationException(message.ToString());
    }
}
