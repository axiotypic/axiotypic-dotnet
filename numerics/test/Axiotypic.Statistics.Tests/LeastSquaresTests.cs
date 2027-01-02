// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;
using Axiotypic.Numerics;
using Axiotypic.Numerics.LinearAlgebra;

namespace Axiotypic.Statistics;

public sealed class LeastSquaresTests
{
    [Fact]
    public void MinimumNormKeepsResidualsSmallerThanTheLeastSubnormal()
    {
        // The coefficient rounds to 1/2. The residual of the second observation is then -2⁻¹⁰⁷⁵.
        var design = new ReadOnlyTensorSpan<double>([1, double.Epsilon], [2, 1]);
        var first = LeastSquares.SolveMinimumNorm(design, new[] { 0.5, 0 });
        var second = LeastSquares.SolveMinimumNorm(design, new[] { -0.5, 0 });
        Assert.Equal(0.5, first.Coefficients[0]);
        Assert.Equal(0, first.ResidualNorm);
        Assert.Equal(-1075 * Math.Log(2), first.LogResidualNorm, 1e-12);
        Assert.Equal(2, first.RelativeResidualDifference(second), 1e-15);
    }

    [Fact]
    public void RelativeDifferenceKeepsResidualsThatRoundToZero()
    {
        // Each residual is half the smallest positive double. The two residual vectors are opposites.
        var solver = LeastSquares.Create(new ReadOnlyTensorSpan<double>([1, 1], [2, 1]));
        var first = solver.Solve<double>([double.Epsilon, 0]);
        var second = solver.Solve<double>([0, double.Epsilon]);
        var exact = solver.Solve<double>([0, 0]);
        Assert.Equal(0, first.Residuals[0]);
        Assert.Equal(2, first.RelativeResidualDifference(second), 1e-15);
        Assert.Equal(1, first.RelativeResidualDifference(exact), 1e-15);
        Assert.Equal(double.PositiveInfinity, exact.RelativeResidualDifference(first));
        Assert.True(double.IsNaN(exact.RelativeResidualDifference(exact)));
    }

    [Fact]
    public void RelativeDifferenceKeepsResidualsThatRoundToInfinity()
    {
        const double Large = 1.5e308;
        var solver = LeastSquares.Create(new ReadOnlyTensorSpan<double>([1, 1, 1], [3, 1]));
        var first = solver.Solve<double>([Large, Large, -Large]);
        var second = solver.Solve<double>([-Large, -Large, Large]);
        Assert.Equal(double.NegativeInfinity, first.Residuals[2]);
        Assert.Equal(2, first.RelativeResidualDifference(second), 1e-15);
        Assert.Equal(0, first.RelativeResidualDifference(first));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void CovarianceFactorReproducesEveryCovarianceAndSupportsOverlappingBuffers(bool intercept)
    {
        double[] data = [1, 0, 2, 1, 3, 0, 4, 1, 5, 0];
        var design = new ReadOnlyTensorSpan<double>(data, [5, 2]);
        var model = MultipleLinearRegression.Fit(design, new[] { 1d, 5, 5, 8, 8 }, intercept);
        var rows = new double[model.Rank][];
        for (var i = 0; i < rows.Length; i++)
        {
            rows[i] = new double[model.Rank];
            rows[i][i] = 1;
            model.ApplyCovarianceFactor(rows[i], rows[i]);
            for (var j = 0; j <= i; j++)
            {
                Assert.Equal(model.Covariance[i * rows.Length + j],
                    TensorPrimitives.Dot<double>(rows[i], rows[j]), 12);
            }
        }

        Assert.Throws<NumericsArgumentException>("weights", () => model.ApplyCovarianceFactor([], rows[0]));
        Assert.Throws<NumericsArgumentException>("destination", () => model.ApplyCovarianceFactor(rows[0], []));
        rows[0][0] = double.PositiveInfinity;
        Assert.Throws<NumericsArgumentException>("weights", () => model.ApplyCovarianceFactor(rows[0], rows[1]));
    }

    [Fact]
    public void CovarianceFactorRequiresResidualDegreesOfFreedom()
    {
        var design = new ReadOnlyTensorSpan<double>(new[] { 0d, 1 }, [2, 1]);
        var fit = MultipleLinearRegression.Fit(design, new[] { 2d, 4 });
        Assert.Throws<InvalidOperationException>(() => fit.ApplyCovarianceFactor([1, 2], new double[2]));
    }

    [Fact]
    public void FactorsAndResultsOwnTheirStorage()
    {
        double[] data = [1, 0, 1, 1, 1, 2, 1, 3];
        var design = new ReadOnlyTensorSpan<double>(data, [4, 2]);
        var solver = LeastSquares.Create(design);
        double[] response = [1, 3, 5, 7];
        var first = solver.Solve(response);
        var model = MultipleLinearRegression.Fit(design, response, includeIntercept: false);
        Assert.Equal<double[]>([1, 0, 1, 1, 1, 2, 1, 3], data);
        Assert.Equal<double[]>([1, 3, 5, 7], response);
        Array.Clear(data);
        Array.Clear(response);
        var next = solver.Solve<int>([5, 4, 3, 2]);
        Assert.Equal<double[]>([5, -1], next.Coefficients.ToArray());
        Assert.Equal<double[]>([1, 2], first.Coefficients.ToArray());
        Assert.Equal<double[]>([1, 3, 5, 7], first.FittedValues.ToArray());
        Assert.Equal(9, model.Predict([1, 4]));
        Assert.Equal(0, model.Intercept);
    }

    [Fact]
    public void TransposedDesignAndStridedResponseUseLogicalOrder()
    {
        int[] columns = [0, 1, 2, 3, 4, 0, 1, 0, 1, 0];
        var predictors = new ReadOnlyTensorSpan<int>(columns, [5, 2], [1, 5]);
        float[] padded = [3, float.NaN, 4, float.NaN, 7, float.NaN, 8, float.NaN, 11];
        var response = new ReadOnlyTensorSpan<float>(padded, [5], [2]);
        var fit = MultipleLinearRegression.Fit(predictors, response);
        Assert.Equal<double[]>([3, 2, -1], fit.Coefficients.ToArray());
        Assert.Equal(12, fit.Predict([5, 1]));
        var ls = LeastSquares.Solve(predictors, response);
        var dense = LeastSquares.Create(predictors).Solve<int>([3, 4, 7, 8, 11]);
        Assert.Equal(dense.Coefficients.ToArray(), ls.Coefficients.ToArray());
        Assert.Equal(dense.Residuals.ToArray(), ls.Residuals.ToArray());
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void PredictorOwnsTheSameCoefficientsAndPredictionsAsTheFullRegression(bool intercept)
    {
        int[] columns = [0, 1, 2, 3, 4, 0, 1, 0, 1, 0];
        var predictors = new ReadOnlyTensorSpan<int>(columns, [5, 2], [1, 5]);
        float[] values = [3, float.NaN, 4, float.NaN, 7, float.NaN, 8, float.NaN, 11];
        var response = new ReadOnlyTensorSpan<float>(values, [5], [2]);
        var full = MultipleLinearRegression.Fit(predictors, response, intercept);
        var predictor = MultipleLinearRegression.FitPredictor(predictors, response, intercept);
        Array.Clear(columns);
        Array.Clear(values);

        Assert.Equal(intercept, predictor.HasIntercept);
        Assert.Equal(full.Intercept, predictor.Intercept);
        Assert.Equal(full.Slopes, predictor.Slopes);
        Assert.Equal(full.Predict([5, 1]), predictor.Predict([5, 1]));
        Assert.Throws<NumericsArgumentException>("predictors", () => predictor.Predict([1]));
        Assert.Throws<NumericsArgumentException>("predictors", () => predictor.Predict([1, double.NaN]));
    }

    [Fact]
    public void PredictorPreservesNestedRemaindersWithinASubtotal()
    {
        var design = IdentityDesign(5);
        double[] targets = [1, 1, 1, 1, 1];
        var predictor = MultipleLinearRegression.FitPredictor(design, targets, includeIntercept: false);
        var fit = MultipleLinearRegression.Fit(design, targets, includeIntercept: false);
        // The 1e20 terms cancel inside the compensation for the 1e40 terms.
        // The rounded subtotal can be either zero or a nonzero multiple of 16384.
        foreach (var small in new[] { 1.0, 16385.0, -16385.0 })
        {
            double[] query = [1e40, 1e20, small, -1e20, -1e40];
            Assert.Equal(small, predictor.Predict(query));
            Assert.Equal(small, fit.Predict(query));
        }
    }

    [Fact]
    public void PredictorRetainsRemaindersWithinTheSmallPartOfASplitResponse()
    {
        var design = IdentityDesign(6);
        double[] targets = [Math.ScaleB(1, 1000), 0.5, 0.5, 0.5, 0.5, 0.5];
        var predictor = MultipleLinearRegression.FitPredictor(design, targets, includeIntercept: false);
        Assert.Equal(0.5, predictor.Predict([0, 1e40, 1e20, 1, -1e20, -1e40]));
    }

    [Fact]
    public void PredictorSubtractsANumberBeforeItRounds()
    {
        // A sum of 1e16 and 3 is not a double. The nearest one is 1e16 + 4.
        var predictor = MultipleLinearRegression.FitPredictor(IdentityDesign(2), new[] { 1, 1 }, includeIntercept: false);
        Assert.Equal(1e16 + 4, predictor.Evaluate([1e16, 3], 0));
        Assert.Equal(3, predictor.Evaluate([1e16, 3], 0, 1e16));
        Assert.Equal(-1, predictor.Evaluate([1e16, 3], 0, 1e16 + 4));

        // The predictor scales the responses. A number that is far smaller than they are must not lose digits to that.
        var large = Math.ScaleB(1, 1000);
        double[] targets = [large, 0.5, 0.5];
        var split = MultipleLinearRegression.FitPredictor(IdentityDesign(3), targets, includeIntercept: false);
        Assert.Equal(0.5, split.Evaluate([1, 1, 0], 0, large));
        Assert.Equal(0.5 - 0.1, split.Evaluate([0, 1, 0], 0, 0.1));
        Assert.Equal(-1e-310, split.Evaluate([0, 0, 0], 0, 1e-310));
        Assert.Equal(double.MaxValue / 2, split.Evaluate([0, 0, 0], 0, -double.MaxValue / 2));
    }

    [Fact]
    public void AnOffsetCanBringAPredictionBackIntoRange()
    {
        var predictor = MultipleLinearRegression.FitPredictor(IdentityDesign(2), new[] { 1, 1 }, includeIntercept: false);
        var max = double.MaxValue;
        foreach (var sign in new[] { 1, -1 })
        {
            double[] row = [sign * max, sign * (max / 2)];
            var prediction = predictor.Predict(row);
            Assert.Equal(sign * double.PositiveInfinity, prediction);
            Assert.Equal(sign * (max / 2), predictor.AddOffset(prediction, row, -sign * max));
            Assert.Equal(prediction, predictor.AddOffset(prediction, row, sign * max));
            Assert.True(double.IsNaN(predictor.AddOffset(prediction, row, double.NaN)));
        }
    }

    [Fact]
    public void AnOffsetAndAPredictionRoundTogetherAtTheOverflowBoundary()
    {
        var predictor = MultipleLinearRegression.FitPredictor(IdentityDesign(2), new[] { 1, 1 }, includeIntercept: false);
        var quarterStep = Math.ScaleB(1.0, 969);
        double[] row = [double.MaxValue, quarterStep];
        var prediction = predictor.Predict(row);
        Assert.Equal(double.MaxValue, prediction);
        Assert.Equal(double.PositiveInfinity, predictor.AddOffset(prediction, row, quarterStep));
    }

    [Fact]
    public void PredictorKeepsModerateCancellationAndZerosAllocationFree()
    {
        var design = new ReadOnlyTensorSpan<double>([1, 0, 0, 1], [2, 2]);
        var predictor = MultipleLinearRegression.FitPredictor(design, new[] { 1, 1 }, includeIntercept: false);
        double[] query = [1e8, -99_999_996];
        double[] zeros = [0, 0];
        Assert.Equal(4, predictor.Predict(query));
        Assert.Equal(0, predictor.Predict(zeros));
        var before = AllocationCounter.Start();
        double total = 0;
        for (var i = 0; i < 10; i++)
        {
            total += predictor.Predict(query) + predictor.Predict(zeros);
        }

        Assert.Equal(0, GC.GetAllocatedBytesForCurrentThread() - before);
        Assert.Equal(40, total);
    }

    [Fact]
    public void ANumberNearTheOriginOfTheResponseNeedsNoExactSum()
    {
        // Doubles near 2⁶⁰ are 256 apart. The line has the slope 1.1 and the value 1.1 at zero, in units of that.
        const double Origin = 1L << 60;
        double[] response = [Origin + 256, Origin + 512, Origin + 1024, Origin + 1024];
        var design = new ReadOnlyTensorSpan<double>([0d, 1, 2, 3], [4, 1]);
        var predictor = MultipleLinearRegression.FitPredictor(design, response, includeIntercept: true);
        double[] query = [1.5];
        Assert.Equal(256 * 2.75, predictor.Evaluate(query, 1, Origin), 1e-12);
        Assert.Equal(256 * 1.75, predictor.Evaluate(query, 1, Origin + 256), 1e-12);
        for (var x = -5.0; x < 5; x += 0.7)
        {
            var exact = predictor.ExactPrediction([x]);
            exact.AddProduct(-Origin, 1);
            Assert.Equal(exact.GetSum(), predictor.Evaluate([x], 1, Origin), 1e-12);
        }

        // The exact sum allocates.
        var before = AllocationCounter.Start();
        var total = 0.0;
        for (var i = 0; i < 10; i++)
        {
            total += predictor.Evaluate(query, 1, Origin);
        }

        Assert.Equal(0, GC.GetAllocatedBytesForCurrentThread() - before);
        Assert.Equal(2560 * 2.75, total, 1e-11);
    }

    [Fact]
    public void PredictorPreservesBothPartsOfASplitResponse()
    {
        var design = new ReadOnlyTensorSpan<double>([1, 0, 0, 1, 0, 0], [3, 2]);
        var large = Math.ScaleB(1, 1023);
        double[] response = [large, double.Epsilon, 0];
        var predictor = MultipleLinearRegression.FitPredictor(design, response, includeIntercept: false);
        Assert.Equal(large, predictor.Predict([1, 0]));
        Assert.Equal(double.Epsilon, predictor.Predict([0, 1]));
    }

    [Fact]
    public void PredictionRetainsSmallTermsWhenThePartsOfASplitResponseCancel()
    {
        var design = IdentityDesign(3);
        var large = Math.ScaleB(1, 1000);
        var predictor = MultipleLinearRegression.FitPredictor(design, new[] { 1, 1, 1 / large },
            includeIntercept: false);

        Assert.Equal(1e-20, predictor.Predict([1, 1e-20, -large]));
        Assert.Equal(1e-10, predictor.Predict([1, 1e-10, -large]));
    }

    [Theory]
    [InlineData(1)]
    [InlineData(-1)]
    public void PredictionCombinesSplitResponsesBeforeRoundingAtOverflow(double sign)
    {
        var design = IdentityDesign(3);
        var large = Math.ScaleB(1, 1000);
        double[] targets = [1, 1, 1 / large];
        var predictor = MultipleLinearRegression.FitPredictor(design, targets, includeIntercept: false);
        var fit = MultipleLinearRegression.Fit(design, targets, includeIntercept: false);

        // The first two terms reach the overflow midpoint. The third contributes exactly ±1.
        var max = sign * double.MaxValue;
        var halfUlp = Math.ScaleB(sign, 970);
        Assert.Equal(max, predictor.Predict([max, halfUlp, -sign * large]));
        Assert.Equal(max, fit.EstimateLinearCombination([max, halfUlp, -sign * large]));
        Assert.Equal(sign * double.PositiveInfinity, predictor.Predict([max, halfUlp, 0]));
        Assert.Equal(sign * double.PositiveInfinity, predictor.Predict([max, halfUlp, sign * large]));
    }

    [Fact]
    public void PredictionRetriesAFiniteSubtotalAtTheOverflowMidpoint()
    {
        var predictor = MultipleLinearRegression.FitPredictor(IdentityDesign(5), new[] { 1, 1, 1, 1, 1 },
            includeIntercept: false);

        // The two small terms can each round away in the compensation for MaxValue.
        var quarterUlp = Math.ScaleB(1, 969);
        var small = Math.ScaleB(1, 916);
        var last = quarterUlp - 2 * small;
        Assert.Equal(double.MaxValue,
            predictor.Predict([double.MaxValue, quarterUlp, small, small, double.BitDecrement(last)]));
        Assert.Equal(double.PositiveInfinity, predictor.Predict([double.MaxValue, quarterUlp, small, small, last]));
    }

    private static ReadOnlyTensorSpan<double> IdentityDesign(int size)
    {
        var data = new double[size * size];
        for (var i = 0; i < size; i++)
        {
            data[i * size + i] = 1;
        }

        return new ReadOnlyTensorSpan<double>(data, [size, size]);
    }

    [Theory]
    [InlineData(1e16)]
    [InlineData(-1e16)]
    public void PredictionRetainsSmallQueriesWhenSubtractingALargeOrigin(double a)
    {
        var b = a + Math.CopySign(2, a);
        var design = new ReadOnlyTensorSpan<double>([a, -1, a, 1, b, -1, b, 1], [4, 2]);
        double[] response = [a, a, b, b];
        var fit = MultipleLinearRegression.Fit(design, response);
        var predictor = MultipleLinearRegression.FitPredictor(design, response);

        Assert.Equal(0, fit.Intercept);
        Assert.Equal<double>([1, 0], fit.Slopes);
        // Subtracting the origin rounds 1 away entirely and rounds -3 to a different offset.
        Assert.Equal(1, fit.Predict([1, double.Epsilon]));
        Assert.Equal(1, predictor.Predict([1, 0]));
        Assert.Equal(-3, predictor.Predict([-3, 0]));
        Assert.Equal(b, predictor.Predict([b, 0]));
        Assert.Throws<NumericsArgumentException>("predictors", () => predictor.Predict([1, double.NaN]));
    }

    [Fact]
    public void PredictionRetainsSmallTermsWhenTheOriginCorrectionCancelsAnotherFeature()
    {
        const double a = 1e16;
        var design = new ReadOnlyTensorSpan<double>([a, -2, -2, a, 2, 2, a + 2, -2, 2, a + 2, 2, -2], [4, 3]);
        double[] response = [a - 4, a + 4, a + 2, a + 2];
        var predictor = MultipleLinearRegression.FitPredictor(design, response);

        Assert.Equal(0, predictor.Intercept);
        Assert.Equal<double>([1, 1, 1], predictor.Slopes);
        // Subtracting the training origin rounds 1 away but preserves 2.
        Assert.Equal(1e-20, predictor.Predict([2, -2, 1e-20]));
        Assert.Equal(1e-20, predictor.Predict([1, -1, 1e-20]));
        Assert.Equal(-1e-20, predictor.Predict([-1, 1, -1e-20]));
        Assert.Equal(1e-10, predictor.Predict([1, -1, 1e-10]));
    }

    [Fact]
    public void PredictionRetainsASmallOriginWhenLargeQueriesCancel()
    {
        var design = new ReadOnlyTensorSpan<double>([2, -1, 2, 1, 3, -1, 3, 1], [4, 2]);
        var predictor = MultipleLinearRegression.FitPredictor(design, new[] { -3, 3, -6, 0 });

        // y = −3(x₀ − 2) + 3x₁. The subtraction rounds back to x₀.
        Assert.Equal(6, predictor.Predict([1e18, 1e18]));
        Assert.Equal(6, predictor.Predict([1e40, 1e40]));
    }

    [Fact]
    public void PredictionRetriesWhenTheWeightedSubtractionErrorUnderflows()
    {
        var design = new ReadOnlyTensorSpan<double>([2, 3.5], [2, 1]);
        var predictor = MultipleLinearRegression.FitPredictor(design, new[] { 12, 21 });

        // The query is normal, but its product with the scaled weight 6 / 8 loses bits.
        var query = double.BitIncrement(Math.ScaleB(1, -1022));
        Assert.Equal(6 * query, predictor.Predict([query]));
    }

    [Fact]
    public void PredictionCombinesAnUnderflowingSlopeAndAnUnderflowingScaledFeature()
    {
        var large = Math.ScaleB(1, 800);
        var tiny = 1 / large;
        var design = new ReadOnlyTensorSpan<double>([large, 0, 0, large], [2, 2]);
        var model = MultipleLinearRegression.FitPredictor(design, new[] { tiny, large }, includeIntercept: false);

        // Both terms contribute tiny, even though tiny / large rounds to zero.
        Assert.Equal<double>([0, 1], model.Slopes);
        Assert.Equal(2 * tiny, model.Predict([large, tiny]));
        Assert.Equal(0, model.Predict([large, -tiny]));
        Assert.Throws<NumericsArgumentException>("predictors", () => model.Predict([tiny, double.NaN]));
    }

    [Fact]
    public void PredictionRetainsASubnormalAfterOverflowingProductsCancel()
    {
        var large = Math.ScaleB(1, 800);
        var tiny = 1 / large;
        var design = new ReadOnlyTensorSpan<double>([tiny, 0, 0, 0, tiny, 0, 0, 0, 1], [3, 3]);
        var model = MultipleLinearRegression.FitPredictor(design, new[] { 1, -1, double.Epsilon },
            includeIntercept: false);

        Assert.Equal(double.Epsilon, model.Predict([large, large, 1]));
        Assert.Equal(0, model.Predict([large, large, 0.5]));
        Assert.Equal(2 * double.Epsilon, model.Predict([large, large, 1.5]));
        Assert.Equal(double.PositiveInfinity, model.Predict([large, 0, 1]));
    }

    [Fact]
    public void PredictionRetainsTheFittedInterceptAndOriginsWhenScaledInputsOverflow()
    {
        var large = Math.ScaleB(1, 800);
        var tiny = 1 / large;
        var design = new ReadOnlyTensorSpan<double>([2 * tiny, 3 * tiny, 3 * tiny, 3 * tiny, 2 * tiny, 4 * tiny],
            [3, 2]);
        var model = MultipleLinearRegression.FitPredictor(design, new[] { 4, 5, 3 });
        var fit = MultipleLinearRegression.Fit(design, new[] { 4, 5, 3 });

        // The model is 5 + (x₀ − x₁) / tiny, with nonzero predictor and response origins.
        Assert.Equal(5, model.Predict([large, large]));
        Assert.Equal(-10, fit.EstimateLinearCombination([-2, large, large]));
        Assert.Equal(0, fit.EstimateLinearCombination([0, large, large]));
        Assert.Equal(11, fit.EstimateLinearCombination([2, 2 * tiny, tiny]));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void SinglePredictorAgreesWithSimpleRegression(bool intercept)
    {
        int[] x = [-3, 0, 4, 1, 6, 8, 9];
        double[] y = [-5, 1, 2, 5, 8, 7, 10];
        var straight = LinearRegression.Fit(x, y, includeIntercept: intercept);
        var fit = MultipleLinearRegression.Fit(new ReadOnlyTensorSpan<int>(x, [7, 1]), y, intercept);
        var slope = fit.GetCoefficientTest(intercept ? 1 : 0);
        Assert.Equal(straight.Slope, slope.Estimate, 1e-14);
        Assert.Equal(straight.SlopeStandardError, slope.StandardError, 1e-14);
        Assert.Equal(straight.Intercept, fit.Intercept, 1e-14);
        Assert.Equal(straight.RSquared, fit.RSquared, 1e-14);
        Assert.Equal(straight.ResidualStandardDeviation, fit.ResidualStandardDeviation, 1e-14);
        Assert.Equal(straight.PValue, slope.PValue, 1e-14);
        Assert.Equal(straight.PValue, fit.FProbability, 1e-14);
        Assert.Equal(slope.Statistic * slope.Statistic, fit.FStatistic, 1e-12);
    }

    [Fact]
    public void PerfectFitAndConstantResponseHaveDefinedLimits()
    {
        var predictors = new ReadOnlyTensorSpan<int>([0, 1, 2, 3], [4, 1]);
        int[] y = [2, 5, 8, 11];
        var exact = MultipleLinearRegression.Fit(predictors, y);
        Assert.Equal(1, exact.RSquared);
        Assert.Equal(0, exact.ResidualNorm);
        Assert.Equal(0, exact.ResidualStandardDeviation);
        Assert.Equal(double.PositiveInfinity, exact.FStatistic);
        Assert.Equal(0, exact.FProbability);
        Assert.Equal(0, exact.GetCoefficientTest(1).PValue);
        Assert.Equal((3.0, 3.0), exact.GetCoefficientTest(1).GetConfidenceInterval());
        Array.Fill(y, 4);
        var constant = MultipleLinearRegression.Fit(predictors, y);
        Assert.Equal(4, constant.Intercept);
        Assert.Equal(0, constant.Slopes[0]);
        Assert.True(double.IsNaN(constant.RSquared));
        Assert.True(double.IsNaN(constant.AdjustedRSquared));
        Assert.True(double.IsNaN(constant.FStatistic));
        Assert.True(double.IsNaN(constant.FProbability));
        Assert.True(double.IsNaN(constant.GetCoefficientTest(1).PValue));
    }

    [Fact]
    public void SaturatedModelHasNoResidualDegreesOfFreedom()
    {
        var matrix = new ReadOnlyTensorSpan<int>([0, 0, 1, 0, 0, 1], [3, 2]);
        var fit = MultipleLinearRegression.Fit(matrix, new[] { 2, 3, 4 });
        Assert.Equal<double[]>([2, 1, 2], fit.Coefficients.ToArray());
        Assert.Equal(0, fit.DegreesOfFreedom);
        Assert.True(double.IsNaN(fit.ResidualStandardDeviation));
        Assert.True(double.IsNaN(fit.AdjustedRSquared));
        Assert.True(double.IsNaN(fit.FStatistic));
        Assert.True(double.IsNaN(fit.FProbability));
        Assert.True(double.IsNaN(fit.GetCoefficientTest(0).GetConfidenceInterval().Lower));
        Assert.All(fit.StandardErrors.ToArray(), e => Assert.True(double.IsNaN(e)));
        Assert.All(fit.Covariance.ToArray(), e => Assert.True(double.IsNaN(e)));
        var square = LeastSquares.Solve(new ReadOnlyTensorSpan<int>([2, 0, 1, 2], [2, 2]), new[] { 4, 8 });
        Assert.Equal<double[]>([2, 3], square.Coefficients.ToArray());
    }

    [Fact]
    public void PowerOfTwoScalingProtectsPredictorsMeasuredInDifferentUnits()
    {
        var small = Math.ScaleB(1, -900);
        var large = Math.ScaleB(1, 900);
        double[] data = [0, 0, small, 0, 0, large, small, large];
        var predictors = new ReadOnlyTensorSpan<double>(data, [4, 2]);
        var fit = MultipleLinearRegression.Fit(predictors, new[] { 1, 3, 4, 6 });
        Assert.Equal<double[]>([1, 2 * large, 3 * small], fit.Coefficients.ToArray());
        Assert.Equal(11, fit.Predict([2 * small, 2 * large]));
    }

    [Fact]
    public void SeparatelyIdentifiableResponsesCanSpanTheDoubleRange()
    {
        var small = Math.ScaleB(1, -900);
        var large = Math.ScaleB(1, 900);
        var matrix = new ReadOnlyTensorSpan<double>([small, 0, 0, large], [2, 2]);
        var fit = LeastSquares.Solve(matrix, new[] { small, large });
        Assert.Equal<double[]>([1, 1], fit.Coefficients.ToArray());
        Assert.Equal<double[]>([small, large], fit.FittedValues.ToArray());
    }

    [Theory]
    [InlineData(-800)]
    [InlineData(800)]
    public void InferenceRemainsFiniteWhenSumsOfSquaresUnderflowOrOverflow(int exponent)
    {
        double[] data = [0, 1, 2, 3, 4, 5];
        double[] response = [1, 2, 2, 4, 6, 7];
        var reference = MultipleLinearRegression.Fit(new ReadOnlyTensorSpan<double>(data, [6, 1]), response);
        for (var i = 0; i < data.Length; i++)
        {
            data[i] = Math.ScaleB(data[i], exponent);
            response[i] = Math.ScaleB(response[i], exponent);
        }

        var fit = MultipleLinearRegression.Fit(new ReadOnlyTensorSpan<double>(data, [6, 1]), response);
        Assert.Equal(exponent > 0 ? double.PositiveInfinity : 0, fit.ResidualSumOfSquares);
        Assert.Equal(reference.RSquared, fit.RSquared);
        Assert.Equal(reference.FStatistic, fit.FStatistic);
        Assert.Equal(reference.Slopes[0], fit.Slopes[0]);
        Assert.Equal(reference.StandardErrors[1], fit.StandardErrors[1]);
        Assert.Equal(reference.Covariance[3], fit.Covariance[3]);
        Assert.Equal(reference.GetCoefficientTest(1).PValue, fit.GetCoefficientTest(1).PValue);
    }

    [Fact]
    public void OriginTranslationPreservesSmallChangesAtLargeOffsets()
    {
        var offset = Math.ScaleB(1, 48);
        double[] x = [offset, offset + 1, offset + 2, offset + 3, offset + 4];
        double[] y = [offset + 1, offset + 3, offset + 5, offset + 7, offset + 9];
        var fit = MultipleLinearRegression.Fit(new ReadOnlyTensorSpan<double>(x, [5, 1]), y);
        Assert.Equal(2, fit.Slopes[0]);
        Assert.Equal(1 - offset, fit.Intercept);
        Assert.Equal(offset + 11, fit.Predict([offset + 5]));
    }

    [Fact]
    public void RejectsWideOrDependentDesignsIncludingDuplicateIntercept()
    {
        Assert.Throws<InvalidOperationException>(() => LeastSquares.Create(
            new ReadOnlyTensorSpan<double>([1, 2, 3, 4, 5, 6], [2, 3])));
        Assert.Throws<InvalidOperationException>(() => LeastSquares.Create(
            new ReadOnlyTensorSpan<double>([1, 2, 3, 6, 4, 8], [3, 2])));
        Assert.Throws<InvalidOperationException>(() => MultipleLinearRegression.Fit(
            new ReadOnlyTensorSpan<double>([1, 2, 1, 3, 1, 4], [3, 2]), new[] { 1, 2, 3 }));
        Assert.Throws<InvalidOperationException>(() => MultipleLinearRegression.Fit(
            new ReadOnlyTensorSpan<int>([1, 0, 0, 1], [2, 2]), new[] { 3, 7 }));
        Assert.Throws<InvalidOperationException>(() => LeastSquares.Create(
            new ReadOnlyTensorSpan<double>([1, 1, 2, 2, 3, double.BitIncrement(3)], [3, 2])));
    }

    [Fact]
    public void RejectsInvalidShapesAndNonfiniteObservations()
    {
        Assert.Throws<NumericsArgumentException>(() => LeastSquares.Create(default(ReadOnlyTensorSpan<double>)));
        Assert.Throws<NumericsArgumentException>(() => LeastSquares.Create(new ReadOnlyTensorSpan<int>([1, 2])));
        Assert.Throws<NumericsArgumentException>(() => LeastSquares.Create(
            new ReadOnlyTensorSpan<int>(Array.Empty<int>(), [0, 2])));
        Assert.Throws<NumericsArgumentException>(() => LeastSquares.Create(
            new ReadOnlyTensorSpan<double>([1, double.PositiveInfinity], [2, 1])));
        Assert.Throws<NumericsArgumentException>(() => LeastSquares.Create(
            new ReadOnlyTensorSpan<NaInt<int>>([1, NaInt<int>.Na], [2, 1])));
        var design = LeastSquares.Create(new ReadOnlyTensorSpan<int>([1, 2], [2, 1]));
        Assert.Throws<NumericsArgumentException>("response", () => design.Solve(new[] { 2 }));
        Assert.Throws<NumericsArgumentException>("response", () => design.Solve(new[] { 1, double.NaN }));
        Assert.Throws<NumericsArgumentException>("response", () => design.Solve(
            new ReadOnlyTensorSpan<int>([1, 2], [1, 2])));
        Assert.Throws<NumericsArgumentException>("response", () => MultipleLinearRegression.Fit(
            new ReadOnlyTensorSpan<int>([1, 2, 3], [3, 1]), new NaInt<int>[] { 1, 2, NaInt<int>.Na }));
    }

    [Fact]
    public void PredictionRemainsFiniteWhenNewValuesAreFarFromTheTrainingScale()
    {
        var small = Math.ScaleB(1, -800);
        var large = Math.ScaleB(1, 800);
        foreach (var scale in new[] { small, large })
        {
            double[] x = [0, scale, 2 * scale];
            var fit = MultipleLinearRegression.Fit(new ReadOnlyTensorSpan<double>(x, [3, 1]), x);
            Assert.Equal(1 / scale, fit.Predict([1 / scale]));
        }
    }

    [Fact]
    public void ScaledPredictionProductsCanOverflowWhileThePredictionIsFinite()
    {
        var design = new ReadOnlyTensorSpan<int>([-1, 0, 1], [3, 1]);
        var model = MultipleLinearRegression.Fit(design, new[] { -0.75, 0, 0.75 });
        Assert.Equal(0.75 * double.MaxValue, model.Predict([double.MaxValue]));
    }

    [Fact]
    public void LargeResponseProjectionDoesNotEraseAnIndependentSmallComponent()
    {
        var large = Math.ScaleB(1.5, 1023);
        var small = double.Epsilon;
        double[] design = [1, 0, 1, 0, 0, small];
        double[] y = [large, large, small];
        var fit = LeastSquares.Solve(new ReadOnlyTensorSpan<double>(design, [3, 2]), y);
        Assert.Equal<double[]>([large, 1], fit.Coefficients.ToArray());
        Assert.Equal(y, fit.FittedValues.ToArray());
        Assert.Equal(0, fit.ResidualNorm);
    }

    [Fact]
    public void ADesignColumnCanSpanTheDoubleRange()
    {
        var large = Math.ScaleB(1, 1023);
        const double tiny = double.Epsilon;
        var design = new ReadOnlyTensorSpan<double>([large, tiny], [2, 1]);
        var solver = LeastSquares.Create(design);
        foreach (var fit in new[] { LeastSquares.Solve(design, new[] { large, tiny }), solver.Solve<double>([large, tiny]) })
        {
            Assert.Equal<double[]>([1], fit.Coefficients.ToArray());
            Assert.Equal<double[]>([large, tiny], fit.FittedValues.ToArray());
            Assert.Equal<double[]>([0, 0], fit.Residuals.ToArray());
            Assert.Equal(0, fit.ResidualNorm);
            Assert.Equal(double.NegativeInfinity, fit.LogResidualNorm);
        }

        // The factors take another response. The second row then has a residual of 3 - (-1) times the smallest double.
        var next = solver.Solve<double>([-large, 3 * tiny]);
        Assert.Equal<double[]>([-1], next.Coefficients.ToArray());
        Assert.Equal<double[]>([-large, -tiny], next.FittedValues.ToArray());
        Assert.Equal<double[]>([0, 4 * tiny], next.Residuals.ToArray());
        Assert.Equal(4 * tiny, next.ResidualNorm);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void ARegressionPredictorCanSpanTheDoubleRange(bool intercept)
    {
        var large = Math.ScaleB(1, 1023);
        const double tiny = double.Epsilon;
        double[] x = [large, tiny, 0, 0];
        var fit = MultipleLinearRegression.Fit(new ReadOnlyTensorSpan<double>(x, [4, 1]), x, intercept);
        Assert.Equal<double[]>(intercept ? [0, 1] : [1], fit.Coefficients.ToArray());
        Assert.Equal(x, fit.FittedValues.ToArray());
        Assert.Equal(0, fit.ResidualNorm);
        Assert.Equal(1, fit.RSquared);
        Assert.Equal(tiny, fit.Predict([tiny]));
    }

    [Theory]
    [InlineData(2, 1)]
    [InlineData(0, -1)]
    public void ATinyDesignEntryCanDetermineAnotherCoefficient(int response, int expected)
    {
        // The first row gives a first coefficient of 1. The second row is then unit + b = response × unit.
        var large = Math.ScaleB(1, 1023);
        var unit = Math.ScaleB(1, -60);
        var design = new ReadOnlyTensorSpan<double>([large, 0, unit, 1], [2, 2]);
        var fit = LeastSquares.Solve(design, new[] { large, response * unit });
        Assert.Equal<double[]>([1, expected * unit], fit.Coefficients.ToArray());
        Assert.Equal<double[]>([large, response * unit], fit.FittedValues.ToArray());
        Assert.Equal(0, fit.ResidualNorm);
    }

    [Theory]
    [InlineData(0, 1)]
    [InlineData(1, 2)]
    public void ATinyDesignEntryWithALargeResponseCountsInFull(int first, int expected)
    {
        // xᵀ y = first + 1 and xᵀ x = 2²⁰⁰ to double precision.
        var design = new ReadOnlyTensorSpan<double>([Math.ScaleB(1, 100), Math.ScaleB(1, -1000)], [2, 1]);
        double[] response = [Math.ScaleB(first, -100), Math.ScaleB(1, 1000)];
        var fit = LeastSquares.Solve(design, response);
        Assert.Equal(Math.ScaleB(expected, -200), fit.Coefficients[0]);
        Assert.Equal<double[]>([Math.ScaleB(expected, -100), 0], fit.FittedValues.ToArray());
        Assert.Equal<double[]>([Math.ScaleB(first - expected, -100), response[1]], fit.Residuals.ToArray());
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void ATinyDesignEntryDoesNotDisturbAnOrdinaryFit(bool intercept)
    {
        // The smallest entry is 1e-310. It cannot change a digit of a fit whose numbers are all near one.
        double[] x = [5, 1e-310, 2, 3, 4.5, 1];
        double[] y = [9.5, 1.5, 4.5, 8, 9, 3.5];
        var fit = MultipleLinearRegression.Fit(new ReadOnlyTensorSpan<double>(x, [6, 1]), y, intercept);
        x[1] = 0;
        var expected = MultipleLinearRegression.Fit(new ReadOnlyTensorSpan<double>(x, [6, 1]), y, intercept);
        Assert.Equal(expected.Coefficients.ToArray(), fit.Coefficients.ToArray());
        Assert.Equal(expected.StandardErrors.ToArray(), fit.StandardErrors.ToArray());
        Assert.Equal(expected.Residuals.ToArray(), fit.Residuals.ToArray());
        Assert.Equal(expected.FProbability, fit.FProbability);
        // Without an intercept, the fitted value of that row is the entry times the slope.
        Assert.Equal(intercept ? expected.FittedValues[1] : 1e-310 * fit.Slopes[0], fit.FittedValues[1]);
    }

    [Fact]
    public void ATinyDesignEntryCountsWhenItsEffectIsBelowTheScaleOfTheResponse()
    {
        // The first row gives a first coefficient of 1. The second row is then 2⁻¹⁰⁷⁴ + 2⁻¹⁰⁰⁰ b = 0.
        var large = Math.ScaleB(1, 1023);
        var design = new ReadOnlyTensorSpan<double>([large, 0, double.Epsilon, Math.ScaleB(1, -1000)], [2, 2]);
        var fit = LeastSquares.Solve(design, new[] { large, 0 });
        Assert.Equal<double[]>([1, -Math.ScaleB(1, -74)], fit.Coefficients.ToArray());
        Assert.Equal<double[]>([large, 0], fit.FittedValues.ToArray());
        Assert.Equal(0, fit.ResidualNorm);
    }

    [Fact]
    public void ATinyDesignEntryCountsWithAResidualFarSmallerThanTheResponse()
    {
        // The second coefficient is the mean of the last two responses, 2¹⁰⁰⁰. That leaves 2⁹⁵⁰ in the second row. The first
        // coefficient is then 2⁻¹⁰⁰⁰ × 2⁹⁵⁰ / (1.5 × 2¹⁰⁰)² = 2⁻²⁵⁰ / 2.25.
        var large = Math.ScaleB(1, 1000);
        var gap = Math.ScaleB(1, 950);
        var design = new ReadOnlyTensorSpan<double>(
            [Math.ScaleB(1.5, 100), 0, Math.ScaleB(1, -1000), 1, 0, 1], [3, 2]);
        var fit = LeastSquares.Solve(design, new[] { 0, large + gap, large - gap });
        Assert.Equal<double[]>([Math.ScaleB(1 / 2.25, -250), large], fit.Coefficients.ToArray());
        Assert.Equal<double[]>([-Math.ScaleB(2.0 / 3, -150), gap, -gap], fit.Residuals.ToArray());
    }

    [Fact]
    public void ATinyDesignEntryCountsAfterTheResponsesAreCentered()
    {
        // The predictor adds up to zero. So the slope is 2 × 2⁻⁹⁸⁰ × 2⁹⁹⁷ / (2 × 2²⁰⁰), and the intercept is the mean.
        var b = Math.ScaleB(1, 1000);
        var d = Math.ScaleB(1, 997);
        var (x, large) = (Math.ScaleB(1, -980), Math.ScaleB(1, 100));
        var design = new ReadOnlyTensorSpan<double>([x, -x, large, -large], [4, 1]);
        double[] response = [b + d, b - d, b, b];
        var fit = MultipleLinearRegression.Fit(design, response);
        Assert.Equal<double[]>([b, Math.ScaleB(1, -183)], fit.Coefficients.ToArray());
        Assert.Equal<double[]>([d, -d, -Math.ScaleB(1, -83), Math.ScaleB(1, -83)], fit.Residuals.ToArray());
        Assert.Equal(fit.Coefficients.ToArray(), MultipleLinearRegression.FitPredictor(design, response).Slopes.ToArray().Prepend(b));
        Assert.Equal(Math.ScaleB(1, -183), fit.EstimateLinearCombination([0, 1]));
    }

    [Theory]
    [InlineData(-60)]
    [InlineData(-400)]
    public void ATinyDesignEntryGivesAnAccurateCoefficientFarBelowTheOthers(int exponent)
    {
        // The first row gives 1 / 3, which no double holds. The second coefficient is that times minus the tiny entry.
        var design = new ReadOnlyTensorSpan<double>(
            [3 * Math.ScaleB(1, 1021), 0, 0, Math.ScaleB(1, exponent), 1, 0, 0, 0, 1], [3, 3]);
        var fit = LeastSquares.Solve(design, new[] { Math.ScaleB(1, 1021), 0, 5 });
        Assert.Equal<double[]>([1.0 / 3, -Math.ScaleB(1.0 / 3, exponent), 5], fit.Coefficients.ToArray());
    }

    [Fact]
    public void ASplitResponseKeepsEveryFittedValueOfAColumnThatSpansTheDoubleRange()
    {
        // The first row alone decides the coefficient, 2¹⁴⁷ / 2⁹⁴⁹. The second entry fits the scale of the column, but its
        // product with the scaled coefficient would not.
        double[] x = [Math.ScaleB(1, 949), Math.ScaleB(1, -73), Math.ScaleB(1, -200)];
        var fit = LeastSquares.Solve(new ReadOnlyTensorSpan<double>(x, [3, 1]), new[] { Math.ScaleB(1, 147), 0, Math.ScaleB(1, -830) });
        Assert.Equal(Math.ScaleB(1, -802), fit.Coefficients[0]);
        Assert.Equal<double[]>([Math.ScaleB(1, 147), Math.ScaleB(1, -875), Math.ScaleB(1, -1002)], fit.FittedValues.ToArray());
    }

    [Fact]
    public void ASubnormalDesignEntryKeepsItsDigitsInAColumnBelowOne()
    {
        // The scale of the column makes the second entry larger, but it is still subnormal. So is its product with the weight.
        var design = new ReadOnlyTensorSpan<double>([3 * Math.ScaleB(1, -9), Math.ScaleB(1, -1053)], [2, 1]);
        var fit = LeastSquares.Solve(design, new[] { Math.ScaleB(1, 900), 0 });
        Assert.Equal<double[]>([Math.ScaleB(1.0 / 3, 909)], fit.Coefficients.ToArray());
        Assert.Equal<double[]>([Math.ScaleB(1, 900), Math.ScaleB(1.0 / 3, -144)], fit.FittedValues.ToArray());
    }

    [Fact]
    public void ATinyDesignEntryCountsWhenTheOtherRowHidesWhatIsLeftToSolve()
    {
        // Two rows and two columns fit exactly. The second coefficient is about 2²⁸⁵ / (3 × 2⁹³⁶). The first must then make up for
        // its product with the tiny entry, and that is far below the rounding of the second row.
        var design = new ReadOnlyTensorSpan<double>(
            [Math.ScaleB(1, 942), Math.ScaleB(1, -123), Math.ScaleB(1, 942), 3 * Math.ScaleB(1, 936)], [2, 2]);
        double[] y = [Math.ScaleB(1.5, -711), Math.ScaleB(1, 285)];
        var fit = LeastSquares.Solve(design, y);
        Assert.Equal<double[]>([0, Math.ScaleB(1.0 / 3, -651)], fit.Coefficients.ToArray());
        Assert.Equal<double[]>(y, fit.FittedValues.ToArray());
    }

    [Fact]
    public void RidgeKeepsEntriesFarBelowThePenaltyAndPenaltiesFarBelowTheEntries()
    {
        // For one row, the slope is x y / (x² + r²) for the root r of the penalty.
        var x = Math.ScaleB(1, -20);
        var root = Math.ScaleB(1, 1012);
        var y = Math.ScaleB(1, 1023);
        var fit = LeastSquares.CreateRidge(new ReadOnlyTensorSpan<double>([x], [1, 1]), includeIntercept: false, [root])
            .Solve<double>([y]);
        Assert.Equal(Math.ScaleB(1, -1021), fit.Coefficients[0]);
        Assert.Equal<double[]>([Math.ScaleB(1, -1041), Math.ScaleB(1, -9)], fit.FittedValues.ToArray());

        (x, root) = (Math.ScaleB(1, 1000), Math.ScaleB(1, -100));
        fit = LeastSquares.CreateRidge(new ReadOnlyTensorSpan<double>([x], [1, 1]), includeIntercept: false, [root])
            .Solve<double>([x]);
        Assert.Equal(1, fit.Coefficients[0]);
        Assert.Equal<double[]>([0, -root], fit.Residuals.ToArray());
    }

    [Fact]
    public void ATinyDesignEntryDoesNotMakeDependentColumnsIndependent()
    {
        var large = Math.ScaleB(1, 1023);
        Assert.Throws<InvalidOperationException>(() => LeastSquares.Create(
            new ReadOnlyTensorSpan<double>([large, large, double.Epsilon, 0], [2, 2])));
    }

    [Fact]
    public void MixedResponseScalesPreserveRegressionInferenceWhenNormsOverflow()
    {
        var large = Math.ScaleB(1.5, 1023);
        var design = new ReadOnlyTensorSpan<double>([1, 0, 0, 0], [4, 1]);
        var fit = MultipleLinearRegression.Fit(design,
            new[] { large, large, large, double.Epsilon }, includeIntercept: false);
        Assert.Equal(double.PositiveInfinity, fit.ResidualNorm);
        Assert.Equal(1.0 / 3, fit.RSquared, 1e-14);
        Assert.Equal(1.5, fit.FStatistic, 1e-14);
        Assert.Equal(Math.Sqrt(2.0 / 3), fit.ResidualStandardDeviation / large, 1e-14);
        Assert.Equal(Math.Sqrt(2.0 / 3), fit.StandardErrors[0] / large, 1e-14);
        Assert.Equal(Math.Sqrt(1.5), fit.GetCoefficientTest(0).Statistic, 1e-14);
    }

    [Fact]
    public void SplitWeightsStayScaledUntilTheColumnScaleIsRemoved()
    {
        var b = Math.ScaleB(1, 1023);
        var large = 1.5 * b;
        var design = new ReadOnlyTensorSpan<double>([b, b, b, 0, 0, 0], [3, 2]);
        double[] response = [-large, large, double.Epsilon];
        var ls = LeastSquares.Solve(design, response);
        Assert.Equal<double[]>([1.5, -3], ls.Coefficients.ToArray());
        Assert.Equal<double[]>([-large, large, 0], ls.FittedValues.ToArray());
        Assert.Equal(double.Epsilon, ls.ResidualNorm);
        var fit = MultipleLinearRegression.Fit(design, response, includeIntercept: false);
        Assert.Equal(-large, fit.Predict([b, b]));
        Assert.Equal(-3, fit.Predict([0, 1]));
    }

    [Fact]
    public void SubnormalResidualStillGivesNormalCoefficientUncertainty()
    {
        const double e = double.Epsilon;
        var design = new ReadOnlyTensorSpan<double>([1, 0, 0, e, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0], [7, 2]);
        double[] y = [Math.ScaleB(1, 1023), e, e, 0, 0, 0, 0];
        var fit = MultipleLinearRegression.Fit(design, y, includeIntercept: false);
        Assert.Equal(e, fit.Predict([0, e]));
        Assert.Equal(1, fit.Predict([0, 1]));
        Assert.Equal<double[]>([y[0], e, 0, 0, 0, 0, 0], fit.FittedValues.ToArray());
        Assert.Equal(1 / Math.Sqrt(5), fit.StandardErrors[1], 1e-15);
        Assert.Equal(0.2, fit.Covariance[3], 1e-15);
        Assert.Equal(Math.Sqrt(5), fit.GetCoefficientTest(1).Statistic, 1e-14);
    }

    [Fact]
    public void PredictionCombinesOriginAndOffsetBeforeRestoringUnits()
    {
        var h = Math.ScaleB(1, 1023);
        var design = new ReadOnlyTensorSpan<int>([0, 1, 2], [3, 1]);
        var fit = MultipleLinearRegression.Fit(design, new[] { h, 1.25 * h, 1.5 * h });
        Assert.Equal(-1.5 * h, fit.Predict([-10]));
    }

    [Fact]
    public void TrainingPredictionCanHaveAnOffsetOutsideTheDoubleRange()
    {
        var h = Math.ScaleB(1, 1023);
        var x = new double[513];
        var y = new double[513];
        for (var i = 0; i < 512; i++)
        {
            x[i] = i % 2 == 0 ? -1 : 1;
            y[i] = 1.25 + x[i] / 4;
        }

        x[^1] = -22;
        y[^1] = 1.25;
        var design = new ReadOnlyTensorSpan<double>(x, [x.Length, 1]);
        var reference = MultipleLinearRegression.Fit(design, y);
        var scaled = MultipleLinearRegression.Fit(design, y.Select(v => h * v).ToArray());
        Assert.True(double.IsFinite(scaled.FittedValues[^1]));
        Assert.Equal(reference.FittedValues[^1], scaled.FittedValues[^1] / h, 1e-14);
        Assert.Equal(scaled.FittedValues[^1], scaled.Predict([-22]));
    }

    [Fact]
    public void LargeEstimateDoesNotOverflowTheCoefficientTest()
    {
        var large = Math.ScaleB(1.5, 1023);
        const double e = double.Epsilon;
        var design = new ReadOnlyTensorSpan<int>([1, 1, 1, 0, 0, 0, 0], [7, 1]);
        double[] y = [large, large, large, large, e, e, e];
        var fit = MultipleLinearRegression.Fit(design, y, includeIntercept: false);
        var test = fit.GetCoefficientTest(0);
        Assert.Equal(Math.Sqrt(18), test.Statistic, 1e-14);
        Assert.Equal(fit.FProbability, test.PValue, 1e-15);
        Assert.True(test.PValue > 0);
    }

    [Fact]
    public void CenteringLargeResponsesPreservesTheExplainedFraction()
    {
        var m = Math.ScaleB(1.5, 1023);
        var design = new ReadOnlyTensorSpan<int>([0, 1, 2, 3, 4], [5, 1]);
        var fit = MultipleLinearRegression.Fit(design, new[] { -m, m, m, m, double.Epsilon });
        Assert.Equal(0.125, fit.RSquared, 1e-14);
        Assert.Equal(-1.0 / 6, fit.AdjustedRSquared, 1e-14);
        Assert.Equal(3.0 / 7, fit.FStatistic, 1e-14);
    }

    [Theory]
    [InlineData(-1000)]
    [InlineData(-1020)]
    public void PredictionRetainsProductsThatUnderflowInTrainingUnits(int exponent)
    {
        var a = Math.ScaleB(1, 1000);
        var b = Math.ScaleB(4.0 / 3, 940);
        var design = new ReadOnlyTensorSpan<int>([1, 0, 0, 1, 1, 1, 2, 1], [4, 2]);
        var fit = MultipleLinearRegression.Fit(design, new[] { a, b, a + b, 2 * a + b }, includeIntercept: false);
        var value = Math.ScaleB(1, exponent);
        Assert.NotEqual(0, fit.Slopes[1]);
        Assert.Equal(fit.Slopes[1] * value, fit.Predict([0, value]));
    }

    [Fact]
    public void FittedZeroIsPositive()
    {
        var line = new ReadOnlyTensorSpan<double>([0, 1, 2, 3], [4, 1]);
        double[] response = [0, 2, 4, 6];
        Assert.False(double.IsNegative(LeastSquares.Solve(line, response).FittedValues[0]));
        Assert.False(double.IsNegative(LeastSquares.SolveMinimumNorm(line, response).FittedValues[0]));
        foreach (var value in MultipleLinearRegression.Fit(line, new double[4]).FittedValues)
        {
            Assert.False(double.IsNegative(value));
        }
    }

    [Fact]
    public void ChecksTheResponseLengthBeforeCopyingABroadcastVector()
    {
        double[] column = [1, 2, 3];
        var solver = LeastSquares.Create(Design());
        Assert.Throws<NumericsArgumentException>("response", () => solver.Solve(Response()));
        Assert.Throws<NumericsArgumentException>("response", () => LeastSquares.Solve(Design(), Response()));
        Assert.Throws<NumericsArgumentException>("response", () => LeastSquares.SolveMinimumNorm(Design(), Response()));
        Assert.Throws<NumericsArgumentException>("response", () => MultipleLinearRegression.Fit(Design(), Response()));
        Assert.Throws<NumericsArgumentException>("response",
            () => MultipleLinearRegression.FitPredictor(Design(), Response()));

        ReadOnlyTensorSpan<double> Design() => new(column, [3, 1]);

        // A zero stride repeats one value. A copy would exceed the array limit.
        ReadOnlyTensorSpan<double> Response() => new(column, [int.MaxValue], [0]);
    }

    [Fact]
    public void ChecksTheResponseLengthBeforeTheRank()
    {
        double[] dependent = [1, 1, 1, 1, 1, 1];
        double[] response = [1, 2];
        AssertResponse(() => LeastSquares.Solve(new ReadOnlyTensorSpan<double>(dependent, [3, 2]), response));
        AssertResponse(() => MultipleLinearRegression.Fit(new ReadOnlyTensorSpan<double>(dependent, [3, 2]), response));
        AssertResponse(
            () => MultipleLinearRegression.FitPredictor(new ReadOnlyTensorSpan<double>(dependent, [3, 2]), response));

        static void AssertResponse(Func<object> fit)
            => Assert.Equal("response", Assert.Throws<NumericsArgumentException>(fit).ParamName);
    }

    [Fact]
    public void DesignOfAnyLayoutAndTypeGivesTheSameFit()
    {
        int[] byRow = [3, 1, 4, 1, 5, 9, 2, 6, 5, 3, 5, 8];
        int[] byColumn = [3, 1, 2, 3, 1, 5, 6, 5, 4, 9, 5, 8];
        var padded = new double[4 * 5];
        for (var i = 0; i < 12; i++)
        {
            padded[i / 3 * 5 + i % 3] = byRow[i];
        }

        double[] response = [1, 2, 2, 5];
        var expected = LeastSquares.Solve(new ReadOnlyTensorSpan<int>(byRow, [4, 3]), response).Coefficients.ToArray();
        var shortest = LeastSquares.SolveMinimumNorm(new ReadOnlyTensorSpan<int>(byRow, [4, 3]), response)
            .Coefficients.ToArray();

        var transposed = new ReadOnlyTensorSpan<int>(byColumn, [4, 3], [1, 4]);
        var strided = new ReadOnlyTensorSpan<double>(padded, [4, 3], [5, 1]);
        Assert.Equal(expected, LeastSquares.Solve(transposed, response).Coefficients.ToArray());
        Assert.Equal(expected, LeastSquares.Solve(strided, response).Coefficients.ToArray());
        Assert.Equal(shortest, LeastSquares.SolveMinimumNorm(transposed, response).Coefficients.ToArray());
        Assert.Equal(shortest, LeastSquares.SolveMinimumNorm(strided, response).Coefficients.ToArray());
    }

    [Fact]
    public void RejectsInvalidDesignsUsingThePublicParameterName()
    {
        Assert.Throws<NumericsArgumentException>("design", () => LeastSquares.Create(
            new ReadOnlyTensorSpan<double>([1, double.NaN], [2, 1])));
        Assert.Throws<NumericsArgumentException>("predictors", () => MultipleLinearRegression.Fit(
            new ReadOnlyTensorSpan<int>([1, 2]), new[] { 3, 4 }));
        Assert.Throws<NumericsArgumentException>("design", () => LeastSquares.SolveMinimumNorm(
            new ReadOnlyTensorSpan<int>([1, 2]), new[] { 3, 4 }));
        Assert.Throws<NumericsArgumentException>("design", () => LeastSquares.SolveMinimumNorm(
            new ReadOnlyTensorSpan<int>(Array.Empty<int>(), [0, 2]), Array.Empty<int>()));
        Assert.Throws<NumericsArgumentException>("design", () => LeastSquares.SolveMinimumNorm(
            new ReadOnlyTensorSpan<double>([1, double.NaN], [2, 1]), new[] { 3, 4 }));
    }

    [Fact]
    public void RejectsInvalidPredictionAndInferenceRequests()
    {
        var fit = MultipleLinearRegression.Fit(new ReadOnlyTensorSpan<int>([1, 2, 3], [3, 1]), new[] { 1, 2, 4 });
        Assert.Throws<NumericsArgumentException>("predictors", () => fit.Predict([]));
        Assert.Throws<NumericsArgumentException>("predictors", () => fit.Predict([double.NaN]));
        Assert.Throws<NumericsArgumentException>("weights", () => fit.EstimateLinearCombination([1]));
        Assert.Throws<NumericsArgumentException>("weights", () => fit.EstimateLinearCombination([double.NaN, 1]));
        Assert.Throws<NumericsArgumentException>("weights", () => fit.EstimateLinearCombination([1, double.NaN]));
        Assert.Throws<ArgumentOutOfRangeException>("index", () => fit.GetCoefficientTest(-1));
        Assert.Throws<ArgumentOutOfRangeException>("index", () => fit.GetCoefficientTest(fit.Rank));
        Assert.Throws<ArgumentOutOfRangeException>(() => fit.GetCoefficientTest(0).GetConfidenceInterval(1));
    }
}
