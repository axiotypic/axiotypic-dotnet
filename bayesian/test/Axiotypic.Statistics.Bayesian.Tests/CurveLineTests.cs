// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Numerics.RandomNumbers;
using Axiotypic.Statistics.Distributions;
using Axiotypic.Statistics.GaussianProcesses;

namespace Axiotypic.Statistics.Bayesian;

/// <summary>Tests the straight line through an approximate curve, and its average.</summary>
public sealed class CurveLineTests
{
    // The acceptance check of the methods, relative to the expected value.
    private const double Tolerance = 1e-10;

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    public static TheoryData<double[], double, double> Lines => new()
    {
        { [-1, 0, 1, 2, 3], 1, 0 },
        { [-1, 0, 1, 2, 3], 1, 24 },
        // Repeated and out of order. The repeats change the line.
        { [2, 0, 2, 0.5, -1.5, 4.5, 0, 2, 2], 1, 0 },
        { [2, 0, 2, 0.5, -1.5, 4.5, 0, 2, 2], 1, -3.25 },
        // Most inputs are close together, and one is far away.
        { [0, 0.001, 0.0015, 0.1, 0.1001, 4.75], 1, 0 },
        { [3, 1], 1, 0 },
        // Far from zero. The line at zero is then far from every input.
        { [1000000.5, 999998, 1000003.25, 1000001, 1000001], 1000000, 0 },
        { [1000000.5, 999998, 1000003.25, 1000001, 1000001], 1000000, 1000000 },
        { [-2026.5, -2024, -2027, -2024, -2025.125], -2025, 0 },
    };

    [Theory]
    [MemberData(nameof(Lines))]
    public void TheLineAndTheAverageMatchASeparateCalculation(double[] inputs, double center, double at)
    {
        ArgumentNullException.ThrowIfNull(inputs);
        var (model, curve) = Declare(inputs, center, 5);
        var (level, slope) = curve.StraightLine(at);
        model.Deterministic("values", curve.Values);
        model.Deterministic("level", level);
        model.Deterministic("slope", slope);
        model.Deterministic("average", curve.Average());
        var draws = model.SamplePrior(20, 2182, Token);
        for (var draw = 0; draw < draws.Draws; draw++)
        {
            var values = draws.GetDraw(0, draw);
            decimal[] y = [.. Enumerable.Range(0, inputs.Length).Select(i => (decimal)values["values", i])];
            var expected = Line(inputs, y, at);
            AssertClose((double)expected.Level, values["level"]);
            AssertClose((double)expected.Slope, values["slope"]);
            AssertClose((double)y.Average(), values["average"]);
        }
    }

    // The squares of these inputs, or of their reciprocals, lie outside the range of a double.
    [Theory]
    [InlineData(1e-200)]
    [InlineData(1e200)]
    public void TheLineKeepsItsAccuracyAtExtremeScales(double scale)
    {
        double[] inputs = [-1, 0.5, 2, 3, 3];
        var expected = Evaluate(1);
        var actual = Evaluate(scale);
        AssertClose(expected.Level, actual.Level);
        AssertClose(expected.Slope, actual.Slope * scale);

        (double Level, double Slope) Evaluate(double unit)
        {
            var model = new Model();
            var curve = model.ApproximateGaussianProcess("trend", [.. inputs.Select(x => x * unit)],
                new HilbertSpaceBasis(unit, 5 * unit, 9), 1.5 * unit, 1);
            var (level, slope) = curve.StraightLine(at: 0.25 * unit);
            model.Deterministic("level", level);
            model.Deterministic("slope", slope);
            var draw = model.SamplePrior(1, 4, Token).GetDraw(0, 0);
            return (draw["level"], draw["slope"]);
        }
    }

    [Fact]
    public void ALineTooLargeForADoubleIsRefused()
    {
        var (_, curve) = Declare([0, 0.5], 0, 5);
        Assert.Throws<InvalidOperationException>(() => curve.StraightLine(double.MaxValue));

        // The reciprocal of the distance between these inputs is infinite.
        var narrow = new Model().ApproximateGaussianProcess("trend", [0, 1e-310], new HilbertSpaceBasis(0, 5e-310, 3), 1, 1);
        Assert.Throws<InvalidOperationException>(() => narrow.StraightLine());
    }

    [Theory]
    [InlineData(double.NaN)]
    [InlineData(double.PositiveInfinity)]
    [InlineData(double.NegativeInfinity)]
    public void ALevelNeedsAFiniteInput(double at)
    {
        var (_, curve) = Declare([0, 1], 0, 5);
        Assert.Equal("at", Assert.Throws<ArgumentOutOfRangeException>(() => curve.StraightLine(at)).ParamName);
    }

    [Theory]
    [InlineData(1.5)]
    [InlineData(2.0, 2.0, 2.0)]
    [InlineData(0.0, -0.0)]
    public void OneDistinctInputHasAnAverageAndNoLine(params double[] inputs)
    {
        var (model, curve) = Declare(inputs, 0, 5);
        var error = Assert.Throws<InvalidOperationException>(() => curve.StraightLine());
        Assert.Contains("two or more distinct inputs", error.Message, StringComparison.Ordinal);

        model.Deterministic("value", curve.Values[0]);
        model.Deterministic("average", curve.Average());
        var draw = model.SamplePrior(1, 6, Token).GetDraw(0, 0);
        AssertClose(draw["value"], draw["average"]);
    }

    [Fact]
    public void ACurveInAnUpdateHasNoLineAndNoAverage()
    {
        var (model, _) = Declare([0, 1, 2], 1, 5);
        var later = model.SamplePrior(10, 7, Token).BeginUpdate().FittedCurve("trend", [0, 1, 2]);
        Assert.Contains("FittedCurve", Assert.Throws<InvalidOperationException>(() => later.StraightLine()).Message, StringComparison.Ordinal);
        Assert.Contains("FittedCurve", Assert.Throws<InvalidOperationException>(later.Average).Message, StringComparison.Ordinal);
    }

    [Fact]
    public void AnUnusedLineLeavesTheModelUnchanged()
    {
        var plain = Observed(useLine: false);
        var asked = Observed(useLine: true);
        var (first, second) = (plain.Compile(), asked.Compile());
        Assert.Equal(first.Parameters.Select(parameter => parameter.Name), second.Parameters.Select(parameter => parameter.Name));
        Assert.Equal(first.WorkspaceLength, second.WorkspaceLength);
        var options = new NutsOptions(3) { Chains = 1, Warmup = 50, Draws = 20 };
        var (expected, actual) = (plain.Sample(options, cancellationToken: Token), asked.Sample(options, cancellationToken: Token));
        Assert.Equal(expected.Variables.Select(variable => variable.Name), actual.Variables.Select(variable => variable.Name));
        for (var i = 0; i < expected["trend.coefficients"].Length; i++)
        {
            Assert.Equal(expected["trend.coefficients"].Draws(i), actual["trend.coefficients"].Draws(i));
        }

        static Model Observed(bool useLine)
        {
            var (model, curve) = Declare([0, 1, 2], 1, 5);
            if (useLine)
            {
                _ = curve.StraightLine();
                _ = curve.Average();
            }

            model.Observe("y", new Normal(curve.Values, 0.5), [0.2, 0.9, 0.4]);
            return model;
        }
    }

    // The long model has no repeats, so its likelihood evaluates the curve in blocks.
    [Theory]
    [InlineData(25, true)]
    [InlineData(25, false)]
    [InlineData(5000, false)]
    public void AModelHasTheDensityAndTheGradientOfALineFromTheRows(int rows, bool repeats)
    {
        double[] x = [.. Enumerable.Range(0, rows).Select(i => 4.0 * (repeats ? i / 3 : i) / rows)];
        var (fromRows, fromCoefficients) = (Build(true), Build(false));
        var random = new Philox(2182);
        for (var trial = 0; trial < 10; trial++)
        {
            double[] position = [.. Enumerable.Range(0, fromRows.CoordinateCount).Select(_ => NormalDistribution.Standard.Sample(random))];
            var (expected, actual) = (new double[position.Length], new double[position.Length]);
            AssertClose(fromRows.Evaluate(position, expected), fromCoefficients.Evaluate(position, actual));

            // A derivative is a sum that can cancel, so compare it with the largest one.
            var largest = expected.Max(Math.Abs);
            Assert.All(expected.Zip(actual), pair => Assert.Equal(pair.First, pair.Second, Tolerance * largest));
        }

        CompiledModel Build(bool useRows)
        {
            var (model, curve) = Declare(x, 2, 6);
            var (lineLevel, lineSlope) = useRows ? LineThrough(x, curve.Values) : curve.StraightLine();
            var average = useRows ? Functions.Sum(curve.Values) / x.Length : curve.Average();
            var wholeLevel = model.Parameter("whole level", new Normal(3.5 + lineLevel, 1));
            var wholeSlope = model.Parameter("whole slope", new Normal(0.5 + lineSlope, 0.3));
            var wholeOther = model.Parameter("whole other", new Normal(average, 1));
            var mean = wholeLevel - lineLevel + ((wholeSlope - lineSlope) * x) + curve.Values;
            model.Observe("y", new Normal(mean, 0.8), [.. x.Select(value => 3 + Math.Sqrt(value))]);
            model.Observe("z", new Normal(wholeOther - average + curve.Values, 2), [.. x.Select(Math.Sin)]);
            return model.Compile();
        }
    }

    private static (Model Model, ApproximateGaussianProcess Curve) Declare(double[] inputs, double center, double halfWidth)
    {
        var model = new Model();
        var length = model.Parameter("length", new LogNormal(0.1, 0.4));
        var sd = model.Parameter("sd", new HalfNormal(0.8));
        return (model, model.ApproximateGaussianProcess("trend", inputs, new HilbertSpaceBasis(center, halfWidth, 9), length, sd * sd));
    }

    // Solves the two normal equations with 28 digits. Each value of the curve keeps 15 digits in the conversion to a decimal.
    private static (decimal Level, decimal Slope) Line(double[] inputs, decimal[] y, double at)
    {
        decimal[] x = [.. inputs.Select(value => (decimal)value)];
        var (n, x1, x2) = (x.Length, x.Sum(), x.Sum(value => value * value));
        var (y1, xy) = (y.Sum(), x.Zip(y, (first, second) => first * second).Sum());
        var determinant = (n * x2) - (x1 * x1);
        var slope = ((n * xy) - (x1 * y1)) / determinant;
        return ((((x2 * y1) - (x1 * xy)) / determinant) + ((decimal)at * slope), slope);
    }

    // The line from the values at the rows, as a user can write it without the method.
    private static (Expr Level, Expr Slope) LineThrough(double[] x, Expr curve)
    {
        var center = x.Average();
        var spread = x.Sum(value => (value - center) * (value - center));
        double[] weights = [.. x.Select(value => (value - center) / spread)];
        var slope = Functions.Sum(curve * weights);
        return ((Functions.Sum(curve) / x.Length) - (center * slope), slope);
    }

    private static void AssertClose(double expected, double actual) =>
        Assert.Equal(expected, actual, Tolerance * Math.Abs(expected));
}
