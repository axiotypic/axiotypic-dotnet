// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;
using System.Text.Json;
using Axiotypic.Numerics.LinearAlgebra;
using Axiotypic.Numerics.Statistics;

namespace Axiotypic.Numerics;

public sealed class LeastSquaresReferenceTests
{
    private static readonly JsonElement s_nist = ReferenceFile.Load("nist_least_squares.json").GetProperty("cases");
    private static readonly JsonElement s_python = ReferenceFile.Load("least_squares.json").GetProperty("cases");

    public static TheoryData<string> Standards => ReferenceFile.Names(s_nist);
    public static TheoryData<string> Simulations => ReferenceFile.Names(s_python);

    [Theory]
    [MemberData(nameof(Standards))]
    public void FitsMatchNistCertifiedValues(string name)
    {
        var test = ReferenceFile.Find(s_nist, name);
        var x = Read(test, "x");
        var y = Read(test, "y");
        var intercept = test.GetProperty("intercept").GetBoolean();
        var matrix = new ReadOnlyTensorSpan<double>(x, [y.Length, x.Length / y.Length]);
        var model = MultipleLinearRegression.Fit(matrix, y, intercept);
        var design = Design(x, y.Length, intercept);
        var ls = LeastSquares.Solve(new ReadOnlyTensorSpan<double>(design, [y.Length, model.Rank]), y);

        // Compare raw powers, as specified by NIST. The tenth-degree Filip design
        // is ill-conditioned even after column scaling.
        var tolerance = name == "Filip" ? 2e-7 : 2e-12;
        var coefficients = Read(test, "coefficients");
        Vector(coefficients, model.Coefficients, tolerance);
        Vector(coefficients, ls.Coefficients, tolerance);
        Assert.Equal(test.GetProperty("df").GetInt32(), model.DegreesOfFreedom);
        Assert.Equal(coefficients.Length, ls.Rank);
        Assert.Equal(y.Length, model.ObservationCount);
        Assert.Equal(x.Length / y.Length, model.ModelDegreesOfFreedom);
        Assert.Equal(intercept, model.HasIntercept);
        Close(Number(test, "r2"), model.RSquared, tolerance);
        Close(Number(test, "modelSS"), model.RegressionSumOfSquares, tolerance);

        if (test.GetProperty("f").ValueKind == JsonValueKind.Null)
        {
            // NIST reports infinite F for the two exact decimal polynomials.
            // Binary conversion of Wampler2 leaves a small, measurable residual.
            Assert.True(model.FStatistic > 1e26);
            Assert.Equal(0, model.FProbability, 1e-100);
            Assert.InRange(model.ResidualStandardDeviation, 0, 1e-13);
            Assert.InRange(ls.ResidualNorm, 0, 1e-12);
            foreach (var error in model.StandardErrors)
            {
                Assert.InRange(error, 0, 1e-13);
            }
        }
        else
        {
            Vector(Read(test, "standardErrors"), model.StandardErrors, tolerance);
            Close(Number(test, "sigma"), model.ResidualStandardDeviation, tolerance);
            Close(Number(test, "residualSS"), model.ResidualSumOfSquares, tolerance);
            Close(Number(test, "residualSS"), ls.ResidualSumOfSquares, tolerance);
            Close(Number(test, "f"), model.FStatistic, tolerance);
        }
    }

    [Theory]
    [MemberData(nameof(Simulations))]
    public void LeastSquaresMatchesNumPyAndSciPy(string name)
    {
        var test = ReferenceFile.Find(s_python, name);
        var y = Read(test, "y");
        var data = Design(Read(test, "x"), y.Length, test.GetProperty("intercept").GetBoolean());
        var n = y.Length;
        var p = data.Length / n;
        var design = new ReadOnlyTensorSpan<double>(data, [n, p]);
        var factor = LeastSquares.Create(design);
        var ls = factor.Solve(y);
        Assert.Equal(n, factor.RowCount);
        Assert.Equal(p, factor.ColumnCount);
        Assert.Equal(p, ls.Rank);
        Assert.Equal(test.GetProperty("df").GetInt32(), ls.DegreesOfFreedom);
        Vector(Read(test, "coefficients"), ls.Coefficients);
        Vector(Read(test, "scipy"), ls.Coefficients);
        Vector(Read(test, "fitted"), ls.FittedValues);
        Vector(Read(test, "residuals"), ls.Residuals);
        Close(Number(test, "residualNorm"), ls.ResidualNorm);
        Close(Number(test, "residualSS"), ls.ResidualSumOfSquares);
        for (var j = 0; j < p; j++)
        {
            double dot = 0, magnitude = 0;
            for (var i = 0; i < n; i++)
            {
                var term = data[i * p + j] * ls.Residuals[i];
                dot += term;
                magnitude += Math.Abs(term);
            }

            Assert.InRange(Math.Abs(dot), 0, 1e-11 * magnitude);
        }
    }

    [Theory]
    [MemberData(nameof(Simulations))]
    public void RegressionDiagnosticsAndInferenceMatchNumPyAndSciPy(string name)
    {
        var test = ReferenceFile.Find(s_python, name);
        var y = Read(test, "y");
        var x = Read(test, "x");
        var p = x.Length / y.Length;
        var intercept = test.GetProperty("intercept").GetBoolean();
        var matrix = new ReadOnlyTensorSpan<double>(x, [y.Length, p]);
        var fit = MultipleLinearRegression.Fit(matrix, y, intercept);
        var coefficients = Read(test, "coefficients");
        Vector(coefficients, fit.Coefficients);
        Vector(Read(test, "scipy"), fit.Coefficients);
        Vector(coefficients.AsSpan(intercept ? 1 : 0), fit.Slopes);
        Close(intercept ? coefficients[0] : 0, fit.Intercept);
        Vector(Read(test, "fitted"), fit.FittedValues);
        Vector(Read(test, "residuals"), fit.Residuals);
        Vector(Read(test, "standardErrors"), fit.StandardErrors);
        Vector(Read(test, "covariance"), fit.Covariance);
        Close(Number(test, "residualSS"), fit.ResidualSumOfSquares);
        Close(Number(test, "totalSS"), fit.TotalSumOfSquares);
        Close(Number(test, "modelSS"), fit.RegressionSumOfSquares);
        Close(Number(test, "sigma"), fit.ResidualStandardDeviation);
        Close(Number(test, "r2"), fit.RSquared);
        Close(Number(test, "adjusted"), fit.AdjustedRSquared);
        Close(Number(test, "f"), fit.FStatistic);
        Close(Number(test, "modelP"), fit.FProbability, 2e-9);
        for (var i = 0; i < y.Length; i++)
        {
            Close(fit.FittedValues[i], fit.Predict(x.AsSpan(i * p, p)));
        }

        for (var j = 0; j < fit.Rank; j++)
        {
            var result = fit.GetCoefficientTest(j);
            Assert.Equal(fit.Coefficients[j], result.Estimate);
            Assert.Equal(fit.StandardErrors[j], result.StandardError);
            Assert.Equal(fit.DegreesOfFreedom, result.DegreesOfFreedom);
            Assert.Equal(AlternativeHypothesis.TwoSided, result.Alternative);
            Close(test.GetProperty("t")[j].GetDouble(), result.Statistic);
            Close(test.GetProperty("p")[j].GetDouble(), result.PValue, 2e-9);
            var interval = result.GetConfidenceInterval();
            Close(test.GetProperty("lower")[j].GetDouble(), interval.Lower);
            Close(test.GetProperty("upper")[j].GetDouble(), interval.Upper);
        }
    }

    private static double[] Design(double[] x, int rows, bool intercept)
    {
        if (!intercept)
        {
            return x;
        }

        var p = x.Length / rows;
        var result = new double[rows * (p + 1)];
        for (var i = 0; i < rows; i++)
        {
            result[i * (p + 1)] = 1;
            x.AsSpan(i * p, p).CopyTo(result.AsSpan(i * (p + 1) + 1));
        }

        return result;
    }

    private static double[] Read(JsonElement test, string field) => ReferenceFile.Doubles(test.GetProperty(field));

    private static double Number(JsonElement test, string field) => test.GetProperty(field).GetDouble();

    private static void Vector(ReadOnlySpan<double> expected, ReadOnlySpan<double> actual, double tolerance = 2e-10)
    {
        Assert.Equal(expected.Length, actual.Length);
        for (var i = 0; i < actual.Length; i++)
        {
            Close(expected[i], actual[i], tolerance);
        }
    }

    private static void Close(double expected, double actual, double tolerance = 2e-10)
    {
        Assert.True(Math.Abs(actual - expected) <= tolerance * Math.Abs(expected),
            $"Expected {expected:R}, got {actual:R}, relative error {Math.Abs((actual - expected) / expected):G5}.");
    }
}
