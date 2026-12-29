// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;
using Axiotypic.Statistics.Modeling;

namespace Axiotypic.Statistics.Bayesian;

/// <summary>Differentiable operations over symbolic values.</summary>
public static class Functions
{
    /// <summary>Returns the larger of each pair of values. A single value pairs with every element.</summary>
    /// <remarks>At a tie the gradient gives half the weight to each operand.</remarks>
    /// <exception cref="ArgumentException">The lengths differ and neither is 1, or the models or groups differ.</exception>
    public static Expr Max(Expr left, Expr right) => Expr.Binary(Operation.Max, left, right);

    /// <summary>Returns the smaller of each pair of values. A single value pairs with every element.</summary>
    /// <remarks>At a tie the gradient gives half the weight to each operand.</remarks>
    /// <exception cref="ArgumentException">The lengths differ and neither is 1, or the models or groups differ.</exception>
    public static Expr Min(Expr left, Expr right) => Expr.Binary(Operation.Min, left, right);

    /// <summary>Limits each value to a range. Any of the three arguments can be a single value.</summary>
    /// <remarks>
    /// Computes <c>Min(Max(value, lower), upper)</c>. If the limits cross, the upper limit wins. Each comparison
    /// splits the gradient equally at a tie. If all three are equal, the value and lower limit each get a quarter
    /// and the upper limit gets half. Outside the limits the derivative with respect to the value is zero, so the
    /// No-U-Turn Sampler (NUTS) can get stuck there.
    /// </remarks>
    /// <exception cref="ArgumentException">The vector lengths, models or groups differ.</exception>
    public static Expr Clip(Expr value, Expr lower, Expr upper)
    {
        ArgumentNullException.ThrowIfNull(value);
        ArgumentNullException.ThrowIfNull(lower);
        ArgumentNullException.ThrowIfNull(upper);
        return Min(Max(value, lower), upper);
    }

    /// <summary>Returns the nonnegative square root of each element.</summary>
    /// <remarks>
    /// A negative input rejects the position. At zero the right slope is infinite. The gradient uses zero there
    /// so that a zero variance or a clipped value can have a finite gradient.
    /// </remarks>
    public static Expr Sqrt(Expr value) => Expr.Unary(Operation.Sqrt, value);

    /// <summary>Applies the natural exponential.</summary>
    public static Expr Exp(Expr value) => Expr.Unary(Operation.Exp, value);

    /// <summary>Computes exp(x) − 1 for each element, keeping small differences from one.</summary>
    /// <remarks>The derivative is exp(x), even where the value rounds to −1. An overflow rejects the position.</remarks>
    public static Expr Expm1(Expr value) => Expr.Unary(Operation.Expm1, value);

    /// <summary>Computes ln(1 + exp(x)) for each element without overflow for large positive x.</summary>
    /// <remarks>The derivative is the inverse logit of x.</remarks>
    public static Expr Softplus(Expr value)
    {
        ArgumentNullException.ThrowIfNull(value);
        return LogAddExp(value, 0);
    }

    /// <summary>Computes ln(1 − exp(x)) for each element, including x close to zero.</summary>
    /// <remarks>
    /// A positive input rejects the position. Zero gives minus infinity, the logarithm of zero. See
    /// <see cref="LogAddExp"/> for where a fit allows this value.
    /// </remarks>
    public static Expr Log1mExp(Expr value) => Expr.Unary(Operation.Log1mExp, value);

    /// <summary>Applies the natural logarithm on the positive real line.</summary>
    /// <remarks>
    /// For an exponential, an inverse logit or the complement of an inverse logit, the logarithm uses the original
    /// argument, even through <see cref="Gather"/>. This keeps a finite logarithm where a probability rounds to zero.
    /// </remarks>
    public static Expr Log(Expr value)
    {
        ArgumentNullException.ThrowIfNull(value);
        var (logit, logarithm) = ProbabilityInputs(value);
        if (logit is not null)
        {
            return LogLogistic(logit).WithNamesOf(value);
        }

        return logarithm?.WithNamesOf(value) ?? Expr.Unary(Operation.Log, value);
    }

    // Log and the likelihoods of counts can use the argument before an exponential or inverse logit rounds.
    // Walk a chain of lookups and complements iteratively, then apply them to the argument in their original order.
    internal static (Expr? Logit, Expr? Logarithm) ProbabilityInputs(Expr value)
    {
        Stack<Expr>? path = null;
        var hasComplement = false;
        while (value.Operation == Operation.Gather ||
            (value.Operation == Operation.Subtract && value.Left is { Operation: Operation.Constant, Data: [1.0] }))
        {
            (path ??= new()).Push(value);
            hasComplement |= value.Operation == Operation.Subtract;
            value = value.Operation == Operation.Gather ? value.Left! : value.Right!;
        }

        // Only a logit changes sign under a complement.
        if (value.Operation != Operation.Logistic && (value.Operation != Operation.Exp || hasComplement))
        {
            return default;
        }

        var input = value.Left!;
        while (path is not null && path.TryPop(out var step))
        {
            // The original lookup already checked and copied the indices.
            input = step.Operation == Operation.Gather
                ? new Expr(Operation.Gather, step.Length, input, indices: step.Indices)
                : -input;
        }

        return value.Operation == Operation.Logistic ? (input, null) : (null, input);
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

    /// <summary>Returns the running totals, each from the first element through the current one.</summary>
    /// <remarks>Each input contributes to its own total and every later one.</remarks>
    public static Expr CumulativeSum(Expr value) => Expr.Unary(Operation.CumulativeSum, value);

    /// <summary>Joins scalars and vectors in the given order, without repeating single values.</summary>
    /// <remarks>
    /// The result does not keep the array. One expression returns that expression. Joining several drops their
    /// element names and group dimensions.
    /// </remarks>
    /// <exception cref="ArgumentNullException">The array or an expression is null.</exception>
    /// <exception cref="ArgumentException">The array is empty or the expressions belong to different models.</exception>
    /// <exception cref="OverflowException">The combined length exceeds <see cref="int.MaxValue"/>.</exception>
    public static Expr Concat(params Expr[] values)
    {
        ArgumentNullException.ThrowIfNull(values);
        if (values.Length == 0)
        {
            throw new ArgumentException("Supply at least one expression.", nameof(values));
        }

        return Join(values);

        // A balanced tree avoids copying every earlier element for each new vector.
        static Expr Join(ReadOnlySpan<Expr> parts)
        {
            if (parts.Length == 1)
            {
                return parts[0] ?? throw new ArgumentNullException(nameof(values));
            }

            var split = parts.Length / 2;
            var left = Join(parts[..split]);
            var right = Join(parts[split..]);
            return new Expr(Operation.Concat, checked(left.Length + right.Length), left, right);
        }
    }

    /// <summary>Adds up numbers that are stored as natural logarithms, and returns the logarithm of the total.</summary>
    /// <remarks>
    /// This is ln(exp(x₁) + exp(x₂) + …), without the exponentials that round to zero below about −745 or overflow above
    /// about 709. It suits probabilities, whose logarithms are often that far from zero. The derivative for each element
    /// is its share of the total. The shares add up to one, and equal elements have equal shares.
    /// <para>
    /// An element can be minus infinity, the logarithm of zero, for something that is impossible. It then has a share of
    /// zero. See <see cref="LogAddExp"/> for the operations that can pass it on. If every element is minus infinity, so is
    /// the result.
    /// </para>
    /// </remarks>
    /// <param name="value">The logarithms. One element gives that element.</param>
    /// <returns>One value.</returns>
    public static Expr LogSumExp(Expr value) => Expr.Unary(Operation.LogSumExp, value);

    /// <summary>
    /// Adds pairs of numbers that are stored as natural logarithms, and returns the logarithm of each total.
    /// </summary>
    /// <remarks>
    /// This is ln(exp(x) + exp(y)) for each pair of elements, without the rounding that <see cref="LogSumExp"/>
    /// describes. A single value pairs with every element of the other operand. For more than two operands, combine two
    /// and then add the next one to the result.
    /// <para>
    /// A fit normally rejects a position where any value is infinite. It allows minus infinity in the operands of this
    /// function and of <see cref="LogSumExp"/> if it comes from <see cref="Log"/> or <see cref="Log1mExp"/> of zero
    /// or from the likelihood of a count. It can pass through <see cref="Sum"/>, <see cref="Gather"/>,
    /// <see cref="Concat"/>, an addition, or a subtraction of a finite value on the way. If a sum of finite values
    /// overflows, the fit rejects the position.
    /// Any other use of the same expression in the density rejects the position, and so do plus infinity and
    /// NaN. An output from <see cref="Model.Deterministic"/> does not reject a position, but it cannot store minus
    /// infinity. Sampling then throws <see cref="ArithmeticException"/>. Record the <see cref="Exp"/> of the expression
    /// instead.
    /// </para>
    /// <para>
    /// A probability that rounds to zero counts as impossible too, even if its true logarithm is the largest term. The
    /// total then leaves it out without a warning. Add the logarithms of small factors instead of taking
    /// <see cref="Log"/> of their product. The derivative through a term of minus infinity is zero. Where a probability
    /// is exactly zero but still changes with a parameter, the gradient leaves out that change.
    /// </para>
    /// </remarks>
    /// <param name="left">The first logarithms.</param>
    /// <param name="right">The second logarithms.</param>
    /// <returns>One value for each pair.</returns>
    /// <exception cref="ArgumentException">The lengths differ, and neither is 1.</exception>
    public static Expr LogAddExp(Expr left, Expr right) => Expr.Binary(Operation.LogAddExp, left, right);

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

        // A single coefficient can be an exponential or inverse logit inside a packed vector. Keep its
        // argument available to Log and the count likelihoods even if the value rounded to an endpoint.
        if (copy.Length == 1 && values.Operation == Operation.Concat)
        {
            var index = copy[0];
            var part = values;
            while (part.Operation == Operation.Concat)
            {
                var left = part.Left!;
                if (index < left.Length)
                {
                    part = left;
                }
                else
                {
                    index -= left.Length;
                    part = part.Right!;
                }
            }

            if (part.Length == 1 && part.Operation is Operation.Exp or Operation.Logistic)
            {
                return part;
            }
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
