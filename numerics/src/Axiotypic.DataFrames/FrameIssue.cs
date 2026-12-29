// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Numerics;

namespace Axiotypic.DataFrames;

/// <summary>A single column mismatch. Positions start at zero.</summary>
/// <remarks>A message quotes a column name with control characters escaped and a long name shortened.</remarks>
public sealed class FrameIssue
{
    internal FrameIssue(FrameIssueCode code, string? name, Type? expectedType, int? index = null,
        int? secondIndex = null, Type? actualType = null)
    {
        Code = code;
        Name = name;
        ExpectedType = expectedType;
        Index = index;
        SecondIndex = secondIndex;
        ActualType = actualType;
    }

    /// <summary>Gets the kind of mismatch.</summary>
    public FrameIssueCode Code { get; }

    /// <summary>Gets the column name, or null for an unnamed extra column.</summary>
    public string? Name { get; }

    /// <summary>Gets the first matching position, or null when the column is missing.</summary>
    public int? Index { get; }

    /// <summary>Gets the second matching position for an ambiguous name, otherwise null.</summary>
    public int? SecondIndex { get; }

    /// <summary>Gets the required type, or null for an unexpected column.</summary>
    public Type? ExpectedType { get; }

    /// <summary>Gets the element type for a single match or extra column, otherwise null.</summary>
    public Type? ActualType { get; }

    /// <summary>Describes the mismatch, including both positions for a repeated name.</summary>
    public override string ToString()
    {
        var name = Name is null ? "" : $" '{MessageText.Describe(Name)}'";
        return Code switch
        {
            FrameIssueCode.Missing => $"The frame has no column{name}.",
            FrameIssueCode.Ambiguous => $"Columns {Index} and {SecondIndex} both have the name{name}. Use a position instead.",
            FrameIssueCode.WrongType when ActualType == ExpectedType =>
                $"Column {Index}{name} reports {ActualType} but does not supply a typed series for it.",
            FrameIssueCode.WrongType => $"Column {Index}{name} has element type {ActualType}. Expected {ExpectedType}.",
            _ => $"Column {Index}{name} is outside the schema.",
        };
    }
}
