// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics;
using Axiotypic.Statistics.Modeling.Tables;

namespace Axiotypic.Statistics.Categorical;

/// <summary>One margin total and its weight in a proof.</summary>
/// <remarks>
/// A proof is a weighted sum of margin totals. The same weights give each cell the sum of the weights of the totals that
/// count it.
/// </remarks>
public sealed class MarginWeight
{
    internal MarginWeight(IReadOnlyList<TableAxis> axes, int cell, long total, BigInteger weight) =>
        (Axes, Cell, Total, Weight) = (axes, cell, total, weight);

    /// <summary>Gets the axes of the margin. Empty for the grand total.</summary>
    public IReadOnlyList<TableAxis> Axes { get; }

    /// <summary>Gets the position of the total in its margin, with the last of <see cref="Axes"/> varying fastest.</summary>
    public int Cell { get; }

    /// <summary>Gets the margin total.</summary>
    public long Total { get; }

    /// <summary>Gets the weight, which is never zero.</summary>
    public BigInteger Weight { get; }
}
