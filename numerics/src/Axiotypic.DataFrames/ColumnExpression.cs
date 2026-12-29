// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.DataFrames;

/// <summary>A named calculation on one or more columns. WithColumn runs it against the input frame.</summary>
public sealed class ColumnExpression
{
    internal ColumnExpression(string name, Func<FrameColumnIndex, ReadOnlySeries> evaluate) =>
        (Name, Evaluate) = (name, evaluate);

    /// <summary>Gets the name of the output column.</summary>
    public string Name { get; }

    internal Func<FrameColumnIndex, ReadOnlySeries> Evaluate { get; }

    // A feature plan can replay this built-in operation without accepting an arbitrary mapping delegate.
    internal ColumnRef<string>? TrimmedText { get; init; }
}
