// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Numerics.RandomNumbers;
using Axiotypic.Statistics.Distributions;

namespace Axiotypic.Statistics.Bayesian;

/// <summary>A continuous distribution conditional on the value falling between fixed limits.</summary>
/// <remarks>
/// Use this when values outside the limits never enter the sample. Each density is divided by the probability
/// of inclusion. For a row that was recorded but whose value is only known to lie in a range, use
/// <see cref="ValueRange"/>. The supported distributions are Normal, LogNormal, HalfNormal, Exponential,
/// Uniform and Weibull. A truncated distribution can also serve as a prior or generate future observations.
/// A truncated Weibull can be simulated but supplies no conditional mean to PredictExpectedResponse.
/// </remarks>
public sealed class Truncated : RealDistribution
{
    private readonly Interval[] _limits;
    private readonly DistributionSupport[] _supports;
    private readonly bool _unchanged;

    /// <summary>Applies the same limits to every element. Omit either end to leave that side open.</summary>
    /// <exception cref="ArgumentNullException">The distribution is null.</exception>
    /// <exception cref="ArgumentException">The distribution is unsupported or the interval has no probability.</exception>
    public Truncated(RealDistribution distribution, double lower = double.NegativeInfinity, double upper = double.PositiveInfinity)
        : this(distribution, [lower], [upper])
    {
    }

    /// <summary>Copies one lower and upper limit per row. An empty span leaves that side open. A single limit applies to all rows.</summary>
    /// <remarks>Use negative or positive infinity to leave one end open in a particular row.</remarks>
    /// <exception cref="ArgumentNullException">The distribution is null.</exception>
    /// <exception cref="ArgumentException">The lengths disagree, the distribution is unsupported or a row has no probability.</exception>
    public static Truncated ByRow(RealDistribution distribution, ReadOnlySpan<double> lower = default,
        ReadOnlySpan<double> upper = default) => new(distribution, lower, upper);

    private Truncated(RealDistribution distribution, ReadOnlySpan<double> lower, ReadOnlySpan<double> upper)
        : base(distribution)
    {
        Original = distribution;
        var support = RangeLikelihood.SupportOf(distribution, nameof(distribution));
        var count = Math.Max(1, Math.Max(lower.Length, upper.Length));
        if ((lower.Length > 1 && lower.Length != count) || (upper.Length > 1 && upper.Length != count))
        {
            throw new ArgumentException("Supply one limit or one per row.", nameof(upper));
        }

        Selection = new Interval[count];
        _limits = new Interval[count];
        _supports = new DistributionSupport[count];
        _unchanged = true;
        for (var i = 0; i < count; i++)
        {
            var a = lower.IsEmpty ? double.NegativeInfinity : lower[lower.Length == 1 ? 0 : i];
            var b = upper.IsEmpty ? double.PositiveInfinity : upper[upper.Length == 1 ? 0 : i];
            if (!(a < support.Upper))
            {
                throw new ArgumentOutOfRangeException(nameof(lower), $"No possible values at index {i}.");
            }

            Selection[i] = new Interval(a, b);
            a = Math.Max(a, support.Lower);
            b = Math.Min(b, support.Upper);
            if (!(a < b))
            {
                throw new ArgumentOutOfRangeException(nameof(upper), $"No possible values at index {i}.");
            }

            _limits[i] = new Interval(a, b);
            _unchanged &= _limits[i] == support;
            _supports[i] = double.IsNegativeInfinity(a)
                ? double.IsPositiveInfinity(b) ? DistributionSupport.Real : DistributionSupport.Below(b)
                : double.IsPositiveInfinity(b) ? DistributionSupport.Above(a) : DistributionSupport.Between(a, b);
        }

        Selection = CompactSelection(Selection);

        if (Array.Exists(_supports, item => item.Support != _supports[0].Support))
        {
            ElementSupports = Array.ConvertAll(_supports, item => item.Support);
        }
    }

    internal Interval[]? Selection { get; }

    // A common limit has one entry. A sample without limits has none.
    internal static Interval[]? CompactSelection(Interval[] limits)
    {
        if (limits.AsSpan().IndexOfAnyExcept(limits[0]) >= 0)
        {
            return limits;
        }

        return limits[0] == new Interval(double.NegativeInfinity, double.PositiveInfinity) ? null : [limits[0]];
    }

    internal Truncated Select(IReadOnlyList<int> rows)
    {
        if (_limits.Length == 1)
        {
            return this;
        }

        var limits = Selection ?? [new Interval(double.NegativeInfinity, double.PositiveInfinity)];
        var lower = new double[rows.Count];
        var upper = new double[rows.Count];
        for (var i = 0; i < rows.Count; i++)
        {
            (lower[i], upper[i]) = limits[limits.Length == 1 ? 0 : rows[i]];
        }

        return new Truncated(Original, lower, upper);
    }

    internal RealDistribution Original { get; }
    internal Support[]? ElementSupports { get; }
    internal override string Name => _unchanged ? Original.Name : $"Truncated({Original.Name})";
    internal override string InputName => Original.InputName;
    internal override Support Support => ElementSupports is null ? _supports[0].Support : new Support(ParameterTransform.Mixed);
    internal override Support SupportAt(int row) => ElementSupports?[row] ?? _supports[0].Support;
    internal override string Range => "inside the truncation limits and the original support";
    internal override Expr? Mean => _unchanged ? Original.Mean
        : Original is Weibull ? null : RangeLikelihood.Create(Original, Rows(), mean: true);

    internal Interval Limit(int row) => _limits[_limits.Length == 1 ? 0 : row];

    internal override void Validate(object? owner, int count, string parameter, Dimension? dimension = null)
    {
        base.Validate(owner, count, parameter, dimension);
        if (_limits.Length != 1 && _limits.Length != count)
        {
            throw new ArgumentException("Supply one limit or one per row.", parameter);
        }
    }

    internal override bool Contains(double value) => ContainsAt(value, 0);

    internal override bool ContainsAt(double value, int row) =>
        Original.Contains(value) && value >= Limit(row).Lower && value <= Limit(row).Upper;

    internal override bool Accepts(ReadOnlySpan<double> inputs) => Original.Accepts(inputs);

    // A common normalizer can broadcast unless the parameters themselves vary by row.
    private Interval[] Rows()
    {
        var length = Inputs.Length == 0 ? 1 : Inputs.Max(input => input.Length);
        if (_limits.Length != 1 || length == 1)
        {
            return _limits;
        }

        var rows = new Interval[length];
        Array.Fill(rows, _limits[0]);
        return rows;
    }

    // An exponential clock starts afresh on entry. Subtract the entry time before multiplying by the rate,
    // otherwise two large log likelihoods can lose the entire contribution of a short observed wait.
    internal Expr ReportTerms(Interval[] reports)
    {
        if (!_unchanged && Original is Exponential)
        {
            for (var i = 0; i < reports.Length; i++)
            {
                var start = Limit(i).Lower;
                reports[i] = new Interval(reports[i].Lower - start, reports[i].Upper - start);
            }
        }

        return Normalize(RangeLikelihood.Create(Original, reports));
    }

    private Expr Normalize(Expr terms)
    {
        if (_unchanged)
        {
            return terms;
        }

        var rows = Rows();
        if (Original is Exponential)
        {
            if (Array.TrueForAll(rows, row => double.IsPositiveInfinity(row.Upper)))
            {
                return terms;
            }

            rows = Array.ConvertAll(rows, row => new Interval(0, row.Upper - row.Lower));
        }

        return terms - RangeLikelihood.Create(Original, rows);
    }

    internal override Expr ObservedTerms(Expr observed)
    {
        if (!_unchanged && Original is Exponential)
        {
            return ExponentialTerms(observed - Expr.Constant(Array.ConvertAll(_limits, row => row.Lower)));
        }

        return Normalize(Original.ObservedTerms(observed));
    }

    private Expr ExponentialTerms(Expr elapsed)
    {
        var rate = Inputs[0];
        return Normalize(Functions.Log(rate) - (rate * elapsed));
    }

    // Translation leaves the Jacobian unchanged. Transform the coordinates directly to elapsed times,
    // since adding a short wait to a large entry time can round away the whole wait.
    private Expr Elapsed(Expr coordinates)
    {
        return ElementSupports is null ? ElapsedSupport(_limits[0]).Values(coordinates)
            : Model.FittedColumns(coordinates, Array.ConvertAll(_limits, ElapsedSupport));

        static Support ElapsedSupport(Interval row) => double.IsPositiveInfinity(row.Upper)
            ? Support.Positive : new Interval(0, row.Upper - row.Lower).Support;
    }

    internal override (Expr Target, Expr Density) PriorTerms(Expr coordinates, Expr values)
    {
        if (_unchanged)
        {
            return Original.PriorTerms(coordinates, values);
        }

        // A finite elapsed time can overflow when added to the entry time. Zero times the reported
        // value rejects that proposal without discarding a wait that rounds back to the entry time.
        var density = Functions.Sum(Original is Exponential
            ? ExponentialTerms(Elapsed(coordinates)) + (0 * values) : ObservedTerms(values));
        if (ElementSupports is null)
        {
            var change = _supports[0].LogJacobian(coordinates);
            return (change is null ? density : density + Functions.Sum(change), density);
        }

        var changes = new Expr[coordinates.Length];
        for (var i = 0; i < changes.Length; i++)
        {
            changes[i] = _supports[i].LogJacobian(coordinates[i]) ?? Expr.Zero;
        }

        return (density + Functions.Sum(Functions.Concat(changes)), density);
    }

    internal override double Draw(ReadOnlySpan<double> inputs, IRandomSource rng) => DrawAt(inputs, rng, 0);

    internal override double DrawAt(ReadOnlySpan<double> inputs, IRandomSource rng, int row)
    {
        if (_unchanged)
        {
            return Original.Draw(inputs, rng);
        }

        var limits = Limit(row);
        var (a, b) = limits;
        if (Original is Uniform)
        {
            var p = rng.NextOpenDouble();
            return Math.Log(p / (1 - p));
        }

        if (Original is Exponential)
        {
            // As in the prior density, keep the elapsed time until the coordinate is known.
            var width = b - a;
            var elapsed = Interior(ExponentialDraw(inputs[0], width, rng), 0, width);
            return double.IsPositiveInfinity(width) ? Math.Log(elapsed) : new Interval(0, width).LogDifference(elapsed);
        }

        double value;
        if (Original is Weibull)
        {
            value = Weibull.ConditionalDraw(limits, inputs[0], inputs[1], rng);
        }
        else
        {
            var mean = Original is HalfNormal ? 0 : inputs[0];
            var scale = inputs[^1];
            var lower = Original is LogNormal ? Math.Log(a) : a;
            var upper = Original is LogNormal ? Math.Log(b) : b;
            var z = NormalDraw((lower - mean) / scale, (upper - mean) / scale, rng);
            value = Math.FusedMultiplyAdd(scale, z, mean);
            if (Original is LogNormal)
            {
                value = Math.Exp(value);
            }
        }

        return _supports[_supports.Length == 1 ? 0 : row].Coordinate(Interior(value, a, b));
    }

    // A continuous draw can round to a bound. Keep the coordinate finite even then.
    private double Interior(double value, double lower, double upper)
    {
        var first = Math.BitIncrement(lower);
        var last = Math.BitDecrement(upper);
        if (first > last || !double.IsFinite(value))
        {
            throw new ArithmeticException($"No representable interior draw from {Name}.");
        }

        return Math.Clamp(value, first, last);
    }

    private static double ExponentialDraw(double rate, double width, IRandomSource rng)
    {
        var u = rng.NextOpenDouble();
        var t = rate * width;
        return t < 1e-15 ? u * width : -VectorFunctions.LogOnePlus(u * BinomialKernels.ExpMinusOne(-t)) / rate;
    }

    // Reflect a left tail. On a >= 1, write z = a + d. The density is proportional to
    // exp(-a d) exp(-d²/2), so propose a truncated exponential and accept with the second factor.
    // A uniform proposal works for narrow intervals nearer zero. Neither method waits for a rare tail event.
    private static double NormalDraw(double a, double b, IRandomSource rng)
    {
        if (b < 0)
        {
            return -NormalDraw(-b, -a, rng);
        }

        if (!(a < b))
        {
            return a;
        }

        while (true)
        {
            if (a >= 1)
            {
                var d = ExponentialDraw(a, b - a, rng);
                if (Math.Log(rng.NextOpenDouble()) <= -0.5 * d * d)
                {
                    return a + d;
                }
            }
            else if (b - a <= 1)
            {
                var z = a + ((b - a) * rng.NextOpenDouble());
                if (Math.Log(rng.NextOpenDouble()) <= -0.5 * z * z)
                {
                    return z;
                }
            }
            else
            {
                var z = NormalDistribution.Standard.Sample(rng);
                if (z >= a && z <= b)
                {
                    return z;
                }
            }
        }
    }
}
