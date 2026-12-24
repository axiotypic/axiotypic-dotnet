// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Bayesian;

/// <summary>A function of one or two operands and fixed data that a graph evaluates by row, as a single operation.</summary>
/// <remarks>
/// A log density often has large parts that cancel. A function can cancel them by algebra, where separate operations
/// would round each part first. An operand has one value for all rows or one for each row. A result that is not finite
/// rejects the position. Each row depends only on its own operands and data, so any range of rows can run alone.
/// </remarks>
internal abstract class RowFunction
{
    /// <summary>Gets why a mean that is not a number does not exist, or null if such a value is an error.</summary>
    internal virtual string? MissingReason => null;

    /// <summary>Creates the node that applies this function.</summary>
    /// <param name="rows">The number of results.</param>
    /// <param name="x">The first operand.</param>
    /// <param name="y">The second operand, if the function has one.</param>
    /// <param name="data">Fixed columns with one value for each row, one column after another.</param>
    internal Expr Of(int rows, Expr x, Expr? y = null, double[]? data = null)
    {
        // The result keeps the groups that an operand has one value for, as elementwise arithmetic does.
        var groups = x.GroupDimension is { } first && first.Length == rows ? first
            : y?.GroupDimension is { } second && second.Length == rows ? second : null;
        return new(Operation.RowFunction, rows, x, y, data, dimension: groups) { Function = this };
    }

    /// <summary>Writes consecutive rows of a node, starting at the given row.</summary>
    /// <remarks>An operand with one value per row holds the same rows as the output.</remarks>
    internal abstract void Evaluate(Expr node, int first, ReadOnlySpan<double> x, ReadOnlySpan<double> y,
        Span<double> output);

    /// <summary>Adds the derivatives of the rows that <see cref="Evaluate"/> wrote. An empty target needs none.</summary>
    /// <remarks>Both targets are the same storage when one expression supplies both operands.</remarks>
    internal abstract void AddDerivatives(Expr node, int first, ReadOnlySpan<double> upstream, ReadOnlySpan<double> x,
        ReadOnlySpan<double> y, Span<double> dx, Span<double> dy);
}
