// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;
using System.Text.Json;
using Axiotypic.Numerics;
using static Axiotypic.Statistics.Bayesian.Functions;

namespace Axiotypic.Statistics.Bayesian;

public sealed class MultivariateNormalTests
{
    private static readonly JsonElement s_cases = ReferenceFile.Load("multivariate_normal.json").GetProperty("cases");
    public static TheoryData<string> Cases => ReferenceFile.Names(s_cases);

    [Theory]
    [MemberData(nameof(Cases))]
    public void DensityAndGradientMatchHighPrecisionDerivatives(string name)
    {
        ArgumentNullException.ThrowIfNull(name);
        var test = ReferenceFile.Find(s_cases, name);
        var position = ReferenceFile.Doubles(test.GetProperty("position"));
        var rows = test.GetProperty("rows");
        double[] data = [.. rows.EnumerateArray().SelectMany(row => row.EnumerateArray())
            .Select(x => x.ValueKind == JsonValueKind.Null ? double.NaN : x.GetDouble())];
        var model = new Model();
        var columns = new Dimension("measurement", 3);
        var mean = model.FreeParameter("mean", columns);
        var scale = model.FreeParameter("scale", columns);
        MultivariateNormal distribution;
        if (name.StartsWith("loadings", StringComparison.Ordinal))
        {
            var b = model.FreeParameter("b", new Dimension("loading", 4));
            var phi = model.CorrelationMatrix("phi", 2, CorrelationPrior.Lkj(2));
            distribution = MultivariateNormal.FromFactors(mean,
                [[Gather(b, [0]), 0], [Gather(b, [1]), Gather(b, [2])], [0, Gather(b, [3])]], scale, phi);
        }
        else
        {
            var correlation = model.CorrelationMatrix("r", 3, CorrelationPrior.Lkj(2));
            distribution = new MultivariateNormal(mean, correlation, scale);
        }

        model.Observe("y", distribution, new ReadOnlyTensorSpan<double>(data, [rows.GetArrayLength(), 3]));
        Array.Fill(data, double.PositiveInfinity);
        var target = model.Compile();
        var gradient = new double[position.Length];
        var workspace = new double[target.WorkspaceLength];
        Array.Fill(workspace, double.NaN);
        var value = target.Evaluate(position, gradient, workspace);
        Assert.Equal(test.GetProperty("density").GetDouble(), value, 1e-12);
        var expected = ReferenceFile.Doubles(test.GetProperty("gradient"));
        for (var i = 0; i < expected.Length; i++)
        {
            Assert.Equal(expected[i], gradient[i], 1e-12);
        }

        var start = AllocationCounter.Start();
        var repeated = target.Evaluate(position, gradient, workspace);
        Assert.Equal(0, GC.GetAllocatedBytesForCurrentThread() - start);
        Assert.Equal(value, repeated);
    }

    [Fact]
    public void OneFactorMatchesTwoConditionalNormals()
    {
        static CompiledModel Build(bool joint)
        {
            var model = new Model();
            var mean = model.FreeParameter("mean");
            var a = model.FreeParameter("a");
            var b = model.FreeParameter("b");
            double[] first = [1.2, -0.7, 2.1];
            double[] second = [-0.6, 1.3, 0.2];
            if (joint)
            {
                Expr[][] loadings = [[a], [b]];
                var normal = MultivariateNormal.FromFactors(mean, loadings, Expr.Constant([1, 2]));
                loadings[1][0] = 99;
                model.Observe("both", normal, new ReadOnlyTensorSpan<double>([.. first, .. second], [3, 2], [1, 3]));
            }
            else
            {
                var variance = 1 + a * a;
                var slope = a * b / variance;
                var conditional = mean + slope * (Expr.Constant(first) - mean);
                model.Observe("first", new Normal(mean, Exp(0.5 * Log(variance))), first);
                model.Observe("second", new Normal(conditional, Exp(0.5 * Log(2 + b * b - slope * a * b))), second);
            }

            return model.Compile();
        }

        double[] position = [0.1, -0.8, 1.15];
        var expected = new double[3];
        var actual = new double[3];
        Assert.Equal(Build(false).Evaluate(position, expected), Build(true).Evaluate(position, actual), 1e-12);
        for (var i = 0; i < expected.Length; i++)
        {
            Assert.Equal(expected[i], actual[i], 1e-12);
        }
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void SimulatedRowsHaveTheJointMomentsEvenWhenMeasurementsAreMissing(bool factors)
    {
        const int Rows = 40_000;
        const ulong PriorSeed = 8261;
        const ulong SimulationSeed = 592;
        var token = TestContext.Current.CancellationToken;
        var model = new Model();
        var r = model.CorrelationMatrix("r", 2, CorrelationPrior.Lkj(1));
        var mean = Expr.Constant([2, -1]);
        var distribution = factors
            ? MultivariateNormal.FromFactors(mean, [[1, 0.5], [2, -1]], Expr.Constant([0.75, 1]), r)
            : new MultivariateNormal(mean, r, Expr.Constant([0.8, 1.6]));
        model.Observe("y", distribution, new ReadOnlyTensorSpan<double>([100, double.NaN], [Rows, 2], [0, 1]));
        model.Outcome("future", distribution, 2);
        var prior = model.SamplePrior(1, PriorSeed, token);
        var rho = prior["r"].Draws()[0];
        var vx = factors ? 2 + rho : 0.64;
        var vy = factors ? 6 - 4 * rho : 2.56;
        var cov = factors ? 1.5 : 1.28 * rho;
        var prediction = model.PredictExpectedResponse(prior, token);
        Assert.Equal([2.0, -1, 2, -1], prediction["future"].Row(0, 0).ToArray());
        var simulation = model.Simulate(prior, SimulationSeed, token);
        var values = simulation["y"].Row(0, 0);
        Assert.Equal(Rows * 2, values.Length);
        var (x, y, xx, xy, yy, across) = (0.0, 0.0, 0.0, 0.0, 0.0, 0.0);
        for (var row = 0; row < Rows; row++)
        {
            var dx = values[2 * row] - 2;
            var dy = values[2 * row + 1] + 1;
            x += dx;
            y += dy;
            xx += dx * dx;
            xy += dx * dy;
            yy += dy * dy;
            if (row % 2 == 1)
            {
                across += dx * (values[2 * row - 2] - 2);
            }
        }

        // Use the true means. For centered normal variables Var(XY) = Var(X) Var(Y) + Cov(X,Y)².
        Check(x, 0, vx);
        Check(y, 0, vy);
        Check(xx, vx, 2 * vx * vx);
        Check(xy, cov, vx * vy + cov * cov);
        Check(yy, vy, 2 * vy * vy);
        Check(across, 0, vx * vx, Rows / 2);

        static void Check(double sum, double expected, double variance, int count = Rows)
        {
            var error = 6 * Math.Sqrt(variance / count);
            Assert.True(Math.Abs(sum / count - expected) <= error,
                $"Seeds {PriorSeed}, {SimulationSeed}. Expected {expected} within {error}, got {sum / count}.");
        }
    }

    [Fact]
    public void LeaveOneOutScoresTheMarginalDensityOfEachWholeRow()
    {
        var token = TestContext.Current.CancellationToken;
        var model = new Model();
        var mu = model.Parameter("mu", new Normal(0, 1));
        var mean = mu + Expr.Constant([0, 1, 2, 3, 4, 5]);
        var distribution = MultivariateNormal.FromFactors(mean, [[1], [2]], Expr.Constant([1, 2]));
        model.Observe("y", distribution, new ReadOnlyTensorSpan<double>([2, 0, double.NaN, 4, double.NaN, double.NaN], [3, 2]));
        var fit = model.Sample(new NutsOptions(453) { Chains = 1, Warmup = 60, Draws = 100 }, cancellationToken: token);
        var likelihood = model.LogLikelihood(fit, "y", token);
        Assert.Equal("MultivariateNormal", likelihood.Distribution);
        Assert.Equal(LikelihoodKind.Density, likelihood.Kind);
        Assert.Equal([0, 1, 2], likelihood.Units);
        Assert.Equal(3, likelihood.Loo(token).Pointwise.Count);
        var grouped = likelihood.ByGroup([7, 7, 8]);
        Assert.Equal(2, grouped.Loo(token).Pointwise.Count);
        var terms = likelihood.AsTensorSpan();
        var expected = model.PredictExpectedResponse(fit, token);
        foreach (var predictions in new[] { expected, model.Simulate(fit, 121, token) })
        {
            Assert.Equal(["y[0, 0]", "y[0, 1]", "y[1, 0]", "y[1, 1]", "y[2, 0]", "y[2, 1]"],
                predictions.Summary(token).Select(element => element.Name));
        }

        var prediction = expected["y"].ChainValues(0);
        for (var d = 0; d < fit.Draws; d++)
        {
            var location = fit.GetDraw(0, d)["mu"];
            // Covariance [[2, 2], [2, 6]] gives conditional mean 3 and variance 4 for the second measurement.
            var first = LogNormal(2 - location, 2) + LogNormal(-3, 4);
            var second = LogNormal(1 - location, 6);
            Assert.Equal(first, terms[0, d, 0], 1e-12);
            Assert.Equal(second, terms[0, d, 1], 1e-12);
            Assert.Equal(0, terms[0, d, 2]);
            Assert.Equal(first + second, grouped.AsTensorSpan()[0, d, 0], 1e-12);
            Assert.Equal(location + 5, prediction[d, 5]);
        }

        static double LogNormal(double residual, double variance) =>
            -0.5 * (Math.Log(2 * Math.PI * variance) + residual * residual / variance);
    }

    [Fact]
    public void ComparingScoresChecksTheShapeAndTheMissingMeasurements()
    {
        var first = Score(2, [1, double.NaN, 2, 3]);
        var same = Score(2, [1, double.NaN, 2, 3]);
        Assert.Equal(0, ModelComparison.Compare(first, same).ElpdDifference);
        var reshaped = Score(1, [1, double.NaN, 2, 3]);
        var other = Score(2, [1, 2, double.NaN, 3]);
        Assert.Throws<ArgumentException>(() => ModelComparison.Compare(first, reshaped));
        Assert.Throws<ArgumentException>(() => ModelComparison.Compare(first, other));

        static PredictiveScore Score(int columns, double[] data)
        {
            var token = TestContext.Current.CancellationToken;
            var model = new Model();
            var mean = model.Parameter("mean", new Normal(0, 1));
            var distribution = MultivariateNormal.FromFactors(mean, columns == 1 ? [[1]] : [[1], [2]], 1);
            model.Observe("y", distribution, new(data, [data.Length / columns, columns]));
            var fit = model.Sample(new NutsOptions(75) { Chains = 1, Warmup = 20, Draws = 20 }, cancellationToken: token);
            return model.LogLikelihood(fit, "y", token).Waic(token);
        }
    }

    [Fact]
    public void AnUpdateUsesOnlyMeasuredValuesAndPredictsAllColumns()
    {
        var token = TestContext.Current.CancellationToken;
        var model = new Model();
        model.Parameter("mu", new Normal(0, 1));
        var prior = model.SamplePrior(30, 173, token);
        var update = prior.BeginUpdate();
        var normal = MultivariateNormal.FromFactors(update.Retain("mu"), [[1], [2]], 1);
        update.Observe("y", normal, new([double.NaN, 2], [1, 2]));
        update.Outcome("next", normal, 2);
        Assert.Throws<ArgumentException>(() => update.PredictExpectedResponse(prior, token));
        Assert.Throws<ArgumentException>(() => update.Simulate(prior, 174, token));
        var fit = update.Update(smooth: false, cancellationToken: token);
        var means = update.PredictExpectedResponse(fit, token)["next"];
        Assert.Equal(4, means.Length);
        Assert.Equal(2, update.Simulate(fit, 174, token)["y"].Length);
        for (var d = 0; d < fit.Draws; d++)
        {
            var mu = prior.GetDraw(0, d)["mu"];
            var expected = -0.5 * (Math.Log(10 * Math.PI) + (2 - mu) * (2 - mu) / 5);
            Assert.Equal(expected, fit.RawLogWeights()[0, d], 1e-12);
            Assert.Equal(mu, means.ChainValues(0)[d, 3]);
        }
    }

    [Fact]
    public void AFailedDeclarationLeavesTheNameAvailable()
    {
        var model = new Model();
        var r = model.CorrelationMatrix("r", 2, CorrelationPrior.Lkj(1));
        Assert.Throws<ArgumentOutOfRangeException>(() => new MultivariateNormal(0, r, Expr.Constant([1, 0])));
        Assert.Throws<ArgumentOutOfRangeException>(() => MultivariateNormal.FromFactors(0, [[1]], -1));
        Assert.Throws<ArgumentException>(() => MultivariateNormal.FromFactors(0, [[1], [1, 2]], 1));
        Assert.Throws<ArgumentException>(() => MultivariateNormal.FromFactors(0, [[1]], 1, r));
        Assert.Throws<ArgumentException>(() => MultivariateNormal.FromFactors(0, [[Expr.Constant([1, 2])]], 1));
        var distribution = new MultivariateNormal(0, r, 1);
        Assert.Throws<ArgumentException>(() => new Model().Observe("y", distribution, new([1, 2], [1, 2])));
        Assert.Throws<ArgumentException>(() => model.Observe("y", distribution, new([1, 2], [2, 1])));
        Assert.Throws<ArgumentException>(() => model.Observe("y", distribution, new([double.PositiveInfinity, 2], [1, 2])));
        Assert.Throws<ArgumentException>(() => model.Outcome("y", new MultivariateNormal(Expr.Constant([1, 2, 3]), r, 1), 2));
        model.Observe("y", distribution, new([1, 2], [1, 2]));
        Assert.True(double.IsFinite(model.Compile().Evaluate([0], new double[1])));
    }

    [Fact]
    public void LinearlyDependentMeasurementsAreRejectedEvenWhenRoundingLeavesAPositivePivot()
    {
        var model = new Model();
        var a = model.FreeParameter("a");
        var distribution = MultivariateNormal.FromFactors(0, [[1, 1], [1, a]], 0);
        model.Observe("y", distribution, new([0, 0], [1, 2]));
        var target = model.Compile();
        var gradient = new double[1];
        Assert.True(double.IsFinite(target.Evaluate([-1], gradient)));
        // At a = 1 both measurements are the same. In double precision 2 - (2 / sqrt(2))² can be positive.
        Assert.Equal(double.NegativeInfinity, target.Evaluate([1], gradient));
        Assert.True(double.IsNaN(gradient[0]));
    }

    [Fact]
    public void AStandardizedDifferenceCanFitWhenTheDifferenceOverflows()
    {
        var model = new Model();
        var r = model.CorrelationMatrix("r", 2, CorrelationPrior.Lkj(1));
        var distribution = new MultivariateNormal(Expr.Constant([double.MinValue, 0]), r, Expr.Constant([double.MaxValue, 1]));
        model.Observe("y", distribution, new([double.MaxValue, 0], [1, 2]));
        var gradient = new double[1];
        var value = model.Compile().Evaluate([0], gradient);
        Assert.Equal(-Math.Log(4) - Math.Log(2 * Math.PI) - Math.Log(double.MaxValue) - 2, value, 1e-12);
        Assert.Equal(0, gradient[0]);
    }

    [Fact]
    public void AnInvalidFullCovarianceRejectsThePositionEvenWithoutCompleteRows()
    {
        var token = TestContext.Current.CancellationToken;
        var model = new Model();
        var v = model.Parameter("v", new Normal(0, 1));
        var distribution = MultivariateNormal.FromFactors(0, [[1], [1]], v);
        model.Observe("y", distribution, new([0, double.NaN, double.NaN, 1], [2, 2]));
        var target = model.Compile();
        var gradient = new double[1];
        Assert.True(double.IsFinite(target.Evaluate([1], gradient)));
        foreach (var variance in new[] { 0.0, -0.1 })
        {
            Assert.Equal(double.NegativeInfinity, target.Evaluate([variance], gradient));
            Assert.True(double.IsNaN(gradient[0]));
        }

        var prior = model.SamplePrior(50, 54, token);
        Assert.Throws<ArithmeticException>(() => model.Simulate(prior, 55, token));
        Assert.Throws<ArithmeticException>(() => model.PredictExpectedResponse(prior, token));
    }
}
