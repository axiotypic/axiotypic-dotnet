// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Numerics.Data;

/// <summary>The first rejected field in a strict import. Source and selector exceptions propagate separately.</summary>
public sealed class FrameImportException : Exception
{
    internal FrameImportException(FrameImportIssue issue)
        : base($"Record {issue.RecordIndex}, column '{issue.Column}' expected {issue.ExpectedType}. Reason: {issue.Reason}.")
    {
        Issue = issue;
    }

    /// <summary>Gets the failing position and the field rule that failed.</summary>
    public FrameImportIssue Issue { get; }
}
