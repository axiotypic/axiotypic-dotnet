// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Numerics.RandomNumbers;
using Axiotypic.Statistics.Distributions;
using Axiotypic.Statistics.GaussianProcesses;
using static Axiotypic.MachineLearning.GaussianProcesses.DenseSystem;

namespace Axiotypic.MachineLearning.GaussianProcesses;

public sealed class UnknownScaleTests
{
    // Five sites in the plane with a slope in the first direction. The second and fourth queries are the same.
    private static readonly double[] s_x = [0, 3, 4, 0, 4, 3, 1, 1, 6, 2];
    private static readonly double[] s_y = [0.7, 3.1, 2.2, 1.4, 4.5];
    private static readonly double[] s_queries = [0, 0, 3, 2, 9, 9, 3, 2];
    private static readonly double[] s_means = [1, 0.25, 0];
    private static readonly double[] s_variances = [2, 0.5, 0.25];
    private static readonly double[] s_ranges = [0.5, 1.9115, 6];
    private static readonly double[] s_masses = [0.2, 0.5, 0.3];
    private const double Noise = 0.1;

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Theory]
    [InlineData(false, 1)]
    [InlineData(true, 1)]
    [InlineData(false, 3)]
    [InlineData(true, 3)]
    public void JointPredictionsCanStopAndRetryOnTheSameModel(bool noisy, int kernels)
    {
        var model = Fit(s_ranges[..kernels], s_masses[..kernels], new VarianceScalePrior(3, 1));
        var queries = Rows(2, [.. Enumerable.Range(0, 192).Select(i => s_queries[i % s_queries.Length])]);
        JointStudentTPrediction Predict(CancellationToken token) => noisy
            ? model.PredictJointObservations(queries, token) : model.PredictJointLatent(queries, token);

        var expected = Predict(Token);
        var canceled = new CancellationToken(canceled: true);
        var error = Assert.Throws<OperationCanceledException>(() => Predict(canceled));
        Assert.Equal(canceled, error.CancellationToken);

        Stop(JointPredictionStep.Kernel, kernels, kernels);
        if (noisy)
        {
            Stop(JointPredictionStep.Noise, 5, 64);
        }

        Stop(JointPredictionStep.Mean, 5, 64);
        // The first 80 rows contain 3,240 pairs. Both the request and the next check fall within row 81.
        Stop(JointPredictionStep.Pair, 3245, 3264);

        var retry = Predict(Token);
        Assert.Equal(expected.ClampedVarianceCount, retry.ClampedVarianceCount);
        Assert.Equal(expected.Mean, retry.Mean);
        for (var i = 0; i < retry.Mean.Length; i++)
        {
            for (var j = 0; j < retry.Mean.Length; j++)
            {
                Assert.Equal(expected.Covariance[i, j], retry.Covariance[i, j]);
                Assert.Equal(retry.Covariance[i, j], retry.Covariance[j, i]);
            }
        }

        void Stop(JointPredictionStep step, int request, int last)
        {
            using var source = CancellationTokenSource.CreateLinkedTokenSource(Token);
            var reached = (default(JointPredictionStep), 0);
            var exception = Assert.Throws<OperationCanceledException>(() => model.PredictJoint(queries, noisy,
                (work, count) =>
                {
                    reached = (work, count);
                    if (reached == (step, request))
                    {
                        source.Cancel();
                    }
                }, source.Token));
            Assert.Equal(source.Token, exception.CancellationToken);
            Assert.Equal((step, last), reached);
        }
    }

    [Theory]
    [InlineData(false, 0.5)]
    [InlineData(true, 1)]
    [InlineData(false, 2)]
    [InlineData(true, 2)]
    public void JointPredictionsCheckCancellationAfterTheLastMeanOrPair(bool noisy, double degrees)
    {
        // (3 / sqrt(3))² rounds above 3. Both kernels clamp both variances to zero.
        var model = GaussianProcessRegressors.UnknownScale([Kernels.Constant(3), Kernels.Constant(3)], [1, 1], 0,
            new VarianceScalePrior(degrees, 1)).Fit(Rows(1, 0), [2], cancellationToken: Token);
        var queries = Rows(1, 0, 0);
        var last = degrees + 1 > 2 ? (JointPredictionStep.Pair, 3) : (JointPredictionStep.Mean, 2);
        using var source = CancellationTokenSource.CreateLinkedTokenSource(Token);
        var error = Assert.Throws<OperationCanceledException>(() => model.PredictJoint(queries, noisy,
            (work, count) =>
            {
                if ((work, count) == last)
                {
                    source.Cancel();
                }
            }, source.Token));
        Assert.Equal(source.Token, error.CancellationToken);

        var retry = noisy ? model.PredictJointObservations(queries, Token) : model.PredictJointLatent(queries, Token);
        Assert.Equal(degrees + 1, retry.DegreesOfFreedom);
        Assert.Equal(4, retry.ClampedVarianceCount);
        if (degrees + 1 > 2)
        {
            Assert.Equal(0, retry.Covariance[1, 0]);
        }
        else
        {
            Assert.Throws<InvalidOperationException>(() => retry.Covariance.FlattenedLength);
        }
    }

    // The reference integrates over the logarithm of the common variance with the trapezoidal rule. The integrand is
    // smooth and falls to zero on both sides, so the rule converges faster than any power of the step.
    [Theory]
    [InlineData(3, 1, 1)]
    [InlineData(3, 1, 3)]
    [InlineData(0.5, 20, 3)]
    [InlineData(40, 0.3, 3)]
    public void QuadratureAgreesOnTheIntegratedDistribution(double degrees, double scale, int count)
    {
        double[] ranges = count == 1 ? [s_ranges[1]] : s_ranges;
        double[] masses = count == 1 ? [1] : s_masses;
        var model = Fit(ranges, masses, new VarianceScalePrior(degrees, scale));
        var reference = new Quadrature(ranges, masses, degrees, scale);

        Assert.Equal(degrees + 5, model.DegreesOfFreedom);
        Assert.Equal(reference.LogDensity, model.LogMarginalLikelihood, 1e-11);
        for (var i = 0; i < ranges.Length; i++)
        {
            Assert.Equal(masses[i], model.Candidates[i].PriorMass, 1e-15);
            Assert.Equal(reference.Masses[i], model.Candidates[i].PosteriorMass, 1e-12);
            Assert.Equal(reference.LogDensities[i], model.Candidates[i].LogMarginalLikelihood, 1e-11);
        }

        var queries = Rows(2, s_queries);
        foreach (var noisy in new[] { false, true })
        {
            var marginals = noisy ? model.PredictObservations(queries, Token) : model.PredictLatent(queries, Token);
            var joint = noisy ? model.PredictJointObservations(queries, Token) : model.PredictJointLatent(queries, Token);
            Assert.Equal(degrees + 5, marginals.DegreesOfFreedom);
            Assert.Equal(degrees + 5, joint.DegreesOfFreedom);
            for (var i = 0; i < 4; i++)
            {
                Assert.Equal(reference.Mean(i), marginals.Mean[i], 1e-12);
                Assert.Equal(marginals.Mean[i], joint.Mean[i]);
                Assert.Equal(marginals.Mean[i], model.Predict(queries)[i]);
                Assert.Equal(marginals.Variance[i], joint.Covariance[i, i], 1e-13);
                for (var j = 0; j < 4; j++)
                {
                    // Each new measurement has noise of its own, even at a repeated site.
                    Assert.Equal(reference.Covariance(i, j, noisy), joint.Covariance[i, j], 1e-10);
                    Assert.Equal(joint.Covariance[i, j], joint.Covariance[j, i]);
                }

                // Far in the tails only the right number of degrees of freedom gives the right probability.
                foreach (var distance in new double[] { -30, -4, -1, 0, 0.5, 3, 12 })
                {
                    var value = marginals.Mean[i] + distance;
                    var expected = reference.Cumulative(i, value, noisy);
                    Assert.Equal(1, marginals.CumulativeProbability(i, value) / expected, 1e-9);
                    Assert.Equal(1, marginals.UpperProbability(i, value) / reference.Upper(i, value, noisy), 1e-9);
                }
            }
        }
    }

    // With one range the unknown scale only widens the conditional answer. With a very informative prior it does not.
    [Fact]
    public void OneRangeRecoversTheConditionalAnswer()
    {
        var kernel = Kernels.Exponential(1, 1.9115);
        var trend = LinearTrend.Independent(s_means, s_variances);
        var conditional = GaussianProcessRegressors.Exact(kernel, Noise, trend)
            .Fit(Rows(2, s_x), s_y, cancellationToken: Token);
        var model = Fit([1.9115], [7], new VarianceScalePrior(3, 1.5));
        var queries = Rows(2, s_queries);
        var expected = conditional.PredictLatent(queries, Token);
        var actual = model.PredictLatent(queries, Token);
        var scale = model.Candidates[0].VarianceScale;
        Assert.Equal(1, model.Candidates[0].PosteriorMass);
        Assert.Equal(expected.Mean, actual.Mean);
        for (var i = 0; i < 4; i++)
        {
            var student = new StudentTDistribution(8, expected.Mean[i], Math.Sqrt(scale * expected.Variance[i]));
            Assert.Equal(student.Variance, actual.Variance[i], 1e-14);
            Assert.Equal(student.Quantile(0.025), actual.Quantile(i, 0.025), 1e-13);
            var (lower, upper) = student.GetInterval(0.9);
            Assert.Equal(lower, actual.GetInterval(i, 0.9).Lower, 1e-13);
            Assert.Equal(upper, actual.GetInterval(i, 0.9).Upper, 1e-13);
        }

        // A trillion degrees of freedom fix the scale at 1.5, which then multiplies every covariance.
        double[] variances = [.. s_variances.Select(value => 1.5 * value)];
        var known = GaussianProcessRegressors
            .Exact(Kernels.Exponential(1.5, 1.9115), 1.5 * Noise, LinearTrend.Independent(s_means, variances))
            .Fit(Rows(2, s_x), s_y, cancellationToken: Token);
        var limit = Fit([1.9115], [1], new VarianceScalePrior(1e12, 1.5));
        var fixedScale = known.PredictJointLatent(queries, Token);
        var integrated = limit.PredictJointLatent(queries, Token);
        Assert.Equal(known.LogMarginalLikelihood, limit.LogMarginalLikelihood, 1e-10);
        for (var i = 0; i < 4; i++)
        {
            Assert.Equal(fixedScale.Mean[i], integrated.Mean[i], 1e-13);
            for (var j = 0; j < 4; j++)
            {
                Assert.Equal(fixedScale.Covariance[i, j], integrated.Covariance[i, j], 1e-10);
            }
        }
    }

    [Fact]
    public void TheGridIsAPriorAndNotAList()
    {
        var prior = new VarianceScalePrior(2, 1);
        var queries = Rows(2, s_queries);
        var model = Fit(s_ranges, s_masses, prior);
        var expected = model.PredictJointLatent(queries, Token);
        var marginals = model.PredictLatent(queries, Token);

        // Another order gives the same bits. Splitting a mass over copies and changing the unit of the masses can round.
        Compare(Fit([s_ranges[2], s_ranges[0], s_ranges[1]], [s_masses[2], s_masses[0], s_masses[1]], prior), 0);
        double[] repeated = [s_ranges[1], s_ranges[0], s_ranges[1], s_ranges[2], s_ranges[1]];
        Compare(Fit(repeated, [0.125, 0.2, 0.25, 0.3, 0.125], prior), 1e-14);
        Compare(Fit(s_ranges, [.. s_masses.Select(mass => 1e300 * mass)], prior), 1e-14);
        Compare(Fit(s_ranges, [.. s_masses.Select(mass => 1e-300 * mass)], prior), 1e-14);

        // The kernels that explain the data better gain mass, and the masses still sum to one.
        Assert.Equal(1, model.Candidates.Sum(candidate => candidate.PosteriorMass), 1e-15);
        var ratio = model.Candidates[1].PosteriorMass / model.Candidates[0].PosteriorMass;
        Assert.Equal(s_masses[1] / s_masses[0], ratio
            * Math.Exp(model.Candidates[0].LogMarginalLikelihood - model.Candidates[1].LogMarginalLikelihood), 1e-13);

        void Compare(UnknownScaleGaussianProcessModel other, double tolerance)
        {
            Assert.Equal(model.LogMarginalLikelihood, other.LogMarginalLikelihood, tolerance == 0 ? 0 : 1e-13);
            var joint = other.PredictJointLatent(queries, Token);
            var single = other.PredictLatent(queries, Token);
            for (var i = 0; i < 4; i++)
            {
                Assert.Equal(expected.Mean[i], joint.Mean[i], tolerance);
                Assert.Equal(marginals.Variance[i], single.Variance[i], tolerance);
                Assert.Equal(marginals.Quantile(i, 0.9), single.Quantile(i, 0.9), 1e-13);
                for (var j = 0; j < 4; j++)
                {
                    Assert.Equal(expected.Covariance[i, j], joint.Covariance[i, j], tolerance);
                }
            }
        }
    }

    [Fact]
    public void EachDrawKeepsOneKernelAndOneScale()
    {
        const int Count = 40_000;
        double[] ranges = [0.2, 20];
        double[] masses = [0.7, 0.3];
        var model = Fit(ranges, masses, new VarianceScalePrior(6, 1));
        var queries = Rows(2, s_queries);
        var prediction = model.PredictJointLatent(queries, Token);
        var draws = prediction.Sample(Count, new Philox(819));
        Assert.Equal(Count, draws.Count);

        // Undo the mean, the scale and the unit covariance of the kernel that each draw names. What is left must be
        // independent standard normal values. Mixing kernels or scales within a draw would leave a correlation.
        var reference = new Quadrature(ranges, masses, 6, 1);
        var used = new int[2];
        var sums = new double[2][];
        var precision = 0.0;
        for (var c = 0; c < 2; c++)
        {
            sums[c] = new double[9];
        }

        for (var d = 0; d < Count; d++)
        {
            var c = draws.Candidates[d];
            var draw = draws.Draw(d);
            used[c]++;
            precision += model.Candidates[c].VarianceScale / draws.VarianceScales[d];
            var z = reference.Whiten(c, draw[..3], draws.VarianceScales[d]);
            for (var i = 0; i < 3; i++)
            {
                for (var j = 0; j < 3; j++)
                {
                    sums[c][i * 3 + j] += z[i] * z[j];
                }
            }

            // The fourth query repeats the second.
            Assert.Equal(draw[1], draw[3], 1e-12);
        }

        // Five standard errors. The chi-squared variable over its degrees of freedom has mean 1 and variance 2/11.
        for (var c = 0; c < 2; c++)
        {
            var mass = model.Candidates[c].PosteriorMass;
            Assert.InRange(mass, 0.05, 0.95);
            Assert.Equal(mass, used[c] / (double)Count, 5 * Math.Sqrt(mass * (1 - mass) / Count));
            for (var k = 0; k < 9; k++)
            {
                var error = Math.Sqrt((k % 4 == 0 ? 2.0 : 1.0) / used[c]);
                Assert.Equal(k % 4 == 0 ? 1 : 0, sums[c][k] / used[c], 5 * error);
            }
        }

        Assert.Equal(1, precision / Count, 5 * Math.Sqrt(2.0 / 11 / Count));

        // The mixture as a whole has the covariance reported.
        var difference = 0.0;
        var square = 0.0;
        for (var d = 0; d < Count; d++)
        {
            var value = draws.Draw(d)[0] - draws.Draw(d)[1];
            difference += value / Count;
            square += value * value / Count;
        }

        var variance = prediction.Covariance[0, 0] + prediction.Covariance[1, 1] - 2 * prediction.Covariance[0, 1];
        Assert.Equal(prediction.Mean[0] - prediction.Mean[1], difference, 5 * Math.Sqrt(variance / Count));
        Assert.Equal(1, (square - difference * difference) / variance, 0.05);

        // The same source gives the same draws, whatever is asked for afterwards.
        var again = prediction.Sample(3, new Philox(819));
        Assert.Equal(draws.Draw(2), again.Draw(2));
        Assert.Equal(draws.VarianceScales[..3], again.VarianceScales);
    }

    [Fact]
    public void NoiseIsPartOfEachNewMeasurement()
    {
        var model = Fit(s_ranges, s_masses, new VarianceScalePrior(6, 1));
        var queries = Rows(2, s_queries);
        var latent = model.PredictJointLatent(queries, Token);
        var observed = model.PredictJointObservations(queries, Token);
        // The mean of the scale over the kernels, times the relative noise.
        var noise = Noise * 11 / 9 * model.Candidates.Sum(candidate => candidate.PosteriorMass * candidate.VarianceScale);
        for (var i = 0; i < 4; i++)
        {
            for (var j = 0; j < 4; j++)
            {
                Assert.Equal(latent.Covariance[i, j] + (i == j ? noise : 0), observed.Covariance[i, j], 1e-14);
            }
        }

        var draw = observed.Sample(1, new Philox(1)).Draw(0);
        Assert.NotEqual(draw[1], draw[3], 1e-3);
    }

    [Fact]
    public void ASingleObservationCanLeaveNoVariance()
    {
        var kernels = new[] { Kernels.Exponential(1, 1) };
        var model = GaussianProcessRegressors.UnknownScale(kernels, [1], 0, new VarianceScalePrior(0.5, 1))
            .Fit(Rows(1, 0), [2], cancellationToken: Token);
        var queries = Rows(1, 0, 1);
        var marginals = model.PredictLatent(queries, Token);
        Assert.Equal(1.5, marginals.DegreesOfFreedom);
        Assert.Equal(2, marginals.Mean[0]);
        Assert.Equal(2 * Math.Exp(-1), marginals.Mean[1], 1e-15);

        // The measured site is known. The other has a distribution without a variance.
        Assert.Equal(0, marginals.Variance[0]);
        Assert.Equal((2, 2), marginals.GetInterval(0, 0.99));
        Assert.Equal(0, marginals.CumulativeProbability(0, 1.999));
        Assert.Equal(1, marginals.CumulativeProbability(0, 2));

        // The value cannot exceed itself.
        Assert.Equal(1, marginals.UpperProbability(0, Math.BitDecrement(2.0)));
        Assert.Equal(0, marginals.UpperProbability(0, 2));
        Assert.Equal(0, marginals.UpperProbability(0, Math.BitIncrement(2.0)));
        for (var i = 0; i < marginals.Count; i++)
        {
            Assert.Equal(1, marginals.UpperProbability(i, double.NegativeInfinity));
            Assert.Equal(0, marginals.UpperProbability(i, double.PositiveInfinity));
        }

        Assert.Equal(double.PositiveInfinity, marginals.Variance[1]);
        Assert.Equal(marginals.Mean[1], marginals.Quantile(1, 0.5), 1e-15);

        var joint = model.PredictJointLatent(queries, Token);
        Assert.Throws<InvalidOperationException>(() => joint.Covariance.FlattenedLength);
        var draws = joint.Sample(100, new Philox(5));
        for (var i = 0; i < draws.Count; i++)
        {
            Assert.Equal(2, draws.Draw(i)[0]);
        }
    }

    [Fact]
    public void AFarUpperTailKeepsItsProbability()
    {
        // The prior and one reading give 5 degrees of freedom and a common variance of 0.8. A new reading has 1.5 times that,
        // so its distribution is a Student t around zero with the scale sqrt(1.2).
        var observed = GaussianProcessRegressors.UnknownScale([Kernels.Constant(1)], [1], 1, new VarianceScalePrior(4, 1))
            .Fit(Rows(1, 0), [0], cancellationToken: Token).PredictObservations(Rows(1, 0), Token);
        Assert.Equal(5, observed.DegreesOfFreedom);
        Assert.Equal(1, observed.CumulativeProbability(0, 1e4));

        // For 5 degrees of freedom the tail is (atan(1/r) - r/(1 + r²) - 2r/(3(1 + r²)²)) / π, where r = 10,000 / sqrt(6).
        // Python's decimal module gave this value with 80 digits.
        const double Expected = 1.4970176658949514e-19;
        Assert.Equal(1, observed.UpperProbability(0, 1e4) / Expected, 1e-12);
        Assert.Equal(1, observed.CumulativeProbability(0, -1e4) / Expected, 1e-12);
        Assert.Equal(0.5, observed.UpperProbability(0, 0), 1e-15);
    }

    // The distance from the center, in scales, exceeds the largest double. In the first case the difference itself does, and
    // in the second only its quotient by the scale. The tails still fit, because 1.01 degrees of freedom make them heavy.
    // The squared scale is 0.01 / 1.01 × 1.5 times that of the prior. The incomplete beta function of mpmath gave these
    // values with 60 digits. The second one is subnormal, so it has only about 11 digits.
    [Theory]
    [InlineData(-1e308, 1e200, 1e308, 1.5718355738847146e-212)]
    [InlineData(0, 1e-20, 1e298, 3.1655371097996022e-313)]
    public void ATailKeepsItsProbabilityWhenTheDistanceOverflows(double center, double scale, double value, double expected)
    {
        foreach (var sign in new[] { 1, -1 })
        {
            var observed = GaussianProcessRegressors.UnknownScale([Kernels.Constant(1)], [1], 1,
                    new VarianceScalePrior(0.01, scale), LinearTrend.Independent([sign * center, 0], [0, 0]))
                .Fit(Rows(1, 0), [sign * center], cancellationToken: Token).PredictObservations(Rows(1, 0), Token);
            var (tail, rest) = (observed.UpperProbability(0, sign * value), observed.CumulativeProbability(0, sign * value));
            if (sign < 0)
            {
                (tail, rest) = (rest, tail);
            }

            Assert.Equal(1, tail / expected, 1e-9);
            Assert.Equal(1, rest);
        }
    }

    [Fact]
    public void ACertainEventHasProbabilityOneForEveryNumberOfKernels()
    {
        // Seven equal masses add up to slightly less than one.
        var kernels = Enumerable.Repeat(Kernels.Constant(1), 7).ToArray();
        double[] masses = [1, 1, 1, 1, 1, 1, 1];
        var prior = new VarianceScalePrior(4, 1);
        var model = GaussianProcessRegressors.UnknownScale(kernels, masses, 1, prior)
            .Fit(Rows(1, 0), [0], cancellationToken: Token);
        Assert.NotEqual(1, model.Candidates.Sum(candidate => candidate.PosteriorMass));
        var uncertain = model.PredictLatent(Rows(1, 0), Token);
        Assert.Equal(1, uncertain.UpperProbability(0, double.NegativeInfinity));
        Assert.Equal(0, uncertain.UpperProbability(0, double.PositiveInfinity));
        Assert.Equal(0, uncertain.CumulativeProbability(0, double.NegativeInfinity));
        Assert.Equal(1, uncertain.CumulativeProbability(0, double.PositiveInfinity));

        // Without noise every kernel knows that the value is 2.
        var known = GaussianProcessRegressors.UnknownScale(kernels, masses, 0, prior)
            .Fit(Rows(1, 0), [2], cancellationToken: Token).PredictLatent(Rows(1, 0), Token);
        Assert.Equal(1, known.UpperProbability(0, Math.BitDecrement(2.0)));
        Assert.Equal(0, known.UpperProbability(0, 2));
        Assert.Equal(1, known.CumulativeProbability(0, 2));
    }

    // One reading of 2 at x = 1 of a line through the origin, with as much noise as slope variance. The slope has mean 1
    // and relative variance 1/2. For ν degrees of freedom the squared scale is s² = (ν - 1 + 2²/2) / ν, and a relative
    // covariance c becomes ν s² c / (ν - 2). At ν = 4 that is 2.5 c. At ν = 2 it does not exist, and s² = 1.5.
    [Theory]
    [InlineData(false, 0, 1.25)]
    [InlineData(true, 2.5, 3.75)]
    public void AZeroCovarianceDiffersFromAnUnavailableOne(bool noisy, double atZero, double atOne)
    {
        JointStudentTPrediction Joint(double degrees, params double[] x) => noisy
            ? FitLine(degrees).PredictJointObservations(Rows(1, x), Token)
            : FitLine(degrees).PredictJointLatent(Rows(1, x), Token);
        StudentTMarginals Marginals(double degrees, params double[] x) => noisy
            ? FitLine(degrees).PredictObservations(Rows(1, x), Token)
            : FitLine(degrees).PredictLatent(Rows(1, x), Token);

        // The line is 0 at the origin, so neither kind of prediction there varies with the one at 1.
        var available = Joint(3, 0, 1);
        Assert.Equal(4, available.DegreesOfFreedom);
        Assert.True(available.HasCovariance);
        Assert.Equal([2, 2], available.Covariance.Lengths.ToArray());
        Assert.Equal(0, available.Covariance[0, 1]);
        Assert.Equal(0, available.Covariance[1, 0]);
        Assert.Equal(atZero, available.Covariance[0, 0], 1e-14);
        Assert.Equal(atOne, available.Covariance[1, 1], 1e-14);
        var variances = Marginals(3, 0, 1).Variance;
        Assert.Equal(variances[0], available.Covariance[0, 0], 1e-14);
        Assert.Equal(variances[1], available.Covariance[1, 1], 1e-14);

        var unavailable = Joint(1, 0, 1);
        Assert.Equal(2, unavailable.DegreesOfFreedom);
        Assert.False(unavailable.HasCovariance);
        Assert.Throws<InvalidOperationException>(() => unavailable.Covariance.FlattenedLength);
        var marginals = Marginals(1, 0, 1);
        Assert.Equal(noisy ? double.PositiveInfinity : 0, marginals.Variance[0]);
        Assert.Equal(double.PositiveInfinity, marginals.Variance[1]);

        // The upper quartile of a Student t distribution with two degrees of freedom is sqrt(2/3).
        var quartile = 1 + Math.Sqrt(1.5 * (noisy ? 1.5 : 0.5) * 2 / 3);
        Assert.Equal(quartile, marginals.Quantile(1, 0.75), 1e-10);

        // The standard error of the share is 0.0043. Without the draw's own variance scale it would be about 0.79.
        var draws = unavailable.Sample(10_000, new Philox(1));
        var below = 0;
        for (var i = 0; i < draws.Count; i++)
        {
            var draw = draws.Draw(i);
            Assert.True(noisy || draw[0] == 0);
            below += draw[1] <= quartile ? 1 : 0;
        }

        Assert.Equal(0.75, below / (double)draws.Count, 0.02);
    }

    [Theory]
    [InlineData(1, false)]
    [InlineData(3, true)]
    public void KnownValuesHaveACovarianceOnlyAboveTwoDegreesOfFreedom(double degrees, bool expected)
    {
        var queries = Rows(1, 0, 0);
        var joint = FitLine(degrees).PredictJointLatent(queries, Token);
        Assert.Equal([0, 0], FitLine(degrees).PredictLatent(queries, Token).Variance.ToArray());
        Assert.Equal(expected, joint.HasCovariance);
        if (expected)
        {
            var values = new double[4];
            joint.Covariance.FlattenTo(values);
            Assert.Equal([0, 0, 0, 0], values);
        }

        Assert.Equal([0, 0], joint.Sample(1, new Philox(1)).Draw(0).ToArray());
    }

    private static UnknownScaleGaussianProcessModel FitLine(double degrees) =>
        GaussianProcessRegressors.UnknownScale([Kernels.Linear(1)], [1], 1, new VarianceScalePrior(degrees, 1))
            .Fit(Rows(1, 1), [2], cancellationToken: Token);

    [Theory]
    [InlineData(0.5)]
    [InlineData(1)]
    [InlineData(2)]
    public void DisagreementBetweenPointPredictionsContributesToVariance(double degrees)
    {
        // Both kernels give the same density at x = 1. At x = 2 the constant stays at 2 and
        // the line through the origin reaches 4. Their equal probabilities give variance 1.
        var model = GaussianProcessRegressors.UnknownScale([Kernels.Constant(1), Kernels.Linear(1)], [1, 1], 0,
            new VarianceScalePrior(degrees, 1)).Fit(Rows(1, 1), [2], cancellationToken: Token);
        var queries = Rows(1, 1, 2);
        var latent = model.PredictLatent(queries, Token);

        Assert.Equal(degrees + 1, latent.DegreesOfFreedom);
        Assert.Equal(0, latent.Variance[0]);
        Assert.Equal(3, latent.Mean[1]);
        Assert.Equal((2, 4), latent.GetInterval(1, 0.9));
        Assert.Equal(1, latent.Variance[1]);
        Assert.Equal(latent.Variance, model.PredictObservations(queries, Token).Variance);
    }

    [Fact]
    public void ReadingKernelsAndCandidatesCannotChangePredictions()
    {
        var plan = GaussianProcessRegressors.UnknownScale([Kernels.Constant(4), Kernels.Linear(1)], [1, 1], 0,
            new VarianceScalePrior(1, 1));
        var first = plan.Kernels[0];
        ReadOnlyLists.TryReplaceFirst(plan.Kernels, plan.Kernels[1]);
        Assert.Same(first, plan.Kernels[0]);

        var model = plan.Fit(Rows(1, 1), [2], cancellationToken: Token);
        var query = Rows(1, 2);
        var before = model.Predict(query);
        Assert.Equal(26.0 / 9, before[0], 1e-14);
        ReadOnlyLists.TryReplaceFirst(model.Candidates, model.Candidates[1]);
        Assert.Equal(before, model.Predict(query));
    }

    [Fact]
    public void PointPredictionsUseThePosteriorKernelProbabilities()
    {
        // For a prior with one degree of freedom the response has a Cauchy distribution.
        // At y = 2 its density is proportional to s / (s² + 4) for scale s. The two scales
        // 2 and 1 give odds of 5 to 4, so the variance of the values 2 and 4 is (5/9)(4/9)(4 − 2)².
        var model = GaussianProcessRegressors.UnknownScale([Kernels.Constant(4), Kernels.Linear(1)], [1, 1], 0,
            new VarianceScalePrior(1, 1)).Fit(Rows(1, 1), [2], cancellationToken: Token);
        var observed = model.PredictObservations(Rows(1, 2), Token);

        Assert.Equal(80.0 / 81, observed.Variance[0], 1e-14);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    public void TheVarianceOfAdjacentPointPredictionsSurvivesRoundingTheirMean(double degrees)
    {
        // The predictions 2^52 and 2^52 + 1 are adjacent doubles. Each is half a unit
        // from the true mean, even though the reported mean rounds to the smaller value.
        var model = GaussianProcessRegressors.UnknownScale([Kernels.Constant(1), Kernels.Linear(1)], [1, 1], 0,
            new VarianceScalePrior(degrees, 1)).Fit(Rows(1, 1), [Math.ScaleB(1, 52)], cancellationToken: Token);
        var queries = Rows(1, Math.BitIncrement(1), 1 + Math.ScaleB(3, -52));
        var latent = model.PredictLatent(queries, Token);

        // At the second query the predictions differ by three units. The same kernel
        // makes the higher prediction at both queries, giving covariance 0.5 × 1.5.
        Assert.Equal(0.25, latent.Variance[0]);
        Assert.Equal(2.25, latent.Variance[1]);
        if (model.DegreesOfFreedom > 2)
        {
            var joint = model.PredictJointLatent(queries, Token);
            Assert.Equal(0.25, joint.Covariance[0, 0]);
            Assert.Equal(0.75, joint.Covariance[0, 1]);
            Assert.Equal(2.25, joint.Covariance[1, 1]);
        }
    }

    [Fact]
    public void PointPredictionVarianceChecksOverflowAfterAveraging()
    {
        var y = Math.ScaleB(1, 511);
        var model = GaussianProcessRegressors.UnknownScale([Kernels.Constant(1), Kernels.Linear(1)], [1, 1], 0,
            new VarianceScalePrior(1, 1)).Fit(Rows(1, 1), [y], cancellationToken: Token);

        // At x = 3 the two points y and 3y are each y from their mean. At x = 5 the distance doubles.
        Assert.Equal(y * y, model.PredictLatent(Rows(1, 3), Token).Variance[0]);
        Assert.Throws<OverflowException>(() => model.PredictLatent(Rows(1, 5), Token));
    }

    [Theory]
    [InlineData(1e-300, 0.0)]
    [InlineData(1e-200, double.PositiveInfinity)]
    public void OnlyPositivePosteriorMassCanGiveInfiniteVariance(double mass, double expected)
    {
        // At the training site the second kernel has about 5e-50 times the density of the first.
        // The smaller weight therefore rounds to zero. Only the second kernel has spread at x = 2.
        var model = GaussianProcessRegressors.UnknownScale([Kernels.Constant(1), Kernels.Exponential(1e100, 1)],
            [1, mass], 0, new VarianceScalePrior(1, 1)).Fit(Rows(1, 1), [2], cancellationToken: Token);

        Assert.Equal(expected > 0, model.Candidates[1].PosteriorMass > 0);
        Assert.Equal(expected, model.PredictLatent(Rows(1, 2), Token).Variance[0]);
    }

    [Fact]
    public void AZeroMassKernelDoesNotWidenTheQuantileSearch()
    {
        // Far from the data only the linear kernel has a large mean, and its mass rounded to zero.
        var model = GaussianProcessRegressors.UnknownScale([Kernels.Exponential(1, 1), Kernels.Linear(1)],
            [2, double.Epsilon], 0, new VarianceScalePrior(1, 1)).Fit(Rows(1, 1), [2], cancellationToken: Token);
        Assert.Equal(0, model.Candidates[1].PosteriorMass);
        var result = model.PredictLatent(Rows(1, 1e60), Token);
        Assert.Equal(0, result.Quantile(0, 0.5));
    }

    [Fact]
    public void ARemotePointMassDoesNotDisplaceTheMedianByMoreThanItsProbabilityAllows()
    {
        // The median is the 2/3 quantile of the centered t component with 2 degrees of freedom.
        // Its scale is sqrt((1 + 4) / 2) and the quantile of a standard t is 1/2.
        var model = GaussianProcessRegressors.UnknownScale([Kernels.Exponential(1, 1), Kernels.Linear(1)],
            [3, 1], 0, new VarianceScalePrior(1, 1)).Fit(Rows(1, 1), [2], cancellationToken: Token);
        var result = model.PredictLatent(Rows(1, 1e60), Token);
        Assert.Equal(0.5 * Math.Sqrt(2.5), result.Quantile(0, 0.5), 1e-13);
    }

    [Fact]
    public void QuantilesInvertTheMixture()
    {
        // Two kernels that disagree: one follows the data and one treats them as noise.
        var kernels = new[] { Kernels.Exponential(100, 50), Kernels.Constant(0) };
        var model = GaussianProcessRegressors.UnknownScale(kernels, [1, 1e6], 1, new VarianceScalePrior(4, 1))
            .Fit(Rows(1, 0, 1, 2, 3), [8, 9, 8.5, 9.5], cancellationToken: Token);
        Assert.InRange(model.Candidates[0].PosteriorMass, 0.01, 0.99);
        var marginals = model.PredictLatent(Rows(1, 1.5), Token);
        // The second kernel puts all its mass at zero, so the probability jumps there.
        var jump = model.Candidates[1].PosteriorMass;
        var below = marginals.CumulativeProbability(0, Math.BitDecrement(0));
        Assert.Equal(jump, marginals.CumulativeProbability(0, 0) - below, 1e-12);
        Assert.Equal(0, marginals.Quantile(0, below + 0.5 * jump));

        // The upper tail falls by as much, and leaves out the value zero itself.
        var above = marginals.UpperProbability(0, 0);
        Assert.Equal(jump, marginals.UpperProbability(0, Math.BitDecrement(0)) - above, 1e-12);
        Assert.Equal(1, above + jump + below, 1e-12);

        // The second kernel cannot give a large value, so the tail is the mass of the first times its own tail.
        var alone = GaussianProcessRegressors.UnknownScale([kernels[0]], [1], 1, new VarianceScalePrior(4, 1))
            .Fit(Rows(1, 0, 1, 2, 3), [8, 9, 8.5, 9.5], cancellationToken: Token).PredictLatent(Rows(1, 1.5), Token);
        var center = alone.Mean[0];
        var tail = marginals.UpperProbability(0, center + 1e5);
        Assert.InRange(tail, double.Epsilon, 1e-20);
        Assert.Equal(1, tail / (model.Candidates[0].PosteriorMass * alone.CumulativeProbability(0, center - 1e5)), 1e-9);
        foreach (var probability in new[] { 1e-12, 0.5 * below, below + jump + 1e-6, 0.99, 0.999999 })
        {
            Assert.False(probability > below && probability < below + jump);
            var value = marginals.Quantile(0, probability);
            Assert.Equal(1, marginals.CumulativeProbability(0, value) / probability, 1e-9);
        }
    }

    // A power of two changes no digit, so a change of units must scale the results.
    [Theory]
    [InlineData(100)]
    [InlineData(-450)]
    [InlineData(450)]
    public void UnitsScaleTheResults(int power)
    {
        double[] y = [.. s_y.Select(value => Math.ScaleB(value, power))];
        double[] means = [.. s_means.Select(value => Math.ScaleB(value, power))];
        var kernels = s_ranges.Select(range => Kernels.Exponential(1, range)).ToArray();
        var plain = Fit(s_ranges, s_masses, new VarianceScalePrior(3, 1.5));
        var scaled = GaussianProcessRegressors.UnknownScale(kernels, s_masses, Noise,
            new VarianceScalePrior(3, Math.ScaleB(1.5, 2 * power)), LinearTrend.Independent(means, s_variances))
            .Fit(Rows(2, s_x), y, cancellationToken: Token);
        Assert.Equal(plain.LogMarginalLikelihood - 5 * power * Math.Log(2), scaled.LogMarginalLikelihood, 1e-9);
        var expected = plain.PredictObservations(Rows(2, s_queries), Token);
        var actual = scaled.PredictObservations(Rows(2, s_queries), Token);
        for (var i = 0; i < 4; i++)
        {
            Assert.Equal(1, Math.ScaleB(actual.Mean[i], -power) / expected.Mean[i], 1e-13);
            Assert.Equal(1, Math.ScaleB(actual.Variance[i], -2 * power) / expected.Variance[i], 1e-13);
            Assert.Equal(1, Math.ScaleB(actual.Quantile(i, 0.95), -power) / expected.Quantile(i, 0.95), 1e-13);
        }
    }

    [Theory]
    [InlineData(512, 0.5)]
    [InlineData(-536, 16)]
    public void ExtremeResponseUnitsPreserveTheIntegratedDensity(int power, double degrees)
    {
        // Multiplying a single response by 2^power divides its density by that factor. Dividing the
        // quadratic by the prior degrees first would overflow or round to zero.
        var x = Rows(1, 1);
        var kernel = Kernels.Constant(1);
        var plain = GaussianProcessRegressors.UnknownScale([kernel], [1], 0, new VarianceScalePrior(degrees, 0.5))
            .Fit(x, [1], cancellationToken: Token);
        var scaled = GaussianProcessRegressors.UnknownScale([kernel], [1], 0,
            new VarianceScalePrior(degrees, Math.ScaleB(0.5, 2 * power)))
            .Fit(x, [Math.ScaleB(1, power)], cancellationToken: Token);
        Assert.Equal(plain.LogMarginalLikelihood - power * Math.Log(2), scaled.LogMarginalLikelihood, 1e-12);
    }

    [Fact]
    public void ThePriorMattersLessWithMoreDataAndMoreWithMoreDegreesOfFreedom()
    {
        // The posterior scale is (ν₀ s₀² + Q) / (ν₀ + n), so its slope in s₀² is ν₀ / (ν₀ + n).
        foreach (var degrees in new double[] { 1, 10, 100 })
        {
            var low = Fit([1.9115], [1], new VarianceScalePrior(degrees, 0.5)).Candidates[0].VarianceScale;
            var high = Fit([1.9115], [1], new VarianceScalePrior(degrees, 2)).Candidates[0].VarianceScale;
            Assert.Equal(degrees / (degrees + 5), (high - low) / 1.5, 1e-13);
        }

        // The log odds of two ranges are -(ν₀ + n) / 2 times the difference of log(ν₀ s₀² + Q). A change in s₀² moves them
        // by at most (ν₀ + n) / 2 × ν₀ Δs₀² × |1/Q₁ - 1/Q₂|, which vanishes with ν₀. An informative prior moves them more.
        foreach (var degrees in new[] { 0.01, 0.1, 1, 10 })
        {
            var a = Fit(s_ranges, s_masses, new VarianceScalePrior(degrees, 0.1));
            var b = Fit(s_ranges, s_masses, new VarianceScalePrior(degrees, 10));
            var total = degrees + 5;
            double[] squares = [.. a.Candidates.Select(candidate => candidate.VarianceScale * total - degrees * 0.1)];
            var moved = LogOdds(b) - LogOdds(a);
            var expected = -0.5 * total * (Math.Log((degrees * 10 + squares[0]) / (degrees * 0.1 + squares[0]))
                - Math.Log((degrees * 10 + squares[1]) / (degrees * 0.1 + squares[1])));
            Assert.Equal(expected, moved, 1e-12);
            Assert.InRange(Math.Abs(moved), 0, 0.5 * total * degrees * 9.9 * Math.Abs(1 / squares[0] - 1 / squares[1]));
        }

        static double LogOdds(UnknownScaleGaussianProcessModel model) =>
            Math.Log(model.Candidates[0].PosteriorMass / model.Candidates[1].PosteriorMass);
    }

    [Fact]
    public void AKernelThatTheDataRuleOutHasNoEffect()
    {
        // Under the first kernel the responses are hundreds of standard deviations from zero.
        var kernels = new[] { Kernels.Exponential(1e-4, 1), Kernels.Exponential(1, 1) };
        var prior = new VarianceScalePrior(1e9, 1);
        var model = GaussianProcessRegressors.UnknownScale(kernels, [0.5, 0.5], 0, prior)
            .Fit(Rows(1, 0, 2, 4), [1, -1, 2], cancellationToken: Token);
        Assert.Equal(0, model.Candidates[0].PosteriorMass);
        Assert.Equal(1, model.Candidates[1].PosteriorMass);
        var only = GaussianProcessRegressors.UnknownScale(kernels[1..], [1], 0, prior)
            .Fit(Rows(1, 0, 2, 4), [1, -1, 2], cancellationToken: Token);
        Assert.Equal(only.LogMarginalLikelihood + Math.Log(0.5), model.LogMarginalLikelihood, 1e-13);
        var query = Rows(1, 1);
        var expected = only.PredictLatent(query, Token);
        var actual = model.PredictLatent(query, Token);
        Assert.Equal(expected.Mean[0], actual.Mean[0]);
        Assert.Equal(expected.Variance[0], actual.Variance[0]);
        Assert.Equal(expected.Quantile(0, 0.9), actual.Quantile(0, 0.9), 1e-15);
        Assert.DoesNotContain(0, model.PredictJointLatent(query, Token).Sample(50, new Philox(2)).Candidates.ToArray());
    }

    [Fact]
    public void TheModelWorksInAPipelineAndInCrossValidation()
    {
        var kernels = s_ranges.Select(range => Kernels.Exponential(1, range)).ToArray();
        var estimator = GaussianProcessRegressors.UnknownScale(kernels, s_masses, Noise, new VarianceScalePrior(3, 1));
        var pipeline = Pipeline.Start(Transforms.Standardize()).Then(estimator);
        var fitted = pipeline.Fit(Rows(2, s_x), s_y, cancellationToken: Token);
        var standardized = fitted.Standardizer.Transform(Rows(2, s_queries));
        Assert.Equal(fitted.Predict(Rows(2, s_queries)), fitted.Model.PredictLatent(standardized, Token).Mean);
        var scores = Validation.CrossValidate(pipeline, Rows(2, s_x), s_y, Splits.KFold(5),
            new FitOptions { Seed = 1 }, Token);
        Assert.Equal(5, scores.Predictions.Count);
    }

    [Fact]
    public void InvalidArgumentsAreRejected()
    {
        var prior = new VarianceScalePrior(3, 1);
        var kernel = Kernels.Exponential(1, 1);
        Assert.Throws<ArgumentOutOfRangeException>("degreesOfFreedom", () => new VarianceScalePrior(0, 1));
        Assert.Throws<ArgumentOutOfRangeException>("degreesOfFreedom", () => new VarianceScalePrior(double.NaN, 1));
        Assert.Throws<ArgumentOutOfRangeException>("degreesOfFreedom", () => new VarianceScalePrior(1e13, 1));
        Assert.Throws<ArgumentOutOfRangeException>("scale", () => new VarianceScalePrior(1, 0));
        Assert.Throws<ArgumentOutOfRangeException>("scale", () => new VarianceScalePrior(1, double.PositiveInfinity));

        Rejects<ArgumentNullException>("kernels", null!, [1], 0, prior);
        Rejects<ArgumentNullException>("kernels", [null!], [1], 0, prior);
        Rejects<ArgumentNullException>("scale", [kernel], [1], 0, null!);
        Rejects<ArgumentException>("kernels", [], [], 0, prior);
        Rejects<ArgumentException>("priorMasses", [kernel], [1, 1], 0, prior);
        Rejects<ArgumentOutOfRangeException>("relativeNoiseVariance", [kernel], [1], -1, prior);
        foreach (var mass in new[] { 0, -1, double.NaN, double.PositiveInfinity })
        {
            Rejects<ArgumentOutOfRangeException>("priorMasses", [kernel], [mass], 0, prior);
        }

        static void Rejects<TException>(string name, Kernel[] kernels, double[] masses, double noise,
            VarianceScalePrior scale) where TException : ArgumentException =>
            Assert.Throws<TException>(name, () => GaussianProcessRegressors.UnknownScale(kernels, masses, noise, scale));

        // One kernel cannot be fitted without noise, because it gives two rows the same value.
        var grid = GaussianProcessRegressors.UnknownScale([kernel, Kernels.Constant(1)], [1, 1], 0, prior);
        var error = Assert.Throws<InvalidOperationException>(() =>
            grid.Fit(Rows(1, 0, 1), [1, 2], cancellationToken: Token));
        Assert.StartsWith("Kernel 1 cannot be fitted.", error.Message, StringComparison.Ordinal);

        var marginals = Fit([1], [1], prior).PredictLatent(Rows(2, s_queries), Token);
        Assert.Equal(4, marginals.Count);
        Assert.Throws<ArgumentOutOfRangeException>("query", () => marginals.Quantile(4, 0.5));
        Assert.Throws<ArgumentOutOfRangeException>("query", () => marginals.GetInterval(-1, 0.5));
        Assert.Throws<ArgumentOutOfRangeException>("probability", () => marginals.Quantile(0, 1));
        Assert.Throws<ArgumentOutOfRangeException>("level", () => marginals.GetInterval(0, 0));
        Assert.Throws<ArgumentException>("value", () => marginals.CumulativeProbability(0, double.NaN));
        Assert.Throws<ArgumentOutOfRangeException>("query", () => marginals.UpperProbability(-1, 0));
        Assert.Throws<ArgumentOutOfRangeException>("query", () => marginals.UpperProbability(4, 0));
        Assert.Throws<ArgumentException>("value", () => marginals.UpperProbability(0, double.NaN));

        var joint = Fit([1], [1], prior).PredictJointLatent(Rows(2, s_queries), Token);
        Assert.Throws<ArgumentOutOfRangeException>("count", () => joint.Sample(0, new Philox(1)));
        Assert.Throws<ArgumentNullException>("random", () => joint.Sample(1, null!));
        var draws = joint.Sample(1, new Philox(1));
        Assert.Throws<ArgumentOutOfRangeException>("index", () => draws.Draw(1).Length);
    }

    private static UnknownScaleGaussianProcessModel Fit(double[] ranges, double[] masses, VarianceScalePrior prior) =>
        GaussianProcessRegressors.UnknownScale([.. ranges.Select(range => Kernels.Exponential(1, range))], masses, Noise,
            prior, LinearTrend.Independent(s_means, s_variances)).Fit(Rows(2, s_x), s_y, cancellationToken: Token);

    // The posterior for each range by dense algebra at a common variance of one, then the integral over that variance.
    private sealed class Quadrature
    {
        private const double Step = 1.0 / 32;
        private readonly double[][] _means;
        private readonly double[][][] _covariances;
        private readonly List<(double Weight, double Variance)>[] _nodes;

        public double[] LogDensities { get; }
        public double[] Masses { get; }
        public double LogDensity { get; }

        public Quadrature(double[] ranges, double[] masses, double degrees, double scale)
        {
            double[][] x = [.. s_x.Chunk(2)];
            double[][] q = [.. s_queries.Chunk(2)];
            var n = x.Length;
            double Trend(double[] a) => s_means[0] + s_means[1] * a[0] + s_means[2] * a[1];
            double[] residual = [.. x.Select((row, i) => s_y[i] - Trend(row))];
            _means = new double[ranges.Length][];
            _covariances = new double[ranges.Length][][];
            _nodes = new List<(double, double)>[ranges.Length];
            LogDensities = new double[ranges.Length];
            for (var c = 0; c < ranges.Length; c++)
            {
                double Covariance(double[] a, double[] b) => s_variances[0] + s_variances[1] * a[0] * b[0]
                    + s_variances[2] * a[1] * b[1]
                    + Math.Exp(-Math.Sqrt(Math.Pow(a[0] - b[0], 2) + Math.Pow(a[1] - b[1], 2)) / ranges[c]);
                var training = Matrix(n, n, (i, j) => Covariance(x[i], x[j]) + (i == j ? Noise : 0));
                var (weights, logDeterminant) = Eliminate(training, residual);
                var square = Dot(weights, residual);
                double[][] cross = [.. q.Select(query => x.Select(row => Covariance(query, row)).ToArray())];
                double[][] solved = [.. cross.Select(row => Solve(training, row))];
                _means[c] = [.. q.Select((query, i) => Trend(query) + Dot(cross[i], weights))];
                _covariances[c] = Matrix(q.Length, q.Length, (i, j) => Covariance(q[i], q[j]) - Dot(cross[i], solved[j]));

                // The prior density of log v, without its constant, is v^(-ν₀/2) exp(-ν₀ s₀² / (2v)).
                double Prior(double v) => -0.5 * degrees * (Math.Log(v) + scale / v);
                double Likelihood(double v) => -0.5 * (n * Math.Log(2 * Math.PI * v) + logDeterminant + square / v);
                var center = Math.Log(scale);
                double[] grid = [.. Enumerable.Range((int)(-12 / Step), (int)((degrees < 1 ? 160 : 60) / Step))
                    .Select(k => Math.Exp(center + k * Step))];
                var constant = grid.Sum(v => Math.Exp(Prior(v) - Prior(scale)));
                var top = grid.Max(v => Prior(v) + Likelihood(v));
                _nodes[c] = [.. grid.Select(v => (Math.Exp(Prior(v) + Likelihood(v) - top), v))];
                var total = _nodes[c].Sum(node => node.Weight);
                LogDensities[c] = Math.Log(total) + top - Math.Log(constant) - Prior(scale);
                _nodes[c] = [.. _nodes[c].Select(node => (node.Weight / total, node.Variance))];
            }

            double[] joint = [.. LogDensities.Select((value, c) => masses[c] * Math.Exp(value))];
            LogDensity = Math.Log(joint.Sum());
            Masses = [.. joint.Select(value => value / joint.Sum())];
        }

        public double Mean(int query) => Average(c => _means[c][query]);

        public double Covariance(int i, int j, bool noisy) => Average(c =>
            _nodes[c].Sum(node => node.Weight * node.Variance) * (_covariances[c][i][j] + (noisy && i == j ? Noise : 0))
            + (_means[c][i] - Mean(i)) * (_means[c][j] - Mean(j)));

        public double Cumulative(int query, double value, bool noisy) =>
            Tail(query, value, noisy, NormalDistribution.Standard.CumulativeProbability);

        public double Upper(int query, double value, bool noisy) =>
            Tail(query, value, noisy, NormalDistribution.Standard.UpperProbability);

        private double Tail(int query, double value, bool noisy, Func<double, double> normal) => Average(c => _nodes[c].Sum(node =>
            node.Weight * normal((value - _means[c][query])
                / Math.Sqrt(node.Variance * (_covariances[c][query][query] + (noisy ? Noise : 0))))));

        // Solves L z = value - mean for the Cholesky factor L of the first rows of v times the unit covariance.
        public double[] Whiten(int c, ReadOnlySpan<double> values, double variance)
        {
            var n = values.Length;
            var factor = Matrix(n, n, (_, _) => 0);
            var z = new double[n];
            for (var i = 0; i < n; i++)
            {
                for (var j = 0; j <= i; j++)
                {
                    var rest = _covariances[c][i][j] - Enumerable.Range(0, j).Sum(k => factor[i][k] * factor[j][k]);
                    factor[i][j] = i == j ? Math.Sqrt(rest) : rest / factor[j][j];
                }

                z[i] = ((values[i] - _means[c][i]) / Math.Sqrt(variance)
                    - Enumerable.Range(0, i).Sum(k => factor[i][k] * z[k])) / factor[i][i];
            }

            return z;
        }

        private double Average(Func<int, double> value) => Masses.Select((mass, c) => mass * value(c)).Sum();
    }
}
