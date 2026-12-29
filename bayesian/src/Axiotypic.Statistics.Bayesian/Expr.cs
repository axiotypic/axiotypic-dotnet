// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics;
using System.Runtime.CompilerServices;

namespace Axiotypic.Statistics.Bayesian;

internal enum Operation
{
    Parameter, Fitted, Constant, Add, Subtract, Multiply, Divide, Negate, Exp, Log, Logistic, ScaledLogistic, LogLogistic, Sum, Gather, Dot,
    PartialCorrelation, LogSechSquaredHalf, Concat, PredictiveNormal, GaussianProcess, BetaShapeFromLogit,
    LogGamma, BetaLogit, BetaData, BetaBinomial, Binomial, BinomialOfLog, BinomialOfLogit, Poisson, SpectralWeights, LogSumExp, LogAddExp,
    Max, Min, Sqrt, Expm1, Log1mExp, CumulativeSum,
    PoissonRange,
    MultivariateNormal,
    GammaLog, GammaData, StudentT, HalfStudentTLog, StudentTMean, HalfStudentTMean, NegativeBinomial, NegativeBinomialLog,
}

/// <summary>A calculation that produces one number or a vector when the model supplies parameter values.</summary>
/// <remarks>
/// Arithmetic pairs elements by position. A single value applies to every element of the other operand, so
/// <c>2 * Expr.Constant([1.0, 3.0]) + 1</c> represents [3, 7]. Multiplication works element by element.
/// For a matrix product use
/// <see cref="Functions.Dot(System.Numerics.Tensors.ReadOnlyTensorSpan{double}, Expr)"/>.
/// <para>
/// Combining incompatible lengths, different models or different group levels throws <see cref="ArgumentException"/>.
/// Use <see cref="Functions.Gather"/> to select or repeat elements.
/// </para>
/// </remarks>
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
        Left = left?.Unnamed;
        Right = right?.Unnamed;
        _left = left;
        _right = right;
        Data = data;
        Indices = indices;
        Owner = owner ?? left?.Owner ?? right?.Owner;
        Offset = offset;
    }

    // Copies a node, so that code that reads the operation of a value finds the same one.
    private Expr(Expr value, Expr source, Dimension? names)
    {
        Dimension = value.Dimension;
        Operation = value.Operation;
        Process = value.Process;
        Multivariate = value.Multivariate;
        Weights = value.Weights;
        Length = value.Length;
        Left = value.Left;
        Right = value.Right;
        Data = value.Data;
        Indices = value.Indices;
        Owner = value.Owner;
        Offset = value.Offset;
        _unnamed = value.Unnamed;
        _left = source;
        _names = names;
    }

    /// <summary>Gets the number of values in this expression.</summary>
    public int Length { get; }

    internal static Expr Join(Expr left, Expr right) =>
        new(Operation.Concat, checked(left.Length + right.Length), left, right);

    // The operands as the caller passed them. In a copy that only adds names, the first is the value that it names.
    private readonly Expr? _left;
    private readonly Expr? _right;
    private readonly Expr? _unnamed;
    private readonly Dimension? _names;

    /// <summary>Gets the value without the names that a calculation gave it. A compiled graph holds only such values.</summary>
    /// <remarks>Names therefore never add a node to evaluate, or change the order of the additions in a gradient.</remarks>
    internal Expr Unnamed => _unnamed ?? this;

    /// <summary>Gets the dimension that names the elements here, if there is one.</summary>
    internal Dimension? NamedDimension => _unnamed is not null ? _names : Dimension is { HasLabels: true } ? Dimension : null;

    /// <summary>Gets the operands whose elements stay in their places, including any names from a calculation.</summary>
    internal ReadOnlySpan<Expr?> PairedOperands => _unnamed is not null || Operation is Operation.Add or Operation.Subtract or
        Operation.Multiply or Operation.Divide or Operation.Negate or Operation.Exp or Operation.Log or Operation.Logistic or
        Operation.ScaledLogistic or Operation.LogLogistic or Operation.LogGamma or Operation.LogAddExp or Operation.Max or
        Operation.Min or Operation.Sqrt or Operation.Expm1 or Operation.Log1mExp or Operation.CumulativeSum or
        Operation.BetaShapeFromLogit
        ? new Expr?[] { _left, _right } : default;

    /// <summary>Returns this value with element names, and leaves this expression as it is.</summary>
    internal Expr WithNames(Dimension names) => new(this, this, names);

    /// <summary>Returns this value with the names that another expression has for the same elements.</summary>
    internal Expr WithNamesOf(Expr source) => new(this, source, null);

    // Element names stay on the parameter. Only groups pass from an expression to the next one.
    internal Dimension? Dimension { get; }
    internal Dimension? GroupDimension => Dimension?.Groups is null ? null : Dimension;
    internal Operation Operation { get; }
    internal GaussianProcessNode? Process { get; init; }
    internal MultivariateNormalNode? Multivariate { get; init; }
    internal SpectralWeightsNode? Weights { get; init; }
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
    // F# does not convert a number for an operator, so each operator also takes one.

    /// <summary>Adds an expression and a finite number.</summary>
    public static Expr operator +(Expr left, double right) =>
        left + DistributionInputs.Constant(right, nameof(right));
    /// <summary>Adds a finite number and an expression.</summary>
    public static Expr operator +(double left, Expr right) =>
        DistributionInputs.Constant(left, nameof(left)) + right;
    /// <summary>Subtracts a finite number from an expression.</summary>
    public static Expr operator -(Expr left, double right) =>
        left - DistributionInputs.Constant(right, nameof(right));
    /// <summary>Subtracts an expression from a finite number.</summary>
    public static Expr operator -(double left, Expr right) =>
        DistributionInputs.Constant(left, nameof(left)) - right;
    /// <summary>Multiplies an expression by a finite number.</summary>
    public static Expr operator *(Expr left, double right) =>
        left * DistributionInputs.Constant(right, nameof(right));
    /// <summary>Multiplies a finite number by an expression.</summary>
    public static Expr operator *(double left, Expr right) =>
        DistributionInputs.Constant(left, nameof(left)) * right;
    /// <summary>Divides an expression by a finite number.</summary>
    public static Expr operator /(Expr left, double right) =>
        left / DistributionInputs.Constant(right, nameof(right));
    /// <summary>Divides a finite number by an expression.</summary>
    public static Expr operator /(double left, Expr right) =>
        DistributionInputs.Constant(left, nameof(left)) / right;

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
