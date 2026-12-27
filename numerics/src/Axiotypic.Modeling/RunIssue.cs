// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Collections.Immutable;
using System.Globalization;
using System.Text;

namespace Axiotypic.Modeling;

/// <summary>The reasons that a plan, a request and a study do not fit together.</summary>
public enum RunIssueCode
{
    /// <summary>The plan has no sample rule.</summary>
    SampleRuleRequired,
    /// <summary>The plan has no quantity to estimate.</summary>
    EstimandRequired,
    /// <summary>The plan does not say the unit of a numeric predictor.</summary>
    UnitRequired,
    /// <summary>The study has no unit for a predictor, or a different one from the plan.</summary>
    UnitMismatch,
    /// <summary>The study does not have a column that the plan reads.</summary>
    MissingColumn,
    /// <summary>The study has two or more columns with a name that the plan reads.</summary>
    DuplicateColumn,
    /// <summary>A column does not have the type that the plan declares.</summary>
    ColumnTypeMismatch,
    /// <summary>A row has no ID.</summary>
    MissingRowId,
    /// <summary>Two rows have the same ID.</summary>
    DuplicateRowId,
    /// <summary>A row has no value in a column that the plan reads.</summary>
    MissingValue,
    /// <summary>A row has an infinite value.</summary>
    NonfiniteValue,
    /// <summary>A category is not one of the levels in the plan.</summary>
    UnexpectedLevel,
    /// <summary>A count is not a whole number in range, or a row has more successes than trials.</summary>
    InvalidCount,
    /// <summary>The plan requires a grid, and the request does not have one.</summary>
    ExpectedGridRequired,
    /// <summary>The request has a grid, and the plan does not say which columns it describes.</summary>
    UnexpectedGrid,
    /// <summary>No row has a pair of group and age that is in the grid.</summary>
    MissingCell,
    /// <summary>Two rows have the same pair of group and age.</summary>
    DuplicateCell,
    /// <summary>A row has a pair of group and age that is not in the grid.</summary>
    UnexpectedCell,
    /// <summary>A row does not have the number of trials that the grid declares.</summary>
    TrialCountMismatch,
    /// <summary>The formula cannot give finite numbers for the study.</summary>
    DesignUndefined,
    /// <summary>The study has no rows in a group that a quantity compares.</summary>
    MissingGroup,
    /// <summary>The rows of the study cannot estimate a quantity.</summary>
    EstimandUnsupported,
    /// <summary>A quantity needs a number outside the range that its group has in the study.</summary>
    OutsideObservedRange,
}

/// <summary>One problem, or one fact to report, that the check of a study found.</summary>
/// <remarks>
/// The text can repeat a name or a level from the plan or the request, and a number from the study. It never repeats text
/// from a row, such as an ID. Rows are counted from zero.
/// </remarks>
public sealed class RunIssue
{
    internal RunIssue(RunIssueCode code, string path, string message, string? expected, string? observed, bool isBlocking)
    {
        Code = code;
        Path = path;
        Message = message;
        Expected = expected;
        Observed = observed;
        IsBlocking = isBlocking;
    }

    /// <summary>Gets the kind of issue.</summary>
    public RunIssueCode Code { get; }
    /// <summary>Gets whether the issue prevents the analysis. If it does not, report it with the results.</summary>
    public bool IsBlocking { get; }
    /// <summary>Gets the part of the plan, the request or the study that the issue is about, such as "data.trials[3]".</summary>
    public string Path { get; }
    /// <summary>Gets a description of the issue in English, with what to do about it where that is known.</summary>
    public string Message { get; }
    /// <summary>Gets what the plan or the request needs, or null if there is no single value.</summary>
    public string? Expected { get; }
    /// <summary>Gets what the study has, or null if there is no value or the value is text from a row.</summary>
    public string? Observed { get; }

    /// <summary>Gives the code, the path and the message.</summary>
    public override string ToString() => $"{Code} at {Path}: {Message}";
}

/// <summary>Everything that the check of one study found, in an order that depends only on the inputs.</summary>
public sealed class PlanCheck
{
    internal PlanCheck(ImmutableArray<RunIssue> issues) => Issues = issues;

    /// <summary>Gets the issues, including those that do not prevent the analysis.</summary>
    public IReadOnlyList<RunIssue> Issues { get; }

    /// <summary>Does nothing if the study fits the plan.</summary>
    /// <exception cref="InvalidOperationException">An issue prevents the analysis. The message lists the first ten.</exception>
    public void ThrowIfInvalid()
    {
        const int limit = 10;
        var blocking = Issues.Where(issue => issue.IsBlocking).ToArray();
        if (blocking.Length == 0)
        {
            return;
        }

        var text = new StringBuilder("The study does not fit the plan.");
        foreach (var issue in blocking.Take(limit))
        {
            text.Append('\n').Append(issue);
        }

        if (blocking.Length > limit)
        {
            text.Append(CultureInfo.InvariantCulture, $"\nThere are {blocking.Length - limit} more issues.");
        }

        throw new InvalidOperationException(text.ToString());
    }
}
