// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Numerics;

/// <summary>A named calculation made with a column reference's Map method. WithColumn runs it against the input frame.</summary>
public sealed class ColumnExpression
{
    internal ColumnExpression(string name, Func<FrameColumnIndex, ReadOnlySeries> evaluate) =>
        (Name, Evaluate) = (name, evaluate);

    /// <summary>Gets the name of the output column.</summary>
    public string Name { get; }

    internal Func<FrameColumnIndex, ReadOnlySeries> Evaluate { get; }
}
