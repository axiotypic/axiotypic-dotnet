// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Diagnostics.CodeAnalysis;
using System.Numerics;
using System.Runtime.CompilerServices;
using Axiotypic.Statistics.Modeling;

namespace Axiotypic.Statistics.Bayesian;

internal enum Operation
{
    Parameter, Fitted, Constant, Add, Subtract, Multiply, Divide, Negate, Exp, Log, Logistic, ScaledLogistic, LogLogistic, Sum, Gather, Dot,
    PartialCorrelation, LogSechSquaredHalf, Concat, PredictiveNormal, GaussianProcess, BetaShapeFromLogit,
    LogGamma, BetaLogit, BetaData, BetaBinomial, Binomial, BinomialOfLog, BinomialOfLogit, Poisson, SpectralWeights, LogSumExp, LogAddExp,
    Max, Min, Sqrt, Expm1, Log1mExp, CumulativeSum,
    Phi, LogPhi, BinomialOfProbit,
    InverseCloglog, LogInverseCloglog, CloglogSurvival, LogCloglogSurvival, BinomialOfCloglog,
    BetaShapeFromCloglog, BetaShapeFromCloglogSurvival, BetaProbit, BetaCloglog,
    PoissonRange,
    MultivariateNormal,
    GammaLog, GammaData, InverseGammaData, GammaScaleLog, GammaScaleData,
    StudentT, HalfStudentTLog, StudentTMean, HalfStudentTMean, NegativeBinomial, NegativeBinomialLog,
    NormalPrior, NormalData,
    Custom,
    Thresholds, OrderedLogistic,
    LogProportions, Multinomial, MultinomialOfLog,
    ValueRange,
    ZeroSum,
    Categorical,
    LogProbability,
}

/// <summary>A calculation that produces one number or a vector when the model supplies parameter values.</summary>
/// <remarks>
/// Arithmetic pairs elements by position. A single value applies to every element of the other operand, so
/// <c>2 * Expr.Constant([1.0, 3.0]) + 1</c> represents [3, 7]. Multiplication works element by element.
/// For a matrix product use
/// <see cref="Functions.Dot(System.Numerics.Tensors.ReadOnlyTensorSpan{double}, Expr)"/>.
/// <para>
/// Combining incompatible lengths, different models or different group levels throws <see cref="ArgumentException"/>.
/// Use an index to select or repeat elements, as in <c>effect[2]</c> for one element or <c>effect[groups]</c> for the
/// group of each row.
/// </para>
/// <para>
/// A finite number converts to an expression, so <c>Functions.Clip(x, 0, 1)</c> needs no call to
/// <see cref="Constant(double)"/>. Check a number that you calculate before you pass it. The conversion refuses NaN and the
/// infinities. If the number was for an argument of a method, the error cannot name that argument.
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
        Runs = operation == Operation.Gather ? RowRuns.Find(indices) : null;
        Owner = owner ?? left?.Owner ?? right?.Owner;
        Offset = offset;
    }

    // Copies a node, so that code that reads the operation of a value finds the same one.
    private Expr(Expr value, Expr? source, Dimension? names, Dimension? dimension)
    {
        Dimension = dimension;
        Operation = value.Operation;
        Process = value.Process;
        Multivariate = value.Multivariate;
        Ranges = value.Ranges;
        Categorical = value.Categorical;
        Weights = value.Weights;
        Function = value.Function;
        Check = value.Check;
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

    /// <summary>Gets the number zero, which lets F# add up expressions, for example with <c>Array.sum</c>.</summary>
    public static Expr Zero { get; } = Constant(0);

    /// <summary>Gets the number of values in this expression.</summary>
    public int Length { get; }

    /// <summary>Gets the value for the group of each row. The result has one element per row.</summary>
    /// <remarks>
    /// This is <see cref="Functions.ByRow"/>. It needs values with one element per group, such as
    /// <see cref="Model.ParameterBy(string, RealDistribution, GroupIndex)"/> declares, and the grouping that declared them
    /// or a <c>Map</c> of it to other rows.
    /// </remarks>
    /// <param name="groups">The group of each row.</param>
    /// <exception cref="ArgumentNullException">The grouping is null.</exception>
    /// <exception cref="ArgumentException">
    /// The values belong to another grouping or to none. A grouping that was created separately is another one, even if
    /// its groups have the same names.
    /// </exception>
    /// <exception cref="InvalidOperationException">The grouping comes from a file, which keeps no rows.</exception>
    [SuppressMessage("Design", "CA1043:Use integral or string argument for indexers",
        Justification = "The grouping carries the identity of its groups. Integer codes cannot show which grouping they belong to.")]
    public Expr this[GroupIndex groups]
    {
        get
        {
            ArgumentNullException.ThrowIfNull(groups);
            return HasGroupsOf(groups) ? Functions.ByRow(groups, this) : throw new ArgumentException(
                "The values belong to another grouping or to none. Look them up with the grouping that declared them.",
                nameof(groups));
        }
    }

    /// <summary>Gets one element. The first is at index 0.</summary>
    /// <remarks>This is <see cref="Functions.Gather"/> with one index.</remarks>
    /// <param name="index">The position of the element.</param>
    /// <exception cref="ArgumentOutOfRangeException">There is no element at this position.</exception>
    public Expr this[int index]
    {
        get
        {
            ArgumentOutOfRangeException.ThrowIfNegative(index);
            ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(index, Length);
            return Functions.Gather(this, [index]);
        }
    }

    /// <summary>Gets the elements at the given positions, in that order. The first is at index 0.</summary>
    /// <remarks>
    /// This is <see cref="Functions.Gather"/>. Positions can repeat. They cannot show which grouping they belong to, so
    /// prefer a <see cref="GroupIndex"/> for the groups of rows.
    /// </remarks>
    /// <param name="indices">One or more positions. The expression copies them.</param>
    /// <exception cref="ArgumentOutOfRangeException">There are no positions, or one has no element.</exception>
    [SuppressMessage("Design", "CA1043:Use integral or string argument for indexers",
        Justification = "The span holds integer positions, and one lookup reads all of them.")]
    public Expr this[ReadOnlySpan<int> indices] => Functions.Gather(this, indices);

    internal bool HasGroupsOf(GroupIndex groups) => GroupDimension?.Groups is { } declared && declared.SharesLevels(groups);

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
    internal (Expr? Left, Expr? Right) PairedOperands => _unnamed is not null || Operation is Operation.Add or Operation.Subtract or
        Operation.Multiply or Operation.Divide or Operation.Negate or Operation.Exp or Operation.Log or Operation.Logistic or
        Operation.ScaledLogistic or Operation.LogLogistic or Operation.LogGamma or Operation.LogAddExp or Operation.Max or
        Operation.Min or Operation.Sqrt or Operation.Expm1 or Operation.Log1mExp or Operation.CumulativeSum or
        Operation.BetaShapeFromLogit or Operation.Phi or Operation.LogPhi or Operation.InverseCloglog or
        Operation.LogInverseCloglog or Operation.CloglogSurvival or Operation.LogCloglogSurvival or
        Operation.BetaShapeFromCloglog or Operation.BetaShapeFromCloglogSurvival or Operation.LogProbability
        ? (_left, _right) : default;

    /// <summary>Returns this value with element names, and leaves this expression as it is.</summary>
    internal Expr WithNames(Dimension names) => new(this, this, names, Dimension);

    /// <summary>Returns this value with the names that another expression has for the same elements.</summary>
    internal Expr WithNamesOf(Expr source) => new(this, source, null, Dimension);

    /// <summary>Returns this value without groups or element names, for a result that has only its own.</summary>
    internal Expr WithoutDimension() => new(this, null, null, null);

    // Element names stay on the parameter. Only groups pass from an expression to the next one.
    internal Dimension? Dimension { get; }
    internal Dimension? GroupDimension => Dimension?.Groups is null ? null : Dimension;
    internal Operation Operation { get; }
    internal RangeLikelihood? Ranges { get; init; }
    internal GaussianProcessNode? Process { get; init; }
    internal Categorical? Categorical { get; init; }
    internal MultivariateNormalNode? Multivariate { get; init; }
    internal SpectralWeightsNode? Weights { get; init; }
    internal CustomFunctionNode? Function { get; init; }
    internal LogProbabilityCheck? Check { get; init; }

    /// <summary>Gets whether these are group effects that add up to zero. Every one depends on all the sampled values, so a
    /// copy for some rows keeps them all.</summary>
    internal bool IsZeroSum { get; init; }

    // Null where the node has nothing to gain from them. A copy that only adds names is never evaluated and has neither.
    internal RepeatedCounts? Repeated { get; init; }
    internal RowRuns? Runs { get; }
    internal Expr? Left { get; }
    internal Expr? Right { get; }
    internal double[]? Data { get; }
    internal int[]? Indices { get; }
    internal object? Owner { get; }
    internal int Offset { get; }

    /// <summary>Creates a finite scalar constant.</summary>
    /// <param name="value">The number. It must be finite.</param>
    /// <exception cref="ArgumentOutOfRangeException">The number is NaN or infinite.</exception>
    public static Expr Constant(double value)
    {
        if (!double.IsFinite(value))
        {
            throw new ArgumentOutOfRangeException(nameof(value), value, "A constant must be finite.");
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

    // A null array would convert to an empty span, which has another error.
    private static Expr FromArray(double[] values, string parameter)
    {
        ArgumentNullException.ThrowIfNull(values, parameter);
        return Constant(values, parameter);
    }

    /// <summary>Converts a finite number to a constant expression.</summary>
    /// <remarks>
    /// If the number is not finite, the error names <c>value</c>, the number being converted. When the expression is for
    /// an argument of a method, the conversion runs before that method, so the error cannot name the argument. Check a
    /// calculated number first if the error should name it. <see cref="Constant(double)"/> and <see cref="FromDouble"/> do
    /// the same conversion explicitly.
    /// </remarks>
    /// <param name="value">The number. It must be finite.</param>
    /// <exception cref="ArgumentOutOfRangeException">The number is NaN or infinite.</exception>
    [SuppressMessage("Design", "CA1065:Do not raise exceptions in unexpected locations",
        Justification = "Nearly every call here passes a finite literal. A constant that is not finite must not enter a model.")]
    public static implicit operator Expr(double value) => double.IsFinite(value)
        ? Constant(value)
        : throw new ArgumentOutOfRangeException(nameof(value), value, "A number must be finite to convert to an expression. " +
            "Here 'value' is that number, and not an argument of a method that receives the expression.");

    /// <summary>Adds the operands.</summary>
    public static Expr operator +(Expr left, Expr right) => Binary(Operation.Add, left, right);
    /// <summary>Subtracts the right operand from the left.</summary>
    public static Expr operator -(Expr left, Expr right) => Binary(Operation.Subtract, left, right);
    /// <summary>Multiplies the operands.</summary>
    public static Expr operator *(Expr left, Expr right) => Binary(Operation.Multiply, left, right);
    /// <summary>Divides the left operand by the right.</summary>
    public static Expr operator /(Expr left, Expr right) => Binary(Operation.Divide, left, right);
    // F# does not convert a number or an array for an operator, so each operator also takes both.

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

    /// <summary>Adds an expression and a vector of finite numbers.</summary>
    /// <remarks>
    /// The result copies the array, as <see cref="Constant(ReadOnlySpan{double})"/> does. An array or expression with one
    /// value pairs with every element of the other operand.
    /// </remarks>
    /// <exception cref="ArgumentNullException">An operand is null.</exception>
    /// <exception cref="ArgumentException">
    /// The array is empty or holds a value that is not finite, or the lengths differ and neither is 1.
    /// </exception>
    public static Expr operator +(Expr left, double[] right) => left + FromArray(right, nameof(right));
    /// <summary>Adds a vector of finite numbers and an expression.</summary>
    /// <inheritdoc cref="operator +(Expr, double[])" path="/remarks|/exception"/>
    public static Expr operator +(double[] left, Expr right) => FromArray(left, nameof(left)) + right;
    /// <summary>Subtracts a vector of finite numbers from an expression.</summary>
    /// <inheritdoc cref="operator +(Expr, double[])" path="/remarks|/exception"/>
    public static Expr operator -(Expr left, double[] right) => left - FromArray(right, nameof(right));
    /// <summary>Subtracts an expression from a vector of finite numbers.</summary>
    /// <inheritdoc cref="operator +(Expr, double[])" path="/remarks|/exception"/>
    public static Expr operator -(double[] left, Expr right) => FromArray(left, nameof(left)) - right;
    /// <summary>Multiplies an expression by a vector of finite numbers.</summary>
    /// <inheritdoc cref="operator +(Expr, double[])" path="/remarks|/exception"/>
    public static Expr operator *(Expr left, double[] right) => left * FromArray(right, nameof(right));
    /// <summary>Multiplies a vector of finite numbers by an expression.</summary>
    /// <inheritdoc cref="operator +(Expr, double[])" path="/remarks|/exception"/>
    public static Expr operator *(double[] left, Expr right) => FromArray(left, nameof(left)) * right;
    /// <summary>Divides an expression by a vector of finite numbers.</summary>
    /// <inheritdoc cref="operator +(Expr, double[])" path="/remarks|/exception"/>
    public static Expr operator /(Expr left, double[] right) => left / FromArray(right, nameof(right));
    /// <summary>Divides a vector of finite numbers by an expression.</summary>
    /// <inheritdoc cref="operator +(Expr, double[])" path="/remarks|/exception"/>
    public static Expr operator /(double[] left, Expr right) => FromArray(left, nameof(left)) / right;

    /// <summary>Negates every value.</summary>
    public static Expr operator -(Expr value) => Unary(Operation.Negate, value);

    /// <summary>Creates a finite scalar constant, as <see cref="Constant(double)"/> does.</summary>
    /// <param name="value">The number. It must be finite.</param>
    /// <exception cref="ArgumentOutOfRangeException">The number is NaN or infinite.</exception>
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
