// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;
using Axiotypic.Modeling;

namespace Axiotypic.Bayesian;

/// <summary>Differentiable operations over symbolic values.</summary>
public static class Functions
{
    /// <summary>Applies the natural exponential.</summary>
    public static Expr Exp(Expr value) => Expr.Unary(Operation.Exp, value);

    /// <summary>Applies the natural logarithm on the positive real line.</summary>
    public static Expr Log(Expr value)
    {
        ArgumentNullException.ThrowIfNull(value);
        // Fuse before compilation so rounded probabilities and intermediate exponentials
        // cannot lose a finite log value or overflow its reverse pass.
        return value.Operation switch
        {
            Operation.Exp => value.Left!.WithNamesOf(value),
            Operation.Logistic => LogLogistic(value.Left!).WithNamesOf(value),
            Operation.Subtract when value.Left is { Operation: Operation.Constant, Data: [1.0] }
                && value.Right?.Operation == Operation.Logistic => Log1mLogistic(value.Right.Left!).WithNamesOf(value),
            _ => Expr.Unary(Operation.Log, value),
        };
    }

    /// <summary>Computes the log probability of success from a logit, including in both tails.</summary>
    public static Expr LogLogistic(Expr value) => Expr.Unary(Operation.LogLogistic, value);

    /// <summary>Computes the log probability of failure from a logit without subtracting from one.</summary>
    public static Expr Log1mLogistic(Expr value) => LogLogistic(-value);

    /// <summary>Applies the inverse logit.</summary>
    public static Expr Logistic(Expr value) => Expr.Unary(Operation.Logistic, value);

    /// <summary>Computes the natural logarithm of the gamma function on the positive real line.</summary>
    /// <remarks>
    /// The derivative is the digamma function. A value that is not positive has no result, so the density rejects
    /// the position. Differences of large values lose digits.
    /// </remarks>
    public static Expr LogGamma(Expr value) => Expr.Unary(Operation.LogGamma, value);

    /// <summary>Sums all elements into a single value.</summary>
    public static Expr Sum(Expr value) => Expr.Unary(Operation.Sum, value);

    /// <summary>Looks up one value per observation using a fitted group dimension, allowing repeated keys.</summary>
    public static Expr ByRow(GroupIndex groups, Expr effect)
    {
        ArgumentNullException.ThrowIfNull(groups);
        ArgumentNullException.ThrowIfNull(effect);
        if (effect.GroupDimension?.Groups is not { } dimension || !dimension.SharesLevels(groups))
        {
            throw new ArgumentException("Use an effect on the fitted group dimension.", nameof(effect));
        }

        if (groups.RowCount == 0)
        {
            throw new InvalidOperationException("TrainingDataRequired. A file does not keep the group of each training row. " +
                "Use Map to look up the keys of new rows.");
        }

        return Gather(effect, groups.Codes);
    }

    /// <summary>Gathers zero-based elements in row order. Indices may repeat.</summary>
    public static Expr Gather(Expr values, ReadOnlySpan<int> indices)
    {
        ArgumentNullException.ThrowIfNull(values);
        var copy = indices.ToArray();
        if (copy.Length == 0 || Array.Exists(copy, i => i < 0 || i >= values.Length))
        {
            throw new ArgumentOutOfRangeException(nameof(indices));
        }

        return new Expr(Operation.Gather, copy.Length, values, indices: copy);
    }

    /// <summary>Multiplies a fixed design by coefficients bound to its schema.</summary>
    public static Expr Dot(DesignMatrix design, CoefficientExpr coefficients)
    {
        ArgumentNullException.ThrowIfNull(design);
        ArgumentNullException.ThrowIfNull(coefficients);
        if (design.Schema != coefficients.Schema)
        {
            throw new ArgumentException("The coefficients belong to a different schema.", nameof(coefficients));
        }

        CheckMissing(design.Missing, nameof(design));
        return Dot(design.AsTensorSpan(), coefficients.Values);
    }

    /// <summary>Copies the logical entries of a rank-two matrix for multiplication by a symbolic vector.</summary>
    public static Expr Dot(ReadOnlyTensorSpan<double> matrix, Expr vector)
    {
        ArgumentNullException.ThrowIfNull(vector);
        if (matrix.Rank != 2 || matrix.Lengths[0] == 0 || matrix.Lengths[1] != vector.Length)
        {
            throw new ArgumentException("Supply a nonempty matrix with one column per vector element.", nameof(matrix));
        }

        // Store by column. A design has many rows and few columns, so the product and its
        // transpose each run as one long pass per column.
        var rows = checked((int)matrix.Lengths[0]);
        var data = new double[checked(rows * vector.Length)];
        for (var i = 0; i < rows; i++)
        {
            for (var j = 0; j < vector.Length; j++)
            {
                var x = matrix[i, j];
                if (!double.IsFinite(x))
                {
                    throw new ArgumentException($"Non-finite design value at row {i}, column {j}.", nameof(matrix));
                }

                data[(j * rows) + i] = x;
            }
        }

        return new Expr(Operation.Dot, rows, vector, data: data);
    }

    /// <summary>Selects a column by schema identity and copies its encoded values.</summary>
    public static Expr DesignColumn(DesignMatrix design, DesignColumn column)
    {
        ArgumentNullException.ThrowIfNull(design);
        ArgumentNullException.ThrowIfNull(column);
        if (column.Index < 0 || column.Index >= design.ColumnCount ||
            !ReferenceEquals(column, design.Schema.Columns[column.Index]))
        {
            throw new ArgumentException("The column belongs to a different schema.", nameof(column));
        }

        CheckMissing(design.Missing, nameof(design));
        var values = new double[design.RowCount];
        for (var i = 0; i < values.Length; i++)
        {
            values[i] = design[i, column.Index];
        }

        return Expr.Constant(values);
    }

    internal static void CheckMissing(IReadOnlyList<MissingObservation> missing, string parameterName)
    {
        if (missing.Count != 0)
        {
            throw new ArgumentException($"Missing '{missing[0].Input}' at row {missing[0].Row}.", parameterName);
        }
    }
}
