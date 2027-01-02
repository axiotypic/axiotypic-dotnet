// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;
using Axiotypic.Numerics.Optimization;
using Axiotypic.Statistics.GaussianProcesses;
using static Axiotypic.MachineLearning.GaussianProcesses.DenseSystem;
using static Axiotypic.Statistics.GaussianProcesses.GaussianProcessKernel;

namespace Axiotypic.MachineLearning.GaussianProcesses;

public sealed class EstimatedLengthScaleTests
{
    // Ten sites in the plane. The responses vary smoothly over a distance of one or two.
    private static readonly double[] s_x =
        [0, 0.2, 0.7, 1.9, 1.1, 0.4, 1.8, 2.6, 2.3, 1.2, 2.9, 0.1, 3.4, 2.2, 0.3, 3.1, 1.5, 3.3, 3.8, 0.9];
    private static readonly double[] s_y = [0.4, 1.3, 1.1, 0.6, 0.2, 0.5, -0.9, -0.3, 1, -1.2];
    private static readonly double[] s_queries = [0, 0.2, 1.4, 1.4, 6, -2];
    private static readonly double[] s_grid = [0, 1, 2, 3, 4, 5, 6, 7];
    private const double Noise = 0.05;

    // For rows at −0.001, 0 and 0.001, these responses make the two halves of the slope at length scale 1 almost cancel.
    private static readonly double[] s_canceling = [8.659103128814129e-7, 0, 8.659103128814129e-7];

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    // Both kernels have the covariance ½ between the two rows, so A = [1.5, 0.5; 0.5, 1.5]. Its inverse has −¼ off the
    // diagonal, and α = A⁻¹y = [1, −1]. The derivative (α₀α₁ + ¼) D is −¾ D. Here D = (d/ℓ)² ½ = ln 2 for the squared
    // exponential kernel, and D = (d/ℓ) ½ = ½ ln 2 for the exponential one.
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void SlopeAtTwoPointsMatchesTheExactValue(bool squared)
    {
        var start = squared ? 1 / Math.Sqrt(2 * Math.Log(2)) : 1 / Math.Log(2);
        var estimate = Slope(Create(squared, 1, start), 0.5, null, Rows(1, 0, 1), [1, -1]);
        Assert.Equal(0.75 * Math.Log(2) * (squared ? 1 : 0.5), estimate, 1e-14);
    }

    // Without noise these covariances are close to singular, and the terms of the slope cancel. With the first, a slope
    // from the rounded factor is 7e-10. The expected values come from mpmath 1.4 with 80 digits, as the sum
    // ½(αᵀDα − tr(A⁻¹D)). A central difference of the log density with 80 digits agrees. The refined factorization keeps
    // about 106 bits, so little more than the rounding of the result remains.
    [Theory]
    [InlineData(0, 0.00079382058161463034)]
    [InlineData(1, 23821038.640902354)]
    [InlineData(2, 0.059697816647842190)]
    [InlineData(3, 2268521.4569661426)]
    [InlineData(4, 22376793.863948919)]
    [InlineData(5, 6.9540366861190267207)]
    [InlineData(6, 4049677.1858201430429)]
    public void SlopeOfANearlySingularFitMatchesEightyDigits(int example, double expected)
    {
        var plane = Rows(2, 0, 0, 0.25, 0, 0, 0.25, 0.25, 0.25, 0.5, 0.125, 0.125, 0.5);
        double[] heights = [0.5, 0.25, 0.75, 0.5, 0.125, 1];
        var trend = LinearTrend.Independent([0.5, 0, -0.3], [2, 0.4, 0]);
        var actual = example switch
        {
            0 => Slope(Create(true, 1, 1), 0, null, Rows(1, -0.001, 0, 0.001), s_canceling),
            1 => Slope(Create(true, 1, 8), 0, null, Rows(1, s_grid[..7]), [.. s_grid[..7].Select(Math.Sin)]),
            2 => Slope(Create(false, 1, 2), 0, null, Rows(1, 0, 1e-9, 1, 2), [0.5, 0.5, -0.25, 1]),
            3 => Slope(Create(true, 1.5, 32), 0, trend, plane, heights),
            4 => Slope(Create(false, 1.5, 1e8), 0, trend, plane, heights),
            5 => Slope(Create(Matern32, 1, 2), 0, null, Rows(1, 0, 1e-6, 1, 2), [0.5, 0.5, -0.25, 1]),
            _ => Slope(Create(Matern52, 1.5, 64), 0, trend, plane, heights),
        };
        Assert.Equal(1, actual / expected, 1e-13);
    }

    // The log likelihood is only about 3e-8 higher at the peak than at the start, but the slope at the start is well above
    // the tolerance. mpmath 1.4 gave the peak with 80 digits. The second derivative there is −12, so a slope of 1e-6 puts
    // the result within 1e-7.
    [Fact]
    public void SearchLeavesAStartWhereRoundingCouldHideTheSlope()
    {
        var estimate = GaussianProcessRegressors.EstimatedLengthScale(Create(true, 1, 1), 0)
            .Fit(Rows(1, -0.001, 0, 0.001), s_canceling, cancellationToken: Token).LengthScaleEstimate!;
        Assert.True(estimate.Converged);
        Assert.True(estimate.Iterations > 0);
        Assert.Equal(1.0000661627401391, estimate.LengthScale, 1e-7);
        Assert.True(estimate.LogMarginalLikelihood > estimate.InitialLogMarginalLikelihood);
    }

    // Dividing every variance by a constant and every response by its square root leaves the slope as it was. The entries
    // of the inverse covariance then exceed the range of a double. The first scale makes the covariance subnormal. With the
    // second, every pivot of the covariance is normal but one entry of its inverse is not finite.
    [Fact]
    public void SlopeDoesNotDependOnTheScaleOfSmallResponses()
    {
        const double tiny = 1e-309;
        var root = Math.Sqrt(tiny);
        var pair = Rows(1, 0, 1);
        Assert.Equal(1, Slope(Create(true, tiny, 1), 0.1 * tiny, null, pair, [root, -root]) / 2.0539141207560134, 1e-13);
        var estimate = GaussianProcessRegressors.EstimatedLengthScale(Create(true, tiny, 1), 0.1 * tiny)
            .Fit(pair, [root, -root], cancellationToken: Token).LengthScaleEstimate!;
        var ordinary = GaussianProcessRegressors.EstimatedLengthScale(Create(true, 1, 1), 0.1)
            .Fit(pair, [1, -1], cancellationToken: Token).LengthScaleEstimate!;
        Assert.True(estimate.Converged);
        Assert.Equal(1, estimate.LengthScale / ordinary.LengthScale, 1e-6);

        // mpmath 1.4 gave this slope for a variance of 2, with 80 digits.
        var five = Rows(2, 3.5, 5.75, 3.75, 6, 3.5, 5.25, 3.5, 3.25, 3.25, 6);
        double[] y = [1, 0.5, -0.25, 0.75, 0.5];
        var small = y.Select(value => Math.ScaleB(value, -507)).ToArray();
        Assert.Equal(1, Slope(Create(true, Math.ScaleB(2, -1014), 2), 0, null, five, small) / 3270.9506038288092, 1e-9);
    }

    // Each covariance here is tiny next to the variance, but large responses make up for it. mpmath 1.4 gave the slopes with
    // 900 digits. Each slope exceeds the default tolerance, so reporting zero would end the search too soon.
    [Theory]
    [InlineData(SquaredExponential, 6.5, 31085.339081979355513)]
    [InlineData(Exponential, 45, 1.4163176088175089502e-6)]
    [InlineData(Matern32, 26, 6.1736921054098123363e-5)]
    [InlineData(Matern52, 20, 0.0012676169204777054947)]
    public void SlopeSurvivesACovarianceThatRoundsToZero(GaussianProcessKernel family, double distance, double expected)
    {
        // The second fit has the units of the first multiplied by 2^-511. Its covariance leaves the normal range.
        var x = Rows(1, 0, distance);
        foreach (var power in new[] { 0, -511 })
        {
            var response = Math.ScaleB(1, 20 + power);
            var slope = Slope(Create(family, Math.ScaleB(1, 2 * power), 1), 0, null, x, [response, response]);
            Assert.Equal(1, slope / expected, 1e-12);
        }
    }

    // With a zero second response, the second weight comes entirely from the tiny covariance. Changing the units
    // of the responses can make that covariance subnormal or zero, even with normal pivots.
    [Theory]
    [InlineData(0)]
    [InlineData(-505)]
    [InlineData(-511)]
    public void SlopeKeepsAWeightFromATinyCovariance(int power)
    {
        var kernel = Kernels.Matern52(Math.ScaleB(1, 2 * power), 1);
        var slope = Slope(kernel, 0, null, Rows(1, 0, 20), [Math.ScaleB(1, 55 + power), 0]);
        var expected = TwoSiteSlope(20, Math.ScaleB(1, 55), 0, 0, 1);
        Assert.Equal(1, slope / expected, 1e-12);
    }

    // The contrast of repeated measurements is independent of the length scale. It can make the two weights
    // enormous and opposite, hiding their sum. Test both the ordinary and the refined factorization.
    [Theory]
    [InlineData(0.5, 38, 110)]
    [InlineData(0.5, 75, 225)]
    [InlineData(1e-10, 75, 225)]
    [InlineData(1e-12, 75, 225)]
    public void SlopeIgnoresTheDifferenceBetweenRepeatedMeasurements(double noise, double distance, int power)
    {
        var z = Math.ScaleB(1, power);
        var kernel = Kernels.Matern52(1, 1);
        var expected = TwoSiteSlope(distance, z, 0, noise, 2);
        var x = Rows(1, 0, distance, distance);
        Assert.Equal(1, Slope(kernel, noise, null, x, [z, 0, 0]) / expected, 1e-12);
        Assert.Equal(1, Slope(kernel, noise, null, x, [z, z, -z]) / expected, 1e-12);
    }

    [Fact]
    public void SlopeUsesTheMeanOfAllRepeatsButTheLikelihoodKeepsTheirDifferences()
    {
        // The three copies of (75, 1) have mean 1. A sum in input order loses the 3.
        const double noise = 1e-10;
        var z = Math.ScaleB(1, 225);
        var x = Rows(2, 75, 1, 75, 1, 0, 1, 75, 1);
        double[] y = [z, 3, z, -z];
        var kernel = Kernels.Matern52(1, 1);
        var model = GaussianProcessRegressors.EstimatedLengthScale(kernel, noise,
            options: new LbfgsOptions { MaxEvaluations = 1 })
            .Fit(x, y, cancellationToken: Token);
        Assert.Equal(1, model.LengthScaleEstimate!.GradientNorm / TwoSiteSlope(75, z, 1, noise, 3), 1e-12);
        Assert.Equal(Exact(kernel, noise).Fit(x, y, cancellationToken: Token).LogMarginalLikelihood,
            model.LogMarginalLikelihood);
    }

    [Theory]
    [InlineData(-30, -76)]
    [InlineData(0, -62)]
    public void SlopeKeepsThePartOfARepeatedMeanBetweenTwoDoubles(int noisePower, int distancePower)
    {
        var noise = Math.ScaleB(1, noisePower);
        var d = Math.ScaleB(1, distancePower);
        var z = Math.ScaleB(1, 50);
        var slope = Slope(Kernels.Exponential(1, 1), noise, null, Rows(1, 0, d, d),
            [(1 + noise) * z, z, Math.BitIncrement(z)]);

        // The second site has mean z + 1/8 and noise variance noise/2. Eliminate the first site, writing
        // 1 - exp(-d) as d (relative error below 2^-62). Allow 1e-12 for the products and divisions.
        var determinant = noise * (1.5 + noise / 2) + 2 * d;
        var second = (1 + noise) * (0.125 + z * d) / determinant;
        var first = z - second / (1 + noise);
        Assert.Equal(d * (first * second + 1 / determinant), slope, 1e-12);
    }

    [Fact]
    public void SlopeKeepsAnExponentialDistanceWhoseSquareRoundsToZero()
    {
        // The two sites have noisy variances 2 and 1.5. Their covariance is 1 to more than 800 bits.
        // The weights are 3z/4 and -z/2. The derivative is d to the same accuracy, and d z² = 1.
        var d = Math.ScaleB(1, -900);
        var z = Math.ScaleB(1, 450);
        var slope = Slope(Kernels.Exponential(1, 1), 1, null, Rows(1, 0, d, d), [z, z, -z]);
        Assert.Equal(0.375, slope, 1e-14);
    }

    // Invert the 2 × 2 covariance of the first response and the mean at the second site by hand. Averaging
    // divides only the noise variance by the number of repeats. The Matérn 5/2 variance and length scale are 1.
    // The slope contains up to two exponentials with t < 170, so allow 1e-12 for rounding t and the products.
    private static double TwoSiteSlope(double distance, double first, double mean, double noise, int repeats)
    {
        var t = Math.Sqrt(5) * distance;
        var covariance = (1 + t + t * t / 3) * Math.Exp(-t);
        var derivative = t * t * (1 + t) / 3 * Math.Exp(-t);
        var a = 1 + noise;
        var b = 1 + noise / repeats;
        var determinant = a * b - covariance * covariance;
        var left = (b * first - covariance * mean) / determinant;
        var right = (a * mean - covariance * first) / determinant;
        return Math.Abs(derivative * (left * right + covariance / determinant));
    }

    [Theory]
    [InlineData(SquaredExponential, 20, 9.3274441370202466955e-19)]
    [InlineData(Exponential, 170, 4.2362935239363901478e-6)]
    [InlineData(Matern32, 95, 0.15785459979107053846)]
    [InlineData(Matern52, 75, 0.39111074322841426788)]
    public void SlopeOfANearlySingularFitCountsDistantRowsWithLargeResponses(GaussianProcessKernel family,
        double distance, double expected)
    {
        // The repeated row and the small noise need the refined factorization.
        var response = Math.ScaleB(1, 110);
        var slope = Slope(Create(family, 1, 1), 1e-10, null, Rows(1, 0, distance, distance),
            [response, response, response]);
        Assert.Equal(1, slope / expected, 1e-12);
    }

    // The largest responses whose likelihood fits can lift even a correlation below the range of a double.
    [Theory]
    [InlineData(SquaredExponential, 38.7, 1.0157017634222338775e-15)]
    [InlineData(Exponential, 746, 8.7026377229839382597e-15)]
    [InlineData(Matern32, 435, 3.881041806558931602e-15)]
    [InlineData(Matern52, 338, 9.4059605291156861694e-14)]
    public void SlopeCountsACorrelationBelowTheRangeOfADouble(GaussianProcessKernel family, double distance,
        double expected)
    {
        var response = Math.ScaleB(1, 510);
        var slope = Slope(Create(family, 1, 1), 0, null, Rows(1, 0, distance), [response, response]);
        Assert.Equal(1, slope / expected, 1e-12);
    }

    // The terms of the slope exceed the range of a double and cancel. mpmath 1.4 gave the sum with 80 digits. Responses
    // twice as large, and twice again, have a finite likelihood but no finite slope. The fit then keeps the start.
    [Fact]
    public void SlopeOfLargeResponsesIsFiniteWhereverItFits()
    {
        var x = Rows(1, 0, 1, 2);
        var kernel = Create(true, 1, 4);
        Assert.Equal(1, Slope(kernel, 0, null, x, [0, Math.ScaleB(1, 506), 0]) / 4.4942325515087267e307, 1e-9);

        double[] larger = [0, Math.ScaleB(1.5, 507), 0];
        var model = GaussianProcessRegressors.EstimatedLengthScale(kernel, 0).Fit(x, larger, cancellationToken: Token);
        Assert.Equal(Exact(kernel, 0).Fit(x, larger, cancellationToken: Token).LogMarginalLikelihood,
            model.LogMarginalLikelihood);
        var estimate = model.LengthScaleEstimate!;
        Assert.Equal(SolverStatus.NonFiniteValue, estimate.Status);
        Assert.Equal(double.PositiveInfinity, estimate.GradientNorm);
        Assert.Equal(1, estimate.Factorizations);
    }

    // The slope of the log marginal likelihood in log(ℓ), against a central difference of two fixed fits with a step of
    // 1e-4 and no jitter. The error of the difference is about the third derivative times 2e-9, and rounding adds about
    // 1e-10. The tolerance allows a third derivative of several hundred. Every slope is more than 10,000 times larger.
    [Theory]
    [InlineData(SquaredExponential, 1, false)]
    [InlineData(SquaredExponential, 2, false)]
    [InlineData(SquaredExponential, 2, true)]
    [InlineData(Exponential, 1, false)]
    [InlineData(Exponential, 2, false)]
    [InlineData(Exponential, 2, true)]
    [InlineData(Matern32, 1, false)]
    [InlineData(Matern32, 2, false)]
    [InlineData(Matern32, 2, true)]
    [InlineData(Matern52, 1, false)]
    [InlineData(Matern52, 2, false)]
    [InlineData(Matern52, 2, true)]
    public void SlopeMatchesCentralDifferencesOfFixedFits(GaussianProcessKernel family, int columns, bool withTrend)
    {
        const double step = 1e-4;
        const double tolerance = 1e-6;
        var x = columns == 1 ? Rows(1, [.. s_x.Where((_, i) => i % 2 == 0)]) : Rows(2, s_x);
        var trend = withTrend ? LinearTrend.Independent([0.5, 0, -0.3], [2, 0.4, 0]) : null;
        foreach (var length in new[] { 0.5, 3 })
        {
            var actual = Slope(Create(family, 1.4, length), Noise, trend, x, s_y);
            var expected = (Fixed(step) - Fixed(-step)) / (2 * step);
            Assert.True(Math.Abs(expected) > 0.01, $"The slope {expected} at {length} is too small to test.");
            Assert.Equal(Math.Abs(expected), actual, tolerance);

            double Fixed(double offset) =>
                Exact(Create(family, 1.4, length * Math.Exp(offset)), Noise, trend).Fit(x, s_y, cancellationToken: Token)
                    .LogMarginalLikelihood;
        }
    }

    // The reference builds the covariance and its determinant with no code from the library, then narrows an interval
    // around the highest of 200 points by golden section. The curve is flat at its peak, so rounding in the likelihood,
    // about 1e-14, limits the reference to about 1e-7 in log(ℓ). The slope tolerance of 1e-6 moves our peak by less.
    // From a start of 6, the second trial is at 0.005, where rows are independent and the slope is exactly zero.
    [Theory]
    [InlineData(SquaredExponential, 0.4)]
    [InlineData(SquaredExponential, 1)]
    [InlineData(SquaredExponential, 6)]
    [InlineData(Exponential, 0.4)]
    [InlineData(Exponential, 1)]
    [InlineData(Exponential, 20)]
    [InlineData(Matern32, 0.4)]
    [InlineData(Matern32, 1)]
    [InlineData(Matern32, 10)]
    [InlineData(Matern52, 0.4)]
    [InlineData(Matern52, 1)]
    [InlineData(Matern52, 10)]
    public void SearchReachesTheMaximumOfADirectSearch(GaussianProcessKernel family, double start)
    {
        var low = Math.Log(0.1);
        var step = Math.Log(1000) / 199;
        var best = Enumerable.Range(0, 200).MaxBy(i => Likelihood(low + i * step));
        Assert.InRange(best, 1, 198);
        var (left, right) = (low + (best - 1) * step, low + (best + 1) * step);
        var ratio = (Math.Sqrt(5) - 1) / 2;
        while (right - left > 1e-9)
        {
            var (a, b) = (right - ratio * (right - left), left + ratio * (right - left));
            (left, right) = Likelihood(a) > Likelihood(b) ? (left, b) : (a, right);
        }

        var peak = 0.5 * (left + right);
        var estimate = Estimate(Create(family, 1.4, start)).Fit(Rows(2, s_x), s_y, cancellationToken: Token)
            .LengthScaleEstimate!;
        Assert.True(estimate.Converged);
        Assert.Equal(SolverStatus.Converged, estimate.Status);
        Assert.Equal(start, estimate.InitialLengthScale);
        Assert.Equal(Likelihood(Math.Log(start)), estimate.InitialLogMarginalLikelihood, 1e-10);
        Assert.Equal(Likelihood(peak), estimate.LogMarginalLikelihood, 1e-10);
        Assert.Equal(peak, Math.Log(estimate.LengthScale), 1e-6);
        Assert.InRange(estimate.GradientNorm, 0, 1e-6);
        Assert.InRange(estimate.Iterations, 1, estimate.Factorizations - 1);

        double Likelihood(double logLength)
        {
            var length = Math.Exp(logLength);
            var matrix = Matrix(s_y.Length, s_y.Length, (i, j) =>
            {
                var distance = Math.Sqrt(Math.Pow(s_x[2 * i] - s_x[2 * j], 2) + Math.Pow(s_x[2 * i + 1] - s_x[2 * j + 1], 2));
                var ratio = distance / length;
                var (root3, root5) = (Math.Sqrt(3) * ratio, Math.Sqrt(5) * ratio);
                var correlation = family switch
                {
                    SquaredExponential => Math.Exp(-0.5 * ratio * ratio),
                    Exponential => Math.Exp(-ratio),
                    Matern32 => (1 + root3) * Math.Exp(-root3),
                    _ => (1 + root5 + root5 * root5 / 3) * Math.Exp(-root5),
                };
                return 1.4 * correlation + (i == j ? Noise : 0);
            });
            var (weights, logDeterminant) = Eliminate(matrix, s_y);
            return -0.5 * (Dot(s_y, weights) + logDeterminant + s_y.Length * Math.Log(2 * Math.PI));
        }
    }

    // The last limit stops the search inside its first step, so the fit has to go back to the start.
    [Theory]
    [InlineData(SquaredExponential, false, 10000)]
    [InlineData(Exponential, false, 10000)]
    [InlineData(Matern32, false, 10000)]
    [InlineData(Matern52, false, 10000)]
    [InlineData(SquaredExponential, true, 10000)]
    [InlineData(SquaredExponential, false, 2)]
    public void FittedModelHasTheBitsOfAFixedFit(GaussianProcessKernel family, bool withTrend, int evaluations)
    {
        var trend = withTrend ? LinearTrend.Independent([0.5, 0, -0.3], [2, 0.4, 0]) : null;
        var x = Rows(2, s_x);
        var queries = Rows(2, s_queries);
        var options = new LbfgsOptions { MaxEvaluations = evaluations };
        var model = GaussianProcessRegressors.EstimatedLengthScale(Create(family, 1.4, 0.4), Noise, trend, options)
            .Fit(x, s_y, cancellationToken: Token);
        var estimate = model.LengthScaleEstimate!;
        Assert.Equal(evaluations > 2, estimate.Converged);
        var expected = Exact(Create(family, 1.4, estimate.LengthScale), Noise, trend)
            .Fit(x, s_y, cancellationToken: Token);

        Assert.Null(expected.LengthScaleEstimate);
        Assert.Same(trend, model.Trend);
        Assert.Equal(Noise, model.NoiseVariance);
        Assert.Equal(expected.LogMarginalLikelihood, model.LogMarginalLikelihood);
        Assert.Equal(expected.LogMarginalLikelihood, estimate.LogMarginalLikelihood);
        Assert.Equal(expected.Predict(queries), model.Predict(queries));
        Same(expected.PredictLatent(queries, Token), model.PredictLatent(queries, Token));
        Same(expected.PredictObservations(queries, Token), model.PredictObservations(queries, Token));
        Assert.Equal(Joint(expected), Joint(model));

        double[] Joint(ExactGaussianProcessModel fitted)
        {
            var covariance = fitted.PredictJointLatent(queries, Token).Covariance;
            var values = new double[(int)covariance.FlattenedLength];
            covariance.FlattenTo(values);
            return values;
        }

        static void Same(GaussianMarginals expected, GaussianMarginals actual)
        {
            Assert.Equal(expected.Mean, actual.Mean);
            Assert.Equal(expected.Variance, actual.Variance);
        }
    }

    [Fact]
    public void SearchStopsAtItsLimits()
    {
        var x = Rows(2, s_x);
        var start = Create(true, 1.4, 0.4);
        var once = Report(new LbfgsOptions { MaxIterations = 1 });
        Assert.Equal(SolverStatus.IterationLimit, once.Status);
        Assert.False(once.Converged);
        Assert.Equal(1, once.Iterations);
        Assert.True(once.LogMarginalLikelihood > once.InitialLogMarginalLikelihood);
        Assert.True(once.GradientNorm > 1e-6);

        var first = Report(new LbfgsOptions { MaxEvaluations = 1 });
        Assert.Equal(SolverStatus.EvaluationLimit, first.Status);
        Assert.False(first.Converged);
        Assert.Equal(0, first.Iterations);
        Assert.Equal(1, first.Factorizations);
        Assert.Equal(0.4, first.LengthScale);
        Assert.Equal(first.InitialLogMarginalLikelihood, first.LogMarginalLikelihood);

        // The second trial starts a step that the limit cuts off, and the third factorization goes back to the start.
        var second = Report(new LbfgsOptions { MaxEvaluations = 2 });
        Assert.Equal(SolverStatus.EvaluationLimit, second.Status);
        Assert.Equal(3, second.Factorizations);
        Assert.Equal(0.4, second.LengthScale);
        Assert.Equal(first.GradientNorm, second.GradientNorm);

        LengthScaleEstimate Report(LbfgsOptions options)
        {
            var count = 0;
            var estimate = GaussianProcessRegressors.EstimatedLengthScale(start, Noise, options: options)
                .Fit(x, s_y, number => count = number, Token).LengthScaleEstimate!;
            Assert.Equal(count, estimate.Factorizations);
            return estimate;
        }
    }

    [Fact]
    public void SearchReportsThatItCannotClimbAnyFurther()
    {
        // The likelihood of equal responses without noise keeps rising with the length scale, and more steeply. It rises
        // until the training covariance is singular to working precision, so no step ends on a gentler slope.
        var y = Enumerable.Repeat(1.0, s_grid.Length).ToArray();
        var x = Rows(1, s_grid);
        Assert.Throws<InvalidOperationException>(() => Exact(Create(true, 1, 100), 0).Fit(x, y, cancellationToken: Token));

        var model = GaussianProcessRegressors.EstimatedLengthScale(Create(true, 1, 1), 0)
            .Fit(x, y, cancellationToken: Token);
        var estimate = model.LengthScaleEstimate!;
        Assert.Equal(SolverStatus.LineSearchFailed, estimate.Status);
        Assert.False(estimate.Converged);
        Assert.Equal(0, estimate.Iterations);
        Assert.Equal(1, estimate.LengthScale);
        Assert.True(estimate.GradientNorm > 1);
        Assert.Equal(Exact(Create(true, 1, 1), 0).Fit(x, y, cancellationToken: Token).Predict(Rows(1, 2.5)),
            model.Predict(Rows(1, 2.5)));
    }

    [Fact]
    public void SearchTakesAShorterStepWhenATrialCannotBeFactorized()
    {
        // The first trial is e times the start. Without noise, rounding changes the likelihood near this peak by up to
        // about 3e-10 either way. With a second derivative of -268, that can hide a whole step from a slope below 6e-4. The
        // default tolerance is smaller, so meeting it would depend on the processor.
        var grid = Enumerable.Range(0, 12).Select(i => (double)i).ToArray();
        var (x, y) = (Rows(1, grid), grid.Select(Math.Sin).ToArray());
        Assert.Throws<InvalidOperationException>(() =>
            Exact(Create(true, 1, 1.8 * Math.E), 0).Fit(x, y, cancellationToken: Token));

        var estimate = GaussianProcessRegressors.EstimatedLengthScale(Create(true, 1, 1.8), 0,
            options: new LbfgsOptions { GradientTolerance = 0.01 }).Fit(x, y, cancellationToken: Token)
            .LengthScaleEstimate!;
        Assert.True(estimate.Converged);
        Assert.True(estimate.Iterations > 0);
        Assert.InRange(estimate.LengthScale, 2.2, 2.3);
        Assert.True(estimate.LogMarginalLikelihood > estimate.InitialLogMarginalLikelihood);
    }

    // With one trial for each step, the reason for rejecting it is the reason that the search stops. The first search tries
    // 0.4 / e, where the likelihood is higher but almost flat. The second tries 1.8 e, where the covariance is singular.
    [Fact]
    public void StatusTellsARejectedStepFromAFailedCalculation()
    {
        var options = new LbfgsOptions { MaxLineSearchEvaluations = 1 };
        var flat = GaussianProcessRegressors.EstimatedLengthScale(Create(true, 1, 0.4), 0.1, options: options)
            .Fit(Rows(1, 0, 1), [1, -1], cancellationToken: Token).LengthScaleEstimate!;
        Assert.Equal(SolverStatus.LineSearchFailed, flat.Status);
        Assert.Equal(0.4, flat.LengthScale);

        var grid = Enumerable.Range(0, 12).Select(i => (double)i).ToArray();
        var singular = GaussianProcessRegressors.EstimatedLengthScale(Create(true, 1, 1.8), 0, options: options)
            .Fit(Rows(1, grid), [.. grid.Select(Math.Sin)], cancellationToken: Token).LengthScaleEstimate!;
        Assert.Equal(SolverStatus.NonFiniteValue, singular.Status);
        Assert.Equal(1.8, singular.LengthScale);
    }

    // The likelihood of alternating responses is highest when the rows are independent, so it has no peak at a positive
    // length scale. The search has to follow it down to where it is flat, although it rejects a jump to there.
    [Fact]
    public void SearchConvergesWhenTheResponsesFavorIndependentRows()
    {
        var y = s_grid.Select(value => value % 2 == 0 ? 1.0 : -1).ToArray();
        var estimate = GaussianProcessRegressors.EstimatedLengthScale(Create(true, 1, 1), 0.1)
            .Fit(Rows(1, s_grid), y, cancellationToken: Token).LengthScaleEstimate!;
        Assert.True(estimate.Converged);
        Assert.InRange(estimate.LengthScale, 0, 0.25);
        var independent = -0.5 * y.Length * (1 / 1.1 + Math.Log(2 * Math.PI * 1.1));
        Assert.Equal(independent, estimate.LogMarginalLikelihood, 1e-6);
    }

    // A flat likelihood passes the test for convergence. The documentation tells the reader to look for this.
    [Fact]
    public void StartFarShorterThanTheRowSpacingStaysWhereItIs()
    {
        var (x, y) = (Rows(1, s_grid), s_grid.Select(Math.Sin).ToArray());
        var stuck = Estimate(Create(true, 1, 0.05)).Fit(x, y, cancellationToken: Token).LengthScaleEstimate!;
        Assert.True(stuck.Converged);
        Assert.Equal(0, stuck.Iterations);
        Assert.Equal(0.05, stuck.LengthScale);

        var better = Estimate(Create(true, 1, 1)).Fit(x, y, cancellationToken: Token).LengthScaleEstimate!;
        Assert.True(better.LogMarginalLikelihood > stuck.LogMarginalLikelihood + 1);
    }

    [Fact]
    public void SearchDoesNotDependOnTheUnitsOfTheFeatures()
    {
        // A power of two leaves every ratio of distance to length scale with the same bits.
        var original = Estimate(Create(true, 1.4, 0.4)).Fit(Rows(2, s_x), s_y, cancellationToken: Token)
            .LengthScaleEstimate!;
        var scaled = Estimate(Create(true, 1.4, 0.4 * 4096))
            .Fit(Rows(2, [.. s_x.Select(value => 4096 * value)]), s_y, cancellationToken: Token).LengthScaleEstimate!;
        Assert.Equal(4096 * original.LengthScale, scaled.LengthScale);
        Assert.Equal(original.LogMarginalLikelihood, scaled.LogMarginalLikelihood);
        Assert.Equal(original.GradientNorm, scaled.GradientNorm);
        Assert.Equal(original.Factorizations, scaled.Factorizations);
    }

    [Fact]
    public void SearchReadsAViewWithGapsLikeTheDenseMatrix()
    {
        var padded = Enumerable.Range(0, s_y.Length).SelectMany(i => new[] { s_x[2 * i], s_x[2 * i + 1], double.NaN });
        var view = new ReadOnlyTensorSpan<double>(padded.ToArray(), [s_y.Length, 2], [3, 1]);
        var plan = Estimate(Create(false, 1.4, 1));
        var expected = plan.Fit(Rows(2, s_x), s_y, cancellationToken: Token);
        var actual = plan.FitSpan(view, s_y, cancellationToken: Token);
        Assert.Equal(expected.LengthScaleEstimate!.LengthScale, actual.LengthScaleEstimate!.LengthScale);
        Assert.Equal(expected.Predict(Rows(2, s_queries)), actual.Predict(Rows(2, s_queries)));
    }

    [Fact]
    public void EachFoldEstimatesItsOwnLengthScale()
    {
        var pipeline = Pipeline.Start(Transforms.Standardize()).Then(Estimate(Create(true, 1.4, 1)));
        var result = Validation.CrossValidateWithModels(pipeline, Rows(2, s_x), s_y, Splits.KFold(2),
            new FitOptions { Seed = 7 }, Token);
        var estimates = result.FoldModels.Select(fold => fold.Model.LengthScaleEstimate!).ToArray();
        Assert.Equal(2, estimates.Length);
        Assert.All(estimates, estimate => Assert.True(estimate.Converged));
        Assert.NotEqual(estimates[0].LengthScale, estimates[1].LengthScale);
    }

    [Fact]
    public void CancellationStopsTheSearchBetweenTrials()
    {
        var plan = Estimate(Create(true, 1.4, 0.4));
        var x = Rows(2, s_x);
        var expected = plan.Fit(x, s_y, cancellationToken: Token).LengthScaleEstimate!;
        Assert.True(expected.Factorizations > 3);
        foreach (var last in new[] { 1, 3, expected.Factorizations })
        {
            using var source = CancellationTokenSource.CreateLinkedTokenSource(Token);
            var reached = 0;
            var error = Assert.Throws<OperationCanceledException>(() => plan.Fit(x, s_y, number =>
            {
                reached = number;
                if (number == last)
                {
                    source.Cancel();
                }
            }, source.Token));
            Assert.Equal(source.Token, error.CancellationToken);
            Assert.Equal(last, reached);
        }

        Assert.Throws<OperationCanceledException>(() => plan.Fit(x, s_y, cancellationToken: new(canceled: true)));
        Assert.Equal(expected.LengthScale, plan.Fit(x, s_y, cancellationToken: Token).LengthScaleEstimate!.LengthScale);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    [InlineData(double.NaN)]
    [InlineData(double.PositiveInfinity)]
    public void StartMustBePositiveAndFinite(double start)
    {
        Assert.Throws<ArgumentOutOfRangeException>("lengthScale", () => Estimate(Create(true, 1, start)));
        Assert.Throws<ArgumentOutOfRangeException>("lengthScale", () => Estimate(Create(false, 1, start)));
    }

    [Fact]
    public void ConfigurationIsChecked()
    {
        Assert.Throws<ArgumentNullException>("initialKernel", () => Estimate(null!));
        var kernel = Create(true, 1, 1);
        Kernel[] unsupported = [Kernels.Constant(1), Kernels.Linear(1), kernel + Kernels.Constant(1),
            kernel * Create(false, 1, 1), Create(true, 0, 1), Create(false, 0, 1), Create(Matern32, 0, 1),
            Create(Matern52, 0, 1), Create(Matern52, 1, 1).OnColumns([0])];
        Assert.All(unsupported, other => Assert.Throws<ArgumentException>("initialKernel", () => Estimate(other)));
        foreach (var noise in new[] { -1, double.NaN, double.PositiveInfinity })
        {
            Assert.Throws<ArgumentOutOfRangeException>("noiseVariance",
                () => GaussianProcessRegressors.EstimatedLengthScale(kernel, noise));
        }

        LbfgsOptions[] invalid = [new() { GradientTolerance = -1 }, new() { GradientTolerance = double.NaN },
            new() { MaxIterations = 0 }, new() { MaxEvaluations = 0 }];
        Assert.All(invalid, limits => Assert.Throws<ArgumentOutOfRangeException>("options",
            () => GaussianProcessRegressors.EstimatedLengthScale(kernel, Noise, options: limits)));

        var trend = LinearTrend.Independent([0, 0], [1, 1]);
        var chosen = new LbfgsOptions { MaxIterations = 3 };
        var plan = GaussianProcessRegressors.EstimatedLengthScale(kernel, Noise, trend, chosen);
        Assert.Same(kernel, plan.InitialKernel);
        Assert.Equal(Noise, plan.NoiseVariance);
        Assert.Same(trend, plan.Trend);
        Assert.Same(chosen, plan.Options);
        Assert.Equal(new LbfgsOptions(), Estimate(kernel).Options);
    }

    [Fact]
    public void AFitThatCannotStartThrows()
    {
        var kernel = Create(true, 1, 1);
        var trend = LinearTrend.Independent([0, 0], [1, 1]);
        Assert.Throws<ArgumentException>("features", () => GaussianProcessRegressors
            .EstimatedLengthScale(kernel, Noise, trend).Fit(Rows(2, s_x), s_y, cancellationToken: Token));
        Assert.Throws<ArgumentException>(() => Estimate(kernel).Fit(Rows(2, s_x), [1, 2], cancellationToken: Token));

        // Repeated rows without noise are singular at every length scale, so there is no fit to return.
        var count = 0;
        var singular = Assert.Throws<InvalidOperationException>(() => GaussianProcessRegressors
            .EstimatedLengthScale(kernel, 0).Fit(Rows(1, 0, 0), [1, 1], number => count = number, Token));
        Assert.Equal(1, count);
        Assert.Equal(Assert.Throws<InvalidOperationException>(() =>
            Exact(kernel, 0).Fit(Rows(1, 0, 0), [1, 1], cancellationToken: Token)).Message, singular.Message);
        Assert.Throws<OverflowException>(() =>
            Estimate(kernel).Fit(Rows(1, 0, 1), [1e200, 0], cancellationToken: Token));
    }

    private static Kernel Create(bool squared, double variance, double lengthScale) =>
        Create(squared ? SquaredExponential : Exponential, variance, lengthScale);

    private static Kernel Create(GaussianProcessKernel family, double variance, double lengthScale) => family switch
    {
        SquaredExponential => Kernels.SquaredExponential(variance, lengthScale),
        Exponential => Kernels.Exponential(variance, lengthScale),
        Matern32 => Kernels.Matern32(variance, lengthScale),
        _ => Kernels.Matern52(variance, lengthScale),
    };

    private static EstimatedLengthScaleGaussianProcessRegressor Estimate(Kernel start) =>
        GaussianProcessRegressors.EstimatedLengthScale(start, Noise);

    private static ExactGaussianProcessRegressor Exact(Kernel kernel, double noise, LinearTrend? trend = null) =>
        trend is null ? GaussianProcessRegressors.Exact(kernel, noise) : GaussianProcessRegressors.Exact(kernel, noise, trend);

    // A search that may evaluate only its start reports the absolute slope there.
    private static double Slope(Kernel start, double noise, LinearTrend? trend, Tensor<double> x, double[] y) =>
        GaussianProcessRegressors.EstimatedLengthScale(start, noise, trend, new LbfgsOptions { MaxEvaluations = 1 })
            .Fit(x, y, cancellationToken: Token).LengthScaleEstimate!.GradientNorm;
}
