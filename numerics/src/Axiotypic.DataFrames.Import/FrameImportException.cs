// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Numerics;

namespace Axiotypic.DataFrames.Import;

/// <summary>The first rejected field in a strict import, or a problem that stops a report too. Source and selector exceptions propagate separately.</summary>
public sealed class FrameImportException : Exception
{
    internal FrameImportException(FrameImportIssue issue)
        : this(issue, Describe(issue))
    {
    }

    internal FrameImportException(FrameImportIssue issue, string message)
        : base(message)
    {
        Issue = issue;
    }

    /// <summary>Gets the failing position and the field rule that failed.</summary>
    public FrameImportIssue Issue { get; }

    private static string Describe(FrameImportIssue issue)
    {
        string record = issue.StartLine is { } line
            ? $"Record {issue.RecordIndex} starting on line {line}"
            : $"Record {issue.RecordIndex}";
        if (issue.Reason == FrameImportReason.WrongFieldCount)
        {
            return $"{record} differs from the header width at input column {issue.InputColumn}.";
        }

        if (issue.Reason == FrameImportReason.WrongRecordLength)
        {
            return $"{record} does not have the length in the layout. The difference starts at position {issue.Position}.";
        }

        string column = issue.Column.Length == 0
            ? $"input column {issue.InputColumn}"
            : $"column '{MessageText.Describe(issue.Column)}'";
        if (issue.Position is { } position)
        {
            column += $" at position {position}";
        }

        return $"{record}, {column} expected {issue.ExpectedType}. Reason: {issue.Reason}.";
    }
}
