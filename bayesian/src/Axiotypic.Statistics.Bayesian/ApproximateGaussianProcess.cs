// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics;
using System.Numerics.Tensors;
using System.Runtime.CompilerServices;
using Axiotypic.Numerics;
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
    private readonly CurvePoints _points;
    private readonly bool _isRebuilt;

    /// <param name="basis">The interval and the number of functions.</param>
    /// <param name="coefficients">The multiplier of each function.</param>
    /// <param name="points">The inputs of the curve.</param>
    /// <param name="isRebuilt">Whether the inputs are those of an update, and not those of the fit.</param>
    internal ApproximateGaussianProcess(HilbertSpaceBasis basis, Expr coefficients, CurvePoints points, bool isRebuilt = false)
    {
        _points = points;
        _isRebuilt = isRebuilt;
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

    /// <summary>Fits a straight line to the curve, by least squares at the inputs that came with it.</summary>
    /// <param name="at">The input at which to give the level. It can lie outside the interval. Use 24 if the model
    /// multiplies its slope by x − 24.</param>
    /// <returns>The value of the line at <paramref name="at"/>, and the change in the line for each unit of input.</returns>
    /// <remarks>
    /// <para>
    /// In a model with a level, a slope and a curve, the curve can take up a level and a slope of its own. The sampler can
    /// then need many short steps. To sample the level and slope of the whole curve instead, add this line to the means of
    /// the two priors, and subtract it again to get the original values.
    /// </para>
    /// <para>
    /// An input that occurs twice counts twice. Both results are fixed weighted sums of <see cref="Coefficients"/>, so their
    /// cost in each evaluation does not depend on the number of inputs. They add nothing to the model until you use them.
    /// </para>
    /// </remarks>
    /// <example>
    /// The priors are level ~ Normal(3.5, 1) and slope ~ Normal(0.5, 0.3).
    /// <code>
    /// var (lineLevel, lineSlope) = trend.StraightLine();
    /// var wholeLevel = model.Parameter("whole level", new Normal(3.5 + lineLevel, 1));
    /// var wholeSlope = model.Parameter("whole slope", new Normal(0.5 + lineSlope, 0.3));
    /// var level = model.Deterministic("level", wholeLevel - lineLevel);
    /// var slope = model.Deterministic("slope", wholeSlope - lineSlope);
    /// </code>
    /// </example>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="at"/> is not finite.</exception>
    /// <exception cref="InvalidOperationException">There are fewer than two distinct inputs, the curve comes from
    /// <see cref="UpdateModel.FittedCurve(string, ReadOnlySpan{double})"/>, or <paramref name="at"/> is so far
    /// away that a weight of the level is too large for a <see cref="double"/>.</exception>
    public (Expr Level, Expr Slope) StraightLine(double at = 0)
    {
        if (!double.IsFinite(at))
        {
            throw new ArgumentOutOfRangeException(nameof(at), at, "The input must be finite.");
        }

        CheckHasRowsOfFit("straight line");
        if (_index.Count < 2)
        {
            throw new InvalidOperationException(
                "A straight line needs two or more distinct inputs, and this curve has one. Use Average for a model without a slope.");
        }

        // At an extreme scale the weights of the slope can round to zero, although the slope itself does not. So divide last.
        var (level, change, unit) = _points.LineWeights(at);
        return (WeightedSum(level), WeightedSum(change) / unit);
    }

    /// <summary>Calculates the average of the curve at the inputs that came with it.</summary>
    /// <remarks>
    /// Use this in place of <see cref="StraightLine"/> for a model with a level and no slope. An input that occurs twice
    /// counts twice. The result is a fixed weighted sum of <see cref="Coefficients"/>. It adds nothing to the model until you
    /// use it.
    /// </remarks>
    /// <exception cref="InvalidOperationException">The curve comes from
    /// <see cref="UpdateModel.FittedCurve(string, ReadOnlySpan{double})"/>.</exception>
    public Expr Average()
    {
        CheckHasRowsOfFit("average");
        return WeightedSum(_points.AverageWeights());
    }

    // A matrix with one row.
    private Expr WeightedSum(double[] weights) => new(Operation.Dot, 1, Coefficients, data: weights);

    private void CheckHasRowsOfFit(string quantity)
    {
        if (_isRebuilt)
        {
            throw new InvalidOperationException($"The {quantity} of a curve belongs to the inputs of the fit, and a curve from "
                + "FittedCurve has other inputs. Record the values that you need in the model of the fit.");
        }
    }
}

/// <summary>The basis functions at each distinct input, and the distinct input of each row.</summary>
internal sealed class CurvePoints
{
    private readonly int[] _rows;
    private readonly double[] _points;
    private readonly double[] _functions;
    private readonly double[] _unique;

    internal CurvePoints(HilbertSpaceBasis basis, ReadOnlySpan<double> inputs)
    {
        (Index, _points, _rows) = CurveInputs.Group(inputs);
        // One column per basis function, as Operation.Dot reads its matrix. The basis refuses an input outside the interval.
        var count = _points.Length;
        if ((long)count * basis.Count > Array.MaxLength)
        {
            throw new ArgumentOutOfRangeException(nameof(inputs), count,
                $"The number of distinct inputs times {basis.Count} functions must not exceed {Array.MaxLength}.");
        }

        _functions = new double[count * basis.Count];
        _unique = count == _rows.Length ? [] : new double[count];
        // An axis of length one must have a stride of zero.
        basis.Evaluate(_points, new TensorSpan<double>(_functions, [count, basis.Count],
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

    /// <summary>Gives the average of each basis function over the rows.</summary>
    internal double[] AverageWeights() => Averages(RowsPerPoint());

    /// <summary>Gives the value at one input of the least-squares line through each basis function, and the change in the
    /// line over a distance of <c>Unit</c>.</summary>
    /// <remarks>There must be two or more distinct inputs.</remarks>
    internal (double[] Level, double[] Change, double Unit) LineWeights(double at)
    {
        // Measure from the middle of the inputs, in units of the largest distance from it. Inputs far from zero then lose no
        // digits, no difference overflows, and the squares below neither overflow nor round to zero.
        var count = RowsPerPoint();
        var origin = (_points.Min() / 2) + (_points.Max() / 2);
        var distance = Array.ConvertAll(_points, point => point - origin);
        var unit = Math.Abs(TensorPrimitives.MaxMagnitude(distance));
        double center = 0;
        for (var i = 0; i < distance.Length; i++)
        {
            distance[i] /= unit;
            center += count[i] * distance[i];
        }

        center /= _rows.Length;
        double spread = 0;
        var pull = new double[distance.Length];
        for (var i = 0; i < distance.Length; i++)
        {
            var deviation = distance[i] - center;
            pull[i] = count[i] * deviation;
            spread += pull[i] * deviation;
        }

        var level = Averages(count);
        var change = new double[level.Length];
        var height = new double[distance.Length];

        // Half the distance to the input fits in a double, and the whole distance may not.
        var half = (at / 2) - (origin / 2);
        var steps = half / unit;
        for (var j = 0; j < change.Length; j++)
        {
            // Rounding leaves a small sum in the pulls. Without a reference height, that sum would give a slope to a function
            // with the same value at every input.
            var function = Function(j);
            for (var i = 0; i < height.Length; i++)
            {
                height[i] = function[i] - function[0];
            }

            change[j] = PinnedPrimitives.Dot(height, pull) / spread;

            // The number of steps can be too large for a double when the level is not.
            var reach = double.IsFinite(steps) ? steps * change[j] : half * (change[j] / unit);
            level[j] += (2 * reach) - (center * change[j]);
            if (!double.IsFinite(level[j]))
            {
                throw new InvalidOperationException(
                    "The level of the line is too large for a double at this input. Use an input nearer to those of the curve.");
            }
        }

        return (level, change, unit);
    }

    // The values of one basis function at the distinct inputs.
    private ReadOnlySpan<double> Function(int j) => _functions.AsSpan(j * _points.Length, _points.Length);

    private double[] RowsPerPoint()
    {
        var count = new double[_points.Length];
        foreach (var row in _rows)
        {
            count[row]++;
        }

        return count;
    }

    private double[] Averages(double[] count)
    {
        var averages = new double[_functions.Length / _points.Length];
        for (var j = 0; j < averages.Length; j++)
        {
            averages[j] = PinnedPrimitives.Dot(Function(j), count) / _rows.Length;
        }

        return averages;
    }
}
