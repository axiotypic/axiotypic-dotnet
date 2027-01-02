// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;
using Axiotypic.Numerics.LinearAlgebra;

namespace Axiotypic.Numerics.Optimization;

public sealed class NistNonlinearTests
{
    private static readonly LevenbergMarquardtOptions s_options = new()
    {
        GradientTolerance = 1e-12,
        FunctionTolerance = 1e-14,
        StepTolerance = 1e-13,
        MaxIterations = 3000,
        MaxEvaluations = 20000,
    };

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    public static TheoryData<string> Cases => NistNonlinearModel.Names;

    [Fact]
    public void ReferenceCollectionContainsAllNonlinearProblems()
    {
        var models = Cases.Select(row => new NistNonlinearModel(row.Data)).ToArray();
        Assert.Equal(27, models.Length);
        Assert.Equal(2176, models.Sum(model => model.Observations));
    }

    [Theory]
    [MemberData(nameof(Cases))]
    public void LevenbergMarquardtMatchesCertificateFromSecondStart(string name)
    {
        var model = new NistNonlinearModel(name);
        var fit = LevenbergMarquardt.Minimize(model.Evaluate, model.SecondStart, model.Observations, s_options, Token);

        CheckFit(model, fit);
    }

    [Theory]
    [MemberData(nameof(Cases))]
    public void NumericalJacobianMatchesCertificateFromSecondStart(string name)
    {
        var model = new NistNonlinearModel(name);
        var unused = new double[model.Observations * model.SecondStart.Length];
        var fit = LevenbergMarquardt.Minimize((point, residuals) => model.Evaluate(point, residuals, unused),
            model.SecondStart, model.Observations, s_options, Token);

        CheckFit(model, fit);
    }

    [Theory]
    [MemberData(nameof(Cases))]
    public void LevenbergMarquardtFromFirstStart(string name)
    {
        var model = new NistNonlinearModel(name);
        var fit = LevenbergMarquardt.Minimize(model.Evaluate, model.FirstStart, model.Observations, s_options, Token);

        CheckFit(model, fit);
    }

    [Theory]
    [MemberData(nameof(Cases))]
    public void AnUnusedParameterDoesNotPreventConvergence(string name)
    {
        // The zero column leaves the Jacobian rank deficient at every step.
        var model = new NistNonlinearModel(name);
        var n = model.Parameters.Length;
        var jacobian = new double[model.Observations * n];
        var fit = LevenbergMarquardt.Minimize((point, residuals, output) =>
        {
            model.Evaluate(point[..n], residuals, jacobian);
            output.Clear();
            for (var i = 0; i < residuals.Length; i++)
            {
                jacobian.AsSpan(i * n, n).CopyTo(output[(i * (n + 1))..]);
            }
        }, [.. model.FirstStart, 7], model.Observations, s_options, Token);

        Assert.Equal(SolverStatus.Converged, fit.Status);
        CheckParameters(model, fit);
        Assert.Equal(7, fit.Point.Span[n]);
    }

    [Theory]
    [InlineData("Misra1a")]
    [InlineData("Misra1b")]
    [InlineData("Misra1c")]
    [InlineData("Misra1d")]
    [InlineData("Chwirut1")]
    [InlineData("Chwirut2")]
    [InlineData("Gauss1")]
    [InlineData("Gauss2")]
    [InlineData("Gauss3")]
    [InlineData("DanWood")]
    [InlineData("MGH09")]
    [InlineData("MGH10")]
    [InlineData("Thurber")]
    [InlineData("BoxBOD")]
    [InlineData("Rat42")]
    [InlineData("Rat43")]
    [InlineData("Eckerle4")]
    public void BoundedFitMatchesCertificateForPositiveParameters(string name)
    {
        var model = new NistNonlinearModel(name);
        // Optimize in units of the published starting values. Both the box and
        // the objective scaling are independent of the certified solution.
        var scales = model.SecondStart;
        var n = scales.Length;
        var parameters = new double[n];
        var residuals = new double[model.Observations];
        var jacobian = new double[residuals.Length * n];
        model.Evaluate(scales, residuals, jacobian);
        var initialSum = residuals.Sum(r => r * r);

        double Loss(ReadOnlySpan<double> point, Span<double> gradient)
        {
            for (var j = 0; j < n; j++)
            {
                parameters[j] = point[j] * scales[j];
            }

            model.Evaluate(parameters, residuals, jacobian);
            gradient.Clear();
            double sum = 0;
            for (var i = 0; i < residuals.Length; i++)
            {
                sum += residuals[i] * residuals[i];
                for (var j = 0; j < n; j++)
                {
                    gradient[j] += residuals[i] * jacobian[i * n + j];
                }
            }

            for (var j = 0; j < n; j++)
            {
                gradient[j] *= scales[j] / initialSum;
            }

            return 0.5 * sum / initialSum;
        }

        var options = new LbfgsOptions { GradientTolerance = name is "Thurber" or "MGH10" ? 1e-8 : 1e-6 };
        var fit = LbfgsB.Minimize(Loss, Enumerable.Repeat(1.0, n).ToArray(),
            Enumerable.Repeat(0.01, n).ToArray(), Enumerable.Repeat(4.0, n).ToArray(), options);

        Assert.Equal(SolverStatus.Converged, fit.Status);
        Assert.InRange(fit.ProjectedGradientNorm, 0, options.GradientTolerance);
        Assert.Equal(fit.Value, Loss(fit.Point.Span, new double[n]));
        Assert.Equal(model.ResidualSumOfSquares, 2 * fit.Value * initialSum, 1e-8 * model.ResidualSumOfSquares);
        for (var j = 0; j < n; j++)
        {
            Assert.InRange(fit.Point.Span[j], 0.01, 4);
            Assert.Equal(model.Parameters[j], parameters[j], 5e-6 * model.Parameters[j]);
        }
    }

    private static void CheckFit(NistNonlinearModel model, LevenbergMarquardtResult fit)
    {
        Assert.Equal(SolverStatus.Converged, fit.Status);
        CheckResiduals(model, fit);

        // Lanczos1 has a residual sum of squares near 1.43e-25. Subtraction
        // of nearly identical predictions and observations limits its precision.
        Assert.Equal(model.ResidualSumOfSquares, 2 * fit.Cost, Math.Max(1e-8 * model.ResidualSumOfSquares, 2e-27));
        CheckParameters(model, fit);
    }

    private static void CheckParameters(NistNonlinearModel model, LevenbergMarquardtResult fit)
    {
        for (var j = 0; j < model.Parameters.Length; j++)
        {
            var expected = model.Parameters[j];
            Assert.Equal(expected, fit.Point.Span[j], 3e-6 * Math.Abs(expected));
        }
    }

    private static void CheckResiduals(NistNonlinearModel model, LevenbergMarquardtResult fit)
    {
        var residuals = new double[model.Observations];
        model.Evaluate(fit.Point.Span, residuals, new double[residuals.Length * model.Parameters.Length]);
        Assert.Equal(residuals, fit.Residuals.ToArray());
        var sum = residuals.Sum(r => r * r);
        Assert.Equal(sum, 2 * fit.Cost, 1e-14 * sum);
        Assert.Equal(Math.Sqrt(sum), fit.ResidualNorm, 1e-14 * Math.Sqrt(sum));
    }

    [Theory]
    [MemberData(nameof(Cases))]
    public void AnalyticJacobianMatchesCentralDifferencesAndCertifiedStandardErrors(string name)
    {
        var model = new NistNonlinearModel(name);
        var point = model.Parameters;
        var n = point.Length;
        var m = model.Observations;
        var jacobian = new double[m * n];
        var scratch = new double[m * n];
        var upper = new double[m];
        var lower = new double[m];
        model.Evaluate(point, upper, jacobian);
        Assert.Equal(m - n, model.DegreesOfFreedom);
        Assert.Equal(model.Sigma, Math.Sqrt(model.ResidualSumOfSquares / (m - n)), model.Sigma * 2e-10);

        // Compare entire columns in their own units. In Nelson the smallest
        // parameter is less than 1e-8, while in MGH10 the largest exceeds 6000.
        for (var j = 0; j < n; j++)
        {
            var value = point[j];
            var delta = 1e-6 * Math.Abs(value);
            point[j] = value + delta;
            model.Evaluate(point, upper, scratch);
            point[j] = value - delta;
            model.Evaluate(point, lower, scratch);
            point[j] = value;
            var maxDerivative = 0.0;
            var maxError = 0.0;
            for (var i = 0; i < m; i++)
            {
                var derivative = jacobian[i * n + j];
                maxDerivative = Math.Max(maxDerivative, Math.Abs(derivative));
                maxError = Math.Max(maxError, Math.Abs(derivative - (upper[i] - lower[i]) / (2 * delta)));
            }

            Assert.True(maxError <= 2e-6 * maxDerivative, $"Column {j} has relative error {maxError / maxDerivative:G5}.");
        }

        // Standard errors are sigma times the row norms of the Jacobian pseudoinverse.
        // The certificate gives the parameters to 11 significant figures.
        var svd = SvdFactorization.Create<double>(jacobian.AsTensorSpan([m, n]));
        Assert.Equal(n, svd.Rank);
        var inverse = svd.GetPseudoInverse().ToRowMajor();
        for (var j = 0; j < n; j++)
        {
            var error = model.Sigma * TensorPrimitives.Norm<double>(inverse.AsSpan(j * m, m));
            Assert.Equal(model.StandardErrors[j], error, 2e-6 * model.StandardErrors[j]);
        }
    }
}
