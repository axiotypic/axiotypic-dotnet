// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics;
using System.Numerics.Tensors;
using System.Runtime.CompilerServices;
using Axiotypic.Numerics;
using Axiotypic.Numerics.GaussianProcesses;

namespace Axiotypic.Bayesian;

/// <summary>A smooth curve on an interval, made from a fixed number of sine waves.</summary>
/// <remarks>
/// <para>
/// The curve is f(x) = Σⱼ cⱼ φⱼ(x), where φⱼ are the functions of <see cref="HilbertSpaceBasis"/> and cⱼ = wⱼ zⱼ. The
/// weights w come from the length scale and the variance, and the values z are independent standard normals. This
/// approximates a zero-mean Gaussian process with a squared exponential kernel.
/// </para>
/// <para>
/// See Riutort-Mayol, Bürkner, Andersen, Solin and Vehtari (2023), Practical Hilbert space approximate Bayesian Gaussian
/// processes for probabilistic programming, Statistics and Computing 33:17, https://doi.org/10.1007/s11222-022-10167-2.
/// </para>
/// </remarks>
public sealed class ApproximateGaussianProcess
{
    private readonly Dictionary<double, int> _index;
    private readonly Expr _unique;

    internal ApproximateGaussianProcess(HilbertSpaceBasis basis, Expr coefficients, CurvePoints points)
    {
        Basis = basis;
        Coefficients = coefficients;
        _index = points.Index;
        // Values recorded from this expression are marked in a file. Those from At are not, because the library cannot tell
        // whether its inputs came from the data.
        var rows = new Dimension("input", points.RowCount) { HasTrainingRows = true };
        _unique = points.Evaluate(coefficients, points.HasRepeats ? null : rows);
        Values = points.ToRows(_unique, rows);
    }

    /// <summary>Gets the interval and the number of basis functions.</summary>
    public HilbertSpaceBasis Basis { get; }

    /// <summary>Gets the coefficient of each basis function, lowest frequency first.</summary>
    /// <remarks>Each coefficient already includes its weight, so it needs neither the length scale nor the variance.</remarks>
    public Expr Coefficients { get; }

    /// <summary>Gets the curve at the inputs that came with it, in their order. Repeated inputs share a value.</summary>
    public Expr Values { get; }

    /// <summary>Evaluates the same curve at any inputs in the interval, in their order. Repeated inputs share a value.</summary>
    /// <exception cref="ArgumentException">There are no inputs.</exception>
    /// <exception cref="ArgumentOutOfRangeException">An input is not a number or lies outside the interval, or there are too
    /// many distinct inputs for one array of basis functions.</exception>
    public Expr At(ReadOnlySpan<double> inputs)
    {
        // Points that already have a value share it, so the graph evaluates each of them once.
        var rows = new int[inputs.Length];
        var known = !inputs.IsEmpty;
        for (var i = 0; known && i < rows.Length; i++)
        {
            known = _index.TryGetValue(inputs[i], out rows[i]);
        }

        if (known)
        {
            return Functions.Gather(_unique, rows);
        }

        var points = new CurvePoints(Basis, inputs);
        return points.ToRows(points.Evaluate(Coefficients));
    }

    /// <summary>Evaluates the same curve at inputs of any number type, after converting them to doubles.</summary>
    /// <remarks>The conversion can round, for example a large <see cref="long"/> or a <see cref="decimal"/>.</remarks>
    /// <exception cref="ArgumentException">An input is missing, not finite, out of range for a double or outside the
    /// interval, or there are none.</exception>
    [OverloadResolutionPriority(-1)]
    public Expr At<T>(ReadOnlySpan<T> inputs) where T : struct, INumberBase<T> =>
        At(NumericValues.ToDoubles(inputs, nameof(inputs)));
}

/// <summary>The basis functions at each distinct input, and the distinct input of each row.</summary>
internal sealed class CurvePoints
{
    private readonly int[] _rows;
    private readonly double[] _functions;
    private readonly double[] _unique;

    internal CurvePoints(HilbertSpaceBasis basis, ReadOnlySpan<double> inputs)
    {
        if (inputs.IsEmpty)
        {
            throw new ArgumentException("Supply one or more inputs.", nameof(inputs));
        }

        _rows = new int[inputs.Length];
        var points = new List<double>();
        for (var i = 0; i < inputs.Length; i++)
        {
            if (Index.TryAdd(inputs[i], points.Count))
            {
                points.Add(inputs[i]);
            }

            _rows[i] = Index[inputs[i]];
        }

        // One column per basis function, as Operation.Dot reads its matrix. The basis refuses an input outside the interval.
        var count = points.Count;
        if ((long)count * basis.Count > Array.MaxLength)
        {
            throw new ArgumentOutOfRangeException(nameof(inputs), count,
                $"The number of distinct inputs times {basis.Count} functions must not exceed {Array.MaxLength}.");
        }

        _functions = new double[count * basis.Count];
        _unique = count == _rows.Length ? [] : new double[count];
        // An axis of length one must have a stride of zero.
        basis.Evaluate(points.ToArray(), new TensorSpan<double>(_functions, [count, basis.Count],
            [count == 1 ? 0 : 1, basis.Count == 1 ? 0 : count]));
    }

    // Many different numbers can share a default hash code, and each lookup would then search them all.
    internal Dictionary<double, int> Index { get; } = new(SeededEqualityComparer<double>.Instance);

    internal int RowCount => _rows.Length;

    internal bool HasRepeats => Index.Count != _rows.Length;

    internal Expr Evaluate(Expr coefficients, Dimension? dimension = null) =>
        new(Operation.Dot, Index.Count, coefficients, data: _functions, dimension: dimension);

    // Writes one value per row, with the same bits as the graph.
    internal void Evaluate(ReadOnlySpan<double> coefficients, Span<double> values)
    {
        var count = Index.Count;
        if (count == _rows.Length)
        {
            VectorKernels.MultiplyByColumns(_functions, count, coefficients, values);
            return;
        }

        VectorKernels.MultiplyByColumns(_functions, count, coefficients, _unique);
        for (var i = 0; i < _rows.Length; i++)
        {
            values[i] = _unique[_rows[i]];
        }
    }

    // Without repeats the points are the rows, and a long likelihood can then evaluate the curve in blocks.
    internal Expr ToRows(Expr unique, Dimension? dimension = null) =>
        HasRepeats ? new Expr(Operation.Gather, _rows.Length, unique, indices: _rows, dimension: dimension) : unique;
}

public sealed partial class Dimension
{
    /// <summary>Gets the basis functions that the elements belong to, or null for any other dimension.</summary>
    /// <remarks>
    /// The independent normals and the coefficients of an approximate curve have such a dimension. Element j belongs to
    /// basis function j + 1, so frequencies rise from the lowest. The draws of a curve have no meaning without the center,
    /// half-width and count that this holds.
    /// </remarks>
    public HilbertSpaceBasis? Basis { get; private init; }

    /// <summary>Gets the kernel that an approximate curve stands for, or null for any other dimension.</summary>
    public GaussianProcessKernel? Kernel { get; private init; }

    // The normals have the same basis, and a curve calculated from them would lack the weights without any other sign.
    internal bool HoldsCoefficients { get; private init; }

    internal static Dimension ForBasis(HilbertSpaceBasis basis, bool holdsCoefficients) => new("frequency", basis.Count)
    {
        Basis = basis,
        Kernel = GaussianProcessKernel.SquaredExponential,
        HoldsCoefficients = holdsCoefficients,
    };
}

public sealed partial class Model
{
    /// <summary>Declares a smooth curve that approximates a Gaussian process with a squared exponential kernel.</summary>
    /// <param name="name">The name of the curve. The posterior keeps the independent normals under name.z and the
    /// coefficients, from which the curve can be rebuilt, under name.coefficients.</param>
    /// <param name="inputs">One input per row, inside the interval. Each distinct input is evaluated once.</param>
    /// <param name="basis">The interval and the number of basis functions. Leave room beyond the farthest input,
    /// now or in a later prediction, because the curve is zero at both ends.</param>
    /// <param name="lengthScale">A positive value in input units, such as a parameter with its own prior or a number.</param>
    /// <param name="variance">A positive value in squared units of the curve. Square a standard deviation.</param>
    /// <remarks>
    /// The cost of one evaluation is proportional to the number of distinct inputs times the number of basis functions.
    /// <see cref="GaussianProcess(string, ReadOnlySpan{double}, Expr, Expr, GaussianProcessKernel, double)"/> is exact and
    /// needs the cube of the number of distinct inputs. The posterior does not keep the values at the inputs. Record them
    /// with <see cref="Deterministic"/> if you need them.
    /// </remarks>
    /// <exception cref="ArgumentException">There are no inputs, a name is taken, or a parameter is not one value from this model.</exception>
    /// <exception cref="ArgumentOutOfRangeException">An input lies outside the interval, a fixed parameter is not positive, or
    /// there are too many distinct inputs for one array of basis functions.</exception>
    public ApproximateGaussianProcess ApproximateGaussianProcess(string name, ReadOnlySpan<double> inputs,
        HilbertSpaceBasis basis, Expr lengthScale, Expr variance)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        ArgumentNullException.ThrowIfNull(basis);
        CheckProcessParameter(lengthScale, nameof(lengthScale));
        CheckProcessParameter(variance, nameof(variance));
        var points = new CurvePoints(basis, inputs);
        var coefficientName = name + CoefficientSuffix;
        CheckAvailable(name + ".z");
        CheckAvailable(coefficientName);

        var weights = new Expr(Operation.SpectralWeights, basis.Count, Pack([lengthScale, variance]))
        {
            Weights = new SpectralWeightsNode(basis),
        };
        var z = Parameter(name + ".z", new Normal(0, 1), Dimension.ForBasis(basis, holdsCoefficients: false));
        var coefficients = Deterministic(coefficientName, new Expr(Operation.Multiply, basis.Count, weights, z,
            dimension: Dimension.ForBasis(basis, holdsCoefficients: true)));
        return new ApproximateGaussianProcess(basis, coefficients, points);
    }

    /// <summary>Declares an approximate curve at inputs of any number type. The conversion to doubles can round.</summary>
    /// <inheritdoc cref="ApproximateGaussianProcess(string, ReadOnlySpan{double}, HilbertSpaceBasis, Expr, Expr)"/>
    [OverloadResolutionPriority(-1)]
    public ApproximateGaussianProcess ApproximateGaussianProcess<T>(string name, ReadOnlySpan<T> inputs,
        HilbertSpaceBasis basis, Expr lengthScale, Expr variance) where T : struct, INumberBase<T> =>
        ApproximateGaussianProcess(name, NumericValues.ToDoubles(inputs, nameof(inputs)), basis, lengthScale, variance);

    internal const string CoefficientSuffix = ".coefficients";
}

public sealed partial class ModelScope
{
    /// <summary>Declares a smooth curve in this scope that approximates a Gaussian process.</summary>
    /// <inheritdoc cref="Model.ApproximateGaussianProcess(string, ReadOnlySpan{double}, HilbertSpaceBasis, Expr, Expr)"/>
    public ApproximateGaussianProcess ApproximateGaussianProcess(string name, ReadOnlySpan<double> inputs,
        HilbertSpaceBasis basis, Expr lengthScale, Expr variance) =>
        _model.ApproximateGaussianProcess(Qualify(name), inputs, basis, lengthScale, variance);

    /// <summary>Declares an approximate curve at inputs of any number type. The conversion to doubles can round.</summary>
    /// <inheritdoc cref="ApproximateGaussianProcess(string, ReadOnlySpan{double}, HilbertSpaceBasis, Expr, Expr)"/>
    [OverloadResolutionPriority(-1)]
    public ApproximateGaussianProcess ApproximateGaussianProcess<T>(string name, ReadOnlySpan<T> inputs,
        HilbertSpaceBasis basis, Expr lengthScale, Expr variance) where T : struct, INumberBase<T> =>
        _model.ApproximateGaussianProcess(Qualify(name), inputs, basis, lengthScale, variance);
}
