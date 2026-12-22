// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Text.Json;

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
