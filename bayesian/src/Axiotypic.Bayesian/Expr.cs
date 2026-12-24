// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics;
using System.Runtime.CompilerServices;

namespace Axiotypic.Bayesian;

internal enum Operation
{
    Parameter, Fitted, Constant, Add, Subtract, Multiply, Divide, Negate, Exp, Log, Logistic, LogLogistic, Sum, Gather, Dot,
    PartialCorrelation, LogSechSquaredHalf, Concat, PredictiveNormal, GaussianProcess,
    LogGamma, BetaLogit, BetaBinomial, Binomial, BinomialOfLog, LogSumExp, LogAddExp,
}

/// <summary>An immutable scalar or vector expression. Arithmetic is elementwise and broadcasts a single value.</summary>
public sealed class Expr
{
    internal Expr(Operation operation, int length, Expr? left = null, Expr? right = null,
        double[]? data = null, int[]? indices = null, object? owner = null, int offset = 0, Dimension? dimension = null)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(length);
        if (left?.Owner is not null && right?.Owner is not null && left.Owner != right.Owner)
        {
            throw new ArgumentException("Expressions belong to different models.");
        }

        Dimension = dimension;
        Operation = operation;
        Length = length;
        Left = left;
        Right = right;
        Data = data;
        Indices = indices;
        Owner = owner ?? left?.Owner ?? right?.Owner;
        Offset = offset;
    }

    /// <summary>Gets the number of values in this expression.</summary>
    public int Length { get; }

    // Element names stay on the parameter. Only groups pass from an expression to the next one.
    internal Dimension? Dimension { get; }
    internal Dimension? GroupDimension => Dimension?.Groups is null ? null : Dimension;
    internal Operation Operation { get; }
    internal GaussianProcessNode? Process { get; init; }
    internal Expr? Left { get; }
    internal Expr? Right { get; }
    internal double[]? Data { get; }
    internal int[]? Indices { get; }
    internal object? Owner { get; }
    internal int Offset { get; }

    /// <summary>Creates a finite scalar constant.</summary>
    public static Expr Constant(double value)
    {
        if (!double.IsFinite(value))
        {
            throw new ArgumentOutOfRangeException(nameof(value));
        }

        return new Expr(Operation.Constant, 1, data: [value]);
    }

    /// <summary>Copies a nonempty vector of finite values.</summary>
    public static Expr Constant(ReadOnlySpan<double> values) => Constant(values, nameof(values));

    /// <summary>Converts a nonempty vector of any number type to doubles.</summary>
    /// <remarks>The conversion can round, for example a large <see cref="long"/> or a <see cref="decimal"/>.</remarks>
    /// <exception cref="ArgumentException">A value is missing, not finite or out of range for a double.</exception>
    [OverloadResolutionPriority(-1)]
    public static Expr Constant<T>(ReadOnlySpan<T> values) where T : struct, INumberBase<T> =>
        Constant(NumericValues.ToDoubles(values, nameof(values)), nameof(values));

    internal static Expr Constant(ReadOnlySpan<double> values, string parameter)
    {
        var copy = values.ToArray();
        if (copy.Length == 0 || Array.Exists(copy, value => !double.IsFinite(value)))
        {
            throw new ArgumentException("Supply one or more finite values.", parameter);
        }

        return new Expr(Operation.Constant, copy.Length, data: copy);
    }

    /// <summary>Converts a scalar to a constant expression.</summary>
    public static implicit operator Expr(double value) => Constant(value);

    /// <summary>Adds the operands.</summary>
    public static Expr operator +(Expr left, Expr right) => Binary(Operation.Add, left, right);
    /// <summary>Subtracts the right operand from the left.</summary>
    public static Expr operator -(Expr left, Expr right) => Binary(Operation.Subtract, left, right);
    /// <summary>Multiplies the operands.</summary>
    public static Expr operator *(Expr left, Expr right) => Binary(Operation.Multiply, left, right);
    /// <summary>Divides the left operand by the right.</summary>
    public static Expr operator /(Expr left, Expr right) => Binary(Operation.Divide, left, right);
    /// <summary>Negates every value.</summary>
    public static Expr operator -(Expr value) => Unary(Operation.Negate, value);

    /// <summary>Creates a scalar expression without implicit conversion.</summary>
    public static Expr FromDouble(double value) => Constant(value);
    /// <summary>Adds two expressions.</summary>
    public static Expr Add(Expr left, Expr right) => left + right;
    /// <summary>Subtracts two expressions.</summary>
    public static Expr Subtract(Expr left, Expr right) => left - right;
    /// <summary>Multiplies two expressions.</summary>
    public static Expr Multiply(Expr left, Expr right) => left * right;
    /// <summary>Divides two expressions.</summary>
    public static Expr Divide(Expr left, Expr right) => left / right;
    /// <summary>Negates an expression.</summary>
    public static Expr Negate(Expr value) => -value;

    /// <summary>Finds whether an element comes from one that has the name of another element of a dimension.</summary>
    /// <remarks>
    /// This follows only the operations that keep each element in its place. A caller can pair different names, or use
    /// <see cref="Functions.Gather"/> to change the order.
    /// </remarks>
    internal bool HasOtherOrder(Dimension names)
    {
        var seen = new HashSet<Expr>(ReferenceEqualityComparer.Instance) { this };
        var next = new Stack<Expr>(seen);
        while (next.TryPop(out var node))
        {
            if (node.Dimension is { } dimension && names.Reorders(dimension))
            {
                return true;
            }

            if (!KeepsElements(node.Operation))
            {
                continue;
            }

            foreach (var input in (ReadOnlySpan<Expr?>)[node.Left, node.Right])
            {
                if (input is not null && seen.Add(input))
                {
                    next.Push(input);
                }
            }
        }

        return false;
    }

    // The operations that keep each element in its place and only change its value.
    private static bool KeepsElements(Operation operation) => operation is Operation.Add or Operation.Subtract or
        Operation.Multiply or Operation.Divide or Operation.Negate or Operation.Exp or Operation.Log or
        Operation.Logistic or Operation.LogLogistic or Operation.LogGamma or Operation.LogAddExp;

    /// <summary>Returns whether each result depends on one element of every operand that has several.</summary>
    /// <remarks>Add a new operation here only if that is true for all its operands.</remarks>
    internal static bool IsElementwise(Operation operation) => KeepsElements(operation) || operation is
        Operation.PartialCorrelation or Operation.LogSechSquaredHalf or Operation.BetaLogit or Operation.BetaBinomial or
        Operation.Binomial or Operation.BinomialOfLog;

    internal static Expr Unary(Operation op, Expr value)
    {
        ArgumentNullException.ThrowIfNull(value);
        var isTotal = op is Operation.Sum or Operation.LogSumExp;
        return new Expr(op, isTotal ? 1 : value.Length, value, dimension: isTotal ? null : value.GroupDimension);
    }

    internal static Expr Binary(Operation op, Expr left, Expr right)
    {
        ArgumentNullException.ThrowIfNull(left);
        ArgumentNullException.ThrowIfNull(right);
        if (left.Length != right.Length && left.Length != 1 && right.Length != 1)
        {
            throw new ArgumentException("Only a single value can broadcast to a different length.");
        }

        var dimension = left.GroupDimension ?? right.GroupDimension;
        if (left.GroupDimension is { } a && right.GroupDimension is { } b && !a.Groups!.SharesLevels(b.Groups!))
        {
            throw new ArgumentException("Expressions belong to different group dimensions.");
        }

        return new Expr(op, Math.Max(left.Length, right.Length), left, right,
            dimension: dimension?.Length == Math.Max(left.Length, right.Length) ? dimension : null);
    }
}
