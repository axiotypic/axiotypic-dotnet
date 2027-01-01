// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Text.Json;
using Axiotypic.Numerics.RandomNumbers;

namespace Axiotypic.Numerics.Optimization;

public sealed class StatisticalObjectiveTests
{
    private static readonly JsonElement s_reference = ReferenceFile.Load("optimization_models.json");
    private static readonly double[] s_x = ReferenceFile.Doubles(s_reference.GetProperty("x"));

    public static TheoryData<string> Models => ReferenceFile.Names(s_reference.GetProperty("models"));

    [Theory]
    [MemberData(nameof(Models))]
    public void FitAgreesWithIndependentLikelihoodSolution(string name)
    {
        var entry = ReferenceFile.Find(s_reference.GetProperty("models"), name);
        var y = ReferenceFile.Doubles(entry.GetProperty("y"));
        var expected = ReferenceFile.Doubles(entry.GetProperty("point"));
        var objective = name == "gaussian" ? Gaussian(y) : Logistic(y, entry.GetProperty("penalty").GetDouble());
        var initial = new double[expected.Length];
        CheckGradient(objective, initial);
        var options = new LbfgsOptions { GradientTolerance = 1e-7 };
        var fit = Lbfgs.Minimize(objective, initial, options);

        Assert.Equal(SolverStatus.Converged, fit.Status);
        Assert.Equal(entry.GetProperty("value").GetDouble(), fit.Value, 1e-12);
        Assert.InRange(fit.GradientNorm, 0, options.GradientTolerance);
        Assert.Equal(expected.Length, fit.Point.Length);
        for (var i = 0; i < expected.Length; i++)
        {
            Assert.Equal(expected[i], fit.Point.Span[i], 3e-7);
        }

        CheckGradient(objective, fit.Point.ToArray());
    }

    [Fact]
    public void PoissonFitConvergesFromDistantStarts()
    {
        // The exponential mean changes the curvature by many orders of magnitude along the path,
        // so a quasi-Newton direction from a steep start can fail and must be replaced.
        var entry = s_reference.GetProperty("poisson");
        var expected = ReferenceFile.Doubles(entry.GetProperty("point"));
        var value = entry.GetProperty("value").GetDouble();
        var objective = Poisson(
            ReferenceFile.Doubles(entry.GetProperty("x")),
            ReferenceFile.Doubles(entry.GetProperty("y")));
        for (var intercept = -10; intercept <= 10; intercept += 5)
        {
            for (var slope = -10; slope <= 10; slope += 5)
            {
                var fit = Lbfgs.Minimize(objective, [intercept, slope]);
                Assert.True(fit.Converged, $"{fit.Status} from ({intercept}, {slope})");
                Assert.Equal(value, fit.Value, 1e-10);
                Assert.Equal(expected[0], fit.Point.Span[0], 1e-6);
                Assert.Equal(expected[1], fit.Point.Span[1], 1e-6);
            }
        }
    }

    [Theory]
    [InlineData("log barrier", false)]
    [InlineData("log barrier", true)]
    [InlineData("gamma rate", false)]
    [InlineData("gamma rate", true)]
    [InlineData("normal scale", false)]
    [InlineData("normal scale", true)]
    [InlineData("steep wall", false)]
    [InlineData("steep wall", true)]
    public void SearchFindsAMinimumCloseToAWall(string name, bool bounded)
    {
        // The first trial that overshoots lands far up the wall, and the minimum lies just in front of it.
        (ObjectiveGradient Objective, double[] Start, double[] Expected) model = name switch
        {
            "log barrier" => (LogBarrier, [1000], [1]),
            "gamma rate" => (GammaRate, [1000], [1.5]),
            "normal scale" => (NormalScale, [0, 300], [2, 2]),
            _ => (SteepWall, [100], [1 + Math.Log(20) / 20]),
        };

        SolverStatus status;
        ReadOnlyMemory<double> point;
        if (bounded)
        {
            // With no finite bound, L-BFGS-B would hand over to L-BFGS.
            var lower = new double[model.Start.Length];
            var upper = new double[model.Start.Length];
            Array.Fill(lower, -1e6);
            Array.Fill(upper, 1e6);
            var fit = LbfgsB.Minimize(model.Objective, model.Start, lower, upper);
            (status, point) = (fit.Status, fit.Point);
        }
        else
        {
            var fit = Lbfgs.Minimize(model.Objective, model.Start);
            (status, point) = (fit.Status, fit.Point);
        }

        Assert.Equal(SolverStatus.Converged, status);
        for (var i = 0; i < model.Expected.Length; i++)
        {
            Assert.Equal(model.Expected[i], point.Span[i], 1e-6);
        }

        static double LogBarrier(ReadOnlySpan<double> x, Span<double> gradient)
        {
            gradient[0] = 1 - 1 / x[0];
            return x[0] > 0 ? x[0] - Math.Log(x[0]) : double.PositiveInfinity;
        }

        // Negative log likelihood of 50 gamma observations with shape 3 and mean 2.
        static double GammaRate(ReadOnlySpan<double> rate, Span<double> gradient)
        {
            gradient[0] = 50 * (2 - 3 / rate[0]);
            return rate[0] > 0 ? 50 * (2 * rate[0] - 3 * Math.Log(rate[0])) : double.PositiveInfinity;
        }

        // Negative log likelihood of 50 normal observations with mean 2 and standard deviation 2.
        static double NormalScale(ReadOnlySpan<double> point, Span<double> gradient)
        {
            var shift = point[0] - 2;
            var sigma = point[1];
            var square = 4 + shift * shift;
            gradient[0] = 50 * shift / (sigma * sigma);
            gradient[1] = 50 / sigma - 50 * square / (sigma * sigma * sigma);
            return sigma > 0 ? 50 * (Math.Log(sigma) + square / (2 * sigma * sigma)) : double.PositiveInfinity;
        }

        // Smooth and convex, and finite at every trial.
        static double SteepWall(ReadOnlySpan<double> x, Span<double> gradient)
        {
            var wall = Math.Exp(20 * (1 - x[0]));
            gradient[0] = 1 - 20 * wall;
            return x[0] + wall;
        }
    }

    [Theory]
    [InlineData(1e-9, double.PositiveInfinity)]
    [InlineData(1e-9, double.NaN)]
    [InlineData(1e-13, double.PositiveInfinity)]
    [InlineData(1e-13, double.NaN)]
    [InlineData(1e-30, double.PositiveInfinity)]
    [InlineData(1e-30, double.NaN)]
    public void SearchFindsAMinimumMuchCloserThanTheFirstStep(double scale, double outside)
    {
        // The first step has unit length, so every trial leaves the domain until the step is near the scale.
        var free = Lbfgs.Minimize(LogBarrier, [3 * scale]);
        var bounded = LbfgsB.Minimize(LogBarrier, [3 * scale], [-1], [1]);
        Assert.Equal(SolverStatus.Converged, free.Status);
        Assert.Equal(SolverStatus.Converged, bounded.Status);
        Assert.Equal(1, free.Point.Span[0] / scale, 1e-6);
        Assert.Equal(1, bounded.Point.Span[0] / scale, 1e-6);

        double LogBarrier(ReadOnlySpan<double> x, Span<double> gradient)
        {
            gradient[0] = 1 / scale - 1 / x[0];
            return x[0] > 0 ? x[0] / scale - Math.Log(x[0] / scale) : outside;
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void PlainlySummedLogisticLossesConverge(bool bounded)
    {
        // Ten thousand terms added without compensation leave an error of many ulps in the loss.
        const int rows = 10_000;
        for (var seed = 1UL; seed <= 20; seed++)
        {
            var random = new Pcg64Dxsm(seed);
            var x = new double[rows];
            var y = new double[rows];
            for (var i = 0; i < rows; i++)
            {
                x[i] = 4 * random.NextDouble() - 2;
                y[i] = random.NextDouble() < 1 / (1 + Math.Exp(-0.3 - 0.8 * x[i])) ? 1 : 0;
            }

            var status = bounded
                ? LbfgsB.Minimize(Loss, [0, 0], [-50, -50], [50, 50]).Status
                : Lbfgs.Minimize(Loss, [0, 0]).Status;
            Assert.Equal(SolverStatus.Converged, status);

            double Loss(ReadOnlySpan<double> point, Span<double> gradient)
            {
                gradient.Clear();
                var loss = 0.0;
                for (var i = 0; i < rows; i++)
                {
                    var eta = point[0] + point[1] * x[i];
                    loss += Math.Max(eta, 0) + Math.Log(1 + Math.Exp(-Math.Abs(eta))) - y[i] * eta;
                    var residual = 1 / (1 + Math.Exp(-eta)) - y[i];
                    gradient[0] += residual;
                    gradient[1] += residual * x[i];
                }

                return loss;
            }
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void PlainSumsOverManyRowsConverge(bool bounded)
    {
        // The rounding error of a plain sum grows with its length. This model uses only arithmetic that rounds in the same
        // way on every processor.
        const int rows = 300_000;
        var x = new double[rows];
        var y = new double[rows];
        for (var seed = 1UL; seed <= 10; seed++)
        {
            var random = new Pcg64Dxsm(seed);
            for (var i = 0; i < rows; i++)
            {
                x[i] = 2 * random.NextDouble() - 1;
                y[i] = 0.3 + x[i] + 3 * (random.NextDouble() + random.NextDouble() - 1);
            }

            var (status, point) = Fit();
            Assert.True(status == SolverStatus.Converged, $"{status} with seed {seed}");

            // The least-squares line from centered sums. The standard error of the slope is about 0.004.
            var (meanX, meanY) = (x.Average(), y.Average());
            var (products, squares) = (0.0, 0.0);
            for (var i = 0; i < rows; i++)
            {
                products += (x[i] - meanX) * (y[i] - meanY);
                squares += (x[i] - meanX) * (x[i] - meanX);
            }

            var slope = products / squares;
            Assert.Equal(slope, point.Span[1], 1e-9);
            Assert.Equal(meanY - slope * meanX, point.Span[0], 1e-9);
        }

        (SolverStatus Status, ReadOnlyMemory<double> Point) Fit()
        {
            if (bounded)
            {
                var inside = LbfgsB.Minimize(Loss, [0, 0], [-10, -10], [10, 10]);
                return (inside.Status, inside.Point);
            }

            var free = Lbfgs.Minimize(Loss, [0, 0]);
            return (free.Status, free.Point);
        }

        double Loss(ReadOnlySpan<double> point, Span<double> gradient)
        {
            var (loss, first, second) = (0.0, 0.0, 0.0);
            for (var i = 0; i < rows; i++)
            {
                var residual = point[0] + point[1] * x[i] - y[i];
                loss += 0.5 * residual * residual;
                first += residual;
                second += residual * x[i];
            }

            gradient[0] = first;
            gradient[1] = second;
            return loss;
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void PlainSumsWithAYesOrNoPredictorConverge(bool bounded)
    {
        // The loss adds only four different terms, each of them many times. The rounding error of such a sum is larger than
        // if the terms vary. The fitted probability of each group is its share of successes.
        const int rows = 300_000;
        var x = new double[rows];
        var y = new double[rows];
        for (var seed = 0UL; seed < 10; seed++)
        {
            var random = new Pcg64Dxsm(seed);
            var (count, successes) = (new int[2], new int[2]);
            for (var i = 0; i < rows; i++)
            {
                var group = random.NextDouble() < 0.5 ? 0 : 1;
                var success = random.NextDouble() < (group == 0 ? 0.57 : 0.78);
                (x[i], y[i]) = (group, success ? 1 : 0);
                count[group]++;
                successes[group] += success ? 1 : 0;
            }

            var (status, evaluations, point) = Fit();
            Assert.True(status == SolverStatus.Converged, $"{status} with seed {seed}");
            Assert.True(evaluations <= 30, $"{evaluations} evaluations with seed {seed}");

            // The smallest curvature is above 10,000, so a gradient of 1e-6 leaves an error below 1e-9.
            Assert.Equal(LogOdds(0), point.Span[0], 1e-9);
            Assert.Equal(LogOdds(1) - LogOdds(0), point.Span[1], 1e-9);

            double LogOdds(int group) => Math.Log((double)successes[group] / (count[group] - successes[group]));
        }

        (SolverStatus Status, int Evaluations, ReadOnlyMemory<double> Point) Fit()
        {
            if (bounded)
            {
                var inside = LbfgsB.Minimize(Loss, [0, 0], [-10, -10], [10, 10]);
                return (inside.Status, inside.Evaluations, inside.Point);
            }

            var free = Lbfgs.Minimize(Loss, [0, 0]);
            return (free.Status, free.Evaluations, free.Point);
        }

        double Loss(ReadOnlySpan<double> point, Span<double> gradient)
        {
            var (loss, first, second) = (0.0, 0.0, 0.0);
            for (var i = 0; i < rows; i++)
            {
                var eta = point[0] + point[1] * x[i];
                loss += Math.Max(eta, 0) - y[i] * eta + Math.Log(1 + Math.Exp(-Math.Abs(eta)));
                var residual = 1 / (1 + Math.Exp(-eta)) - y[i];
                first += residual;
                second += residual * x[i];
            }

            gradient[0] = first;
            gradient[1] = second;
            return loss;
        }
    }

    [Theory]
    [InlineData(false, 0)]
    [InlineData(true, 0)]
    [InlineData(false, 0.95)]
    [InlineData(true, 0.95)]
    public void PlainSumsWithSeveralPredictorsConverge(bool bounded, double shared)
    {
        // Each predictor mixes a value that all of them share with one of its own. If they share most of it, the last steps
        // can raise the largest gradient component. The loss is convex, so a gradient within the tolerance is enough to
        // show that the point is the minimum.
        const int rows = 100_000;
        const int predictors = 5;
        var x = new double[rows * predictors];
        var y = new double[rows];
        for (var seed = 1UL; seed <= 8; seed++)
        {
            var random = new Pcg64Dxsm(seed);
            for (var i = 0; i < rows; i++)
            {
                y[i] = 0.3 + 3 * (random.NextDouble() + random.NextDouble() - 1);
                var common = 2 * random.NextDouble() - 1;
                for (var j = 0; j < predictors; j++)
                {
                    x[i * predictors + j] = shared * common + (1 - shared) * (2 * random.NextDouble() - 1);
                    y[i] += (j % 2 == 0 ? 1 : -0.5) * x[i * predictors + j];
                }
            }

            var start = new double[predictors + 1];
            var status = bounded
                ? LbfgsB.Minimize(Loss, start, [-10, -10, -10, -10, -10, -10], [10, 10, 10, 10, 10, 10]).Status
                : Lbfgs.Minimize(Loss, start).Status;
            Assert.True(status == SolverStatus.Converged, $"{status} with seed {seed}");
        }

        double Loss(ReadOnlySpan<double> point, Span<double> gradient)
        {
            gradient.Clear();
            var loss = 0.0;
            for (var i = 0; i < rows; i++)
            {
                var row = x.AsSpan(i * predictors, predictors);
                var residual = point[0] - y[i];
                for (var j = 0; j < predictors; j++)
                {
                    residual += point[j + 1] * row[j];
                }

                loss += 0.5 * residual * residual;
                gradient[0] += residual;
                for (var j = 0; j < predictors; j++)
                {
                    gradient[j + 1] += residual * row[j];
                }
            }

            return loss;
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ALargeConstantDoesNotHideARiseBetweenFlatSlopes(bool bounded)
    {
        // The first step goes from (0, 0) to (1, 0). The slopes at its two ends, -1 and 0, suggest a fall of 0.5, but the
        // loss rises by 3.5. The slope halfway is 5.5.
        var constant = Math.ScaleB(1, 46);
        var (status, point) = bounded ? Inside() : Free();
        Assert.Equal(SolverStatus.Converged, status);
        Assert.Equal(0.018591, point.Span[0], 1e-6);
        Assert.Equal(-0.018591, point.Span[1], 1e-6);

        (SolverStatus Status, ReadOnlyMemory<double> Point) Free()
        {
            var fit = Lbfgs.Minimize(Loss, [0, 0]);
            return (fit.Status, fit.Point);
        }

        (SolverStatus Status, ReadOnlyMemory<double> Point) Inside()
        {
            var fit = LbfgsB.Minimize(Loss, [0, 0], [-5, -5], [5, 5]);
            return (fit.Status, fit.Point);
        }

        double Loss(ReadOnlySpan<double> point, Span<double> gradient)
        {
            var (x, y) = (point[0], point[1]);
            gradient[0] = 8 * x * (8 * x - 7) * (x - 1) - 1 + x + y;
            gradient[1] = x + y;
            return constant + (4 * x * x * (4 * x * x - 10 * x + 7) - x + 0.5 * (x + y) * (x + y));
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void HiddenTrialsAreComparedByTheirOwnSlopes(bool bounded)
    {
        // Steps of 1 and 2 lower this cubic by 3 and 6. Estimates from the slope at the start and at each trial give 2.5
        // and 2, which would stop the search from going on to the minimum at 1 + √(4/3).
        var constant = Math.ScaleB(1, 47);
        var (status, point) = bounded ? Inside() : Free();
        Assert.Equal(SolverStatus.Converged, status);
        Assert.Equal(1 + Math.Sqrt(4.0 / 3), point.Span[0], 1e-6);

        (SolverStatus Status, ReadOnlyMemory<double> Point) Free()
        {
            var fit = Lbfgs.Minimize(Loss, [0]);
            return (fit.Status, fit.Point);
        }

        (SolverStatus Status, ReadOnlyMemory<double> Point) Inside()
        {
            var fit = LbfgsB.Minimize(Loss, [0], [0], [4]);
            return (fit.Status, fit.Point);
        }

        double Loss(ReadOnlySpan<double> point, Span<double> gradient)
        {
            var x = point[0];
            gradient[0] = 3 * x * x - 6 * x - 1;
            return constant + x * (x * (x - 3) - 1);
        }
    }

    [Theory]
    [InlineData(0)]
    [InlineData(47)]
    public void ALongRunOfStepsToBoundsIsNotAStall(int power)
    {
        // Each step moves one more coordinate to 1 and lowers the loss by 1. The largest gradient component stays at 1,
        // because the next coordinate can now move.
        const int count = 150;
        var constant = Math.ScaleB(1, power);
        var upper = new double[count];
        Array.Fill(upper, 1);
        var fit = LbfgsB.Minimize(Loss, new double[count], new double[count], upper);
        Assert.Equal(SolverStatus.Converged, fit.Status);
        Assert.Equal(upper, fit.Point.ToArray());

        double Loss(ReadOnlySpan<double> x, Span<double> gradient)
        {
            gradient.Clear();
            gradient[0] = -1;
            var sum = x[0];
            for (var i = 0; i < x.Length - 1; i++)
            {
                sum += x[i] * x[i + 1];
                gradient[i] -= x[i + 1];
                gradient[i + 1] -= x[i];
            }

            return constant - sum;
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ALargeConstantDoesNotHideAStepAcrossSeveralBends(bool bounded)
    {
        // The constant makes the wider limits for the end of a search larger than any change in the rest of the loss. If they
        // applied from the start, a long step would end near -11.9, where the loss is higher by about 5.
        const double start = 1.106;
        var point = bounded
            ? LbfgsB.Minimize(Loss, [start], [-10], [10]).Point.Span[0]
            : Lbfgs.Minimize(Loss, [start]).Point.Span[0];
        Assert.Equal(0, 0.1 * point - 5 * Math.Sin(5 * point), 1e-6);
        Assert.True(0.1 - 25 * Math.Cos(5 * point) > 0, $"{point} is not a minimum");
        Assert.True(Waves(point) < Waves(start), $"The loss is higher at {point}");

        static double Loss(ReadOnlySpan<double> x, Span<double> gradient)
        {
            gradient[0] = 0.1 * x[0] - 5 * Math.Sin(5 * x[0]);
            return 1e12 + Waves(x[0]);
        }

        static double Waves(double x) => 0.05 * x * x + Math.Cos(5 * x);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ALargeConstantDoesNotHideAnUphillStep(bool bounded)
    {
        // The first step goes from 0 to a local maximum at 1, where the gradient is zero. It raises the loss by 0.5. The
        // nearest minimum is at 1 - √0.75.
        var (status, point) = bounded ? Inside() : Free();
        Assert.Equal(SolverStatus.Converged, status);
        Assert.Equal(1 - Math.Sqrt(0.75), point.Span[0], 1e-6);

        static (SolverStatus Status, ReadOnlyMemory<double> Point) Free()
        {
            var fit = Lbfgs.Minimize(Loss, [0]);
            return (fit.Status, fit.Point);
        }

        static (SolverStatus Status, ReadOnlyMemory<double> Point) Inside()
        {
            var fit = LbfgsB.Minimize(Loss, [0], [-10], [10]);
            return (fit.Status, fit.Point);
        }

        static double Loss(ReadOnlySpan<double> x, Span<double> gradient)
        {
            var z = x[0] - 1;
            var d = z * z - 0.75;
            gradient[0] = 4 * z * d;
            return Math.ScaleB(1.0, 40) + d * d;
        }
    }

    [Fact]
    public void ProfileLikelihoodAndScoreGiveTheSameGaussianScale()
    {
        var entry = ReferenceFile.Find(s_reference.GetProperty("models"), "gaussian");
        var point = ReferenceFile.Doubles(entry.GetProperty("point"));
        var objective = Gaussian(ReferenceFile.Doubles(entry.GetProperty("y")));
        double Evaluate(double logSigma, bool score)
        {
            Span<double> gradient = stackalloc double[3];
            var loss = objective([point[0], point[1], logSigma], gradient);
            return score ? gradient[2] : loss;
        }

        var minimum = ScalarMinimization.Brent(x => Evaluate(x, false), -3, 3);
        var brent = RootFinding.Brent(x => Evaluate(x, true), -3, 3);
        var bisection = RootFinding.Bisection(x => Evaluate(x, true), -3, 3);
        Assert.True(minimum.Converged && brent.Converged && bisection.Converged);
        Assert.Equal(point[2], brent.X, 2e-12);
        Assert.Equal(point[2], bisection.X, 2e-12);
        // Near the minimum the loss is quadratic in the position error and rounds sooner than the score.
        Assert.Equal(point[2], minimum.X, 5e-8);
        Assert.Equal(entry.GetProperty("value").GetDouble(), minimum.Value, 1e-12);
    }

    private static void CheckGradient(ObjectiveGradient objective, double[] point)
    {
        var gradient = new double[point.Length];
        var scratch = new double[point.Length];
        objective(point, gradient);
        const double Step = 1e-5;
        for (var i = 0; i < point.Length; i++)
        {
            var saved = point[i];
            point[i] = saved + Step;
            var upper = objective(point, scratch);
            point[i] = saved - Step;
            var lower = objective(point, scratch);
            point[i] = saved;
            Assert.Equal(gradient[i], (upper - lower) / (2 * Step), 1e-8);
        }
    }

    private static ObjectiveGradient Gaussian(double[] y) => (point, gradient) =>
    {
        var logSigma = point[2];
        var precision = Math.Exp(-2 * logSigma);
        var loss = y.Length * (logSigma + 0.5 * Math.Log(2 * Math.PI));
        gradient.Clear();
        for (var i = 0; i < y.Length; i++)
        {
            var residual = point[0] + point[1] * s_x[i] - y[i];
            var scaled = precision * residual;
            loss += 0.5 * scaled * residual;
            gradient[0] += scaled;
            gradient[1] += scaled * s_x[i];
            gradient[2] += 1 - scaled * residual;
        }

        return loss;
    };

    private static ObjectiveGradient Poisson(double[] x, double[] y) => (point, gradient) =>
    {
        var loss = 0.0;
        gradient.Clear();
        for (var i = 0; i < y.Length; i++)
        {
            var eta = point[0] + point[1] * x[i];
            var mean = Math.Exp(eta);
            loss += mean - y[i] * eta;
            gradient[0] += mean - y[i];
            gradient[1] += (mean - y[i]) * x[i];
        }

        return loss;
    };

    private static ObjectiveGradient Logistic(double[] y, double penalty) => (point, gradient) =>
    {
        gradient[0] = 0;
        gradient[1] = penalty * point[1];
        var loss = 0.5 * penalty * point[1] * point[1];
        for (var i = 0; i < y.Length; i++)
        {
            var eta = point[0] + point[1] * s_x[i];
            var tail = Math.Exp(-Math.Abs(eta));
            var probability = (eta >= 0 ? 1 : tail) / (1 + tail);
            loss += Math.Max(eta, 0) - y[i] * eta + Math.Log(1 + tail);
            gradient[0] += probability - y[i];
            gradient[1] += (probability - y[i]) * s_x[i];
        }

        return loss;
    };
}
