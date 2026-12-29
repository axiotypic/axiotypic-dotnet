// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics;
using System.Numerics.Tensors;
using System.Runtime.CompilerServices;
using Axiotypic.Statistics.GaussianProcesses;

namespace Axiotypic.Statistics.Bayesian;

/// <summary>A smooth curve on an interval, made from a fixed number of sine waves.</summary>
/// <remarks>
/// <para>
/// Each wave captures variation at a different frequency. The first varies most slowly. Using more waves
/// allows the approximation to represent changes over shorter distances.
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
        // If every point already has a value, the graph can reuse the whole set.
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
        (Index, var points, _rows) = CurveInputs.Group(inputs);
        // One column per basis function, as Operation.Dot reads its matrix. The basis refuses an input outside the interval.
        var count = points.Length;
        if ((long)count * basis.Count > Array.MaxLength)
        {
            throw new ArgumentOutOfRangeException(nameof(inputs), count,
                $"The number of distinct inputs times {basis.Count} functions must not exceed {Array.MaxLength}.");
        }

        _functions = new double[count * basis.Count];
        _unique = count == _rows.Length ? [] : new double[count];
        // An axis of length one must have a stride of zero.
        basis.Evaluate(points, new TensorSpan<double>(_functions, [count, basis.Count],
            [count == 1 ? 0 : 1, basis.Count == 1 ? 0 : count]));
    }

    internal Dictionary<double, int> Index { get; }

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
