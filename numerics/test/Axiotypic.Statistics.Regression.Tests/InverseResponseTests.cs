// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Numerics.RandomNumbers;
using Axiotypic.Statistics.Modeling;
using static Axiotypic.Statistics.Regression.GlmAssert;

namespace Axiotypic.Statistics.Regression;

public sealed class InverseResponseTests
{
    private const double Infinity = double.PositiveInfinity;

    private static readonly DoseTransform s_root =
        DoseTransform.Custom("square root", Math.Sqrt, w => w * w, w => 2 * w);

    private static readonly DoseTransform s_reciprocal =
        DoseTransform.Custom("reciprocal", dose => 1 / dose, w => 1 / w, w => -1 / (w * w));

    private static ScaledInference FitGroups(Dispersion dispersion, bool interacts = false)
    {
        double[] x = [-2, -1, 0, 1, -2, -1, 0, 1];
        double[] group = [0, 0, 0, 0, 1, 1, 1, 1];
        var builder = new DesignMatrixBuilder().Intercept().Continuous("x", x).Continuous("group", group);
        var design = (interacts ? builder.Interaction("x", "group") : builder).Build();
        var response = Response.Binomial([1, 3, 6, 9, 2, 6, 9, 17], [10, 10, 10, 10, 10, 10, 10, 20]);
        return Glm.Fit(GlmSpec.Create(design, response, MeanLink.Logit, VarianceLaw.Binomial)).GetFitOrThrow().WithDispersion(dispersion);
    }

    // How far the line is from the target, in accepted standard errors. A value of at most one is in the set.
    private static double GetRatio(LinearEstimatePair line, double target, double critical, double w)
    {
        // At a very large dose only the slope matters.
        if (double.IsInfinity(w))
        {
            return Math.Abs(line.Slope) / (critical * Math.Sqrt(line.SlopeVariance));
        }

        var variance = line.InterceptVariance + 2 * w * line.Covariance + w * w * line.SlopeVariance;
        return Math.Abs(line.Intercept + line.Slope * w - target) / (critical * Math.Sqrt(variance));
    }

    [Fact]
    public void EveryLimitIsWhereTheTestChangesItsDecision()
    {
        var random = new Pcg64Dxsm(1062);
        var kinds = new Dictionary<ConfidenceSetKind, int>();
        for (var i = 0; i < 20_000; i++)
        {
            double Draw() => (2 * random.NextDouble() - 1) * Math.Pow(10, Math.Floor(5 * random.NextDouble()) - 2);
            var (first, second) = (Math.Abs(Draw()), Math.Abs(Draw()));
            var line = new LinearEstimatePair(Draw(), Draw(), first * first, 1.98 * (random.NextDouble() - 0.5) * first * second,
                second * second);
            var (target, critical) = (Draw(), 0.5 + 3 * random.NextDouble());
            var set = InverseResponse.Fieller(line, target, critical, DoseTransform.Identity);
            kinds[set.Kind] = kinds.GetValueOrDefault(set.Kind) + 1;

            // Each finite limit solves the equation, and a point on each side of it has the right decision.
            var limits = set.Ranges.SelectMany(range => new[] { range.Lower, range.Upper }).Where(double.IsFinite).Order().ToArray();
            foreach (var limit in limits)
            {
                Assert.Equal(1, GetRatio(line, target, critical, limit), 1e-9);
            }

            double[] probes = limits.Length == 0 ? [-1e3, -1, 0, 1, 1e3]
                : [limits[0] - 1 - Math.Abs(limits[0]), 0.5 * (limits[0] + limits[^1]), limits[^1] + 1 + Math.Abs(limits[^1])];
            foreach (var w in probes)
            {
                var isInside = set.Ranges.Any(range => w >= range.Lower && w <= range.Upper);
                Assert.True(isInside == GetRatio(line, target, critical, w) <= 1, $"Line {i}, transformed dose {w}: {set}");
            }

            // The estimate always agrees with the target.
            var estimate = InverseResponse.Estimate(line, target, DoseTransform.Identity).Dose;
            Assert.Contains(set.Ranges, range => estimate >= range.Lower && estimate <= range.Upper);
            Assert.Equal(set.Kind == ConfidenceSetKind.Interval, Math.Abs(line.Slope) > critical * second);
        }

        // The draws reach every shape that needs no exact equality.
        Assert.All([ConfidenceSetKind.Interval, ConfidenceSetKind.TwoHalfLines, ConfidenceSetKind.All],
            kind => Assert.True(kinds[kind] > 500, $"{kind}: {kinds.GetValueOrDefault(kind)}"));
    }

    [Theory]
    [InlineData(0.1)]
    [InlineData(0.5)]
    [InlineData(0.97)]
    public void ALimitHasThePValueOfTheJointWaldTest(double probability)
    {
        var target = MeanLink.Logit.GetPredictor(probability);
        foreach (var method in new[] { Dispersion.Fixed(1), Dispersion.Pearson })
        {
            foreach (var interacts in new[] { false, true })
            {
                var inference = FitGroups(method, interacts);
                var schema = inference.Fit.Schema;
                Contrast Row(params double[] weights) => Contrast.Linear(schema, weights.AsSpan(0, inference.Fit.Rank));

                // With an interaction, the second group has a slope of its own.
                var line = LinearEstimatePair.From(inference, Row(1, 0, 1, 0), Row(0, 1, 0, 1));
                Assert.Equal(inference.DegreesOfFreedom, line.DegreesOfFreedom);
                foreach (var level in new[] { 0.5, 0.9 })
                {
                    var set = InverseResponse.Fieller(line, target, line.GetCriticalValue(level), DoseTransform.Log);
                    var limits = set.TransformedRanges.SelectMany(range => new[] { range.Lower, range.Upper }).Where(double.IsFinite).ToArray();
                    Assert.NotEmpty(limits);
                    foreach (var w in limits)
                    {
                        Near(1 - level, inference.WaldTest(Row(1, w, 1, w).EqualTo([target])).PValue);
                        var estimate = inference.Estimate(Row(1, w, 1, w))[0];
                        Near(Math.Abs(estimate.Estimate - target) / estimate.StandardError, line.GetCriticalValue(level));
                    }
                }
            }
        }
    }

    internal enum MeanTarget { Low, Middle, High }

    [Fact]
    public void ExactEqualitiesGiveTheLinearAndConstantShapes()
    {
        ConfidenceSet Solve(double intercept, double slope, double first, double joint, double second) =>
            InverseResponse.Fieller(new(intercept, slope, first, joint, second), 0, 2, DoseTransform.Identity);
        void Check(ConfidenceSetKind kind, ConfidenceSet set, params DoseRange[] ranges)
        {
            Assert.Equal(kind, set.Kind);
            Assert.Equal(ranges, set.Ranges);
            Assert.Equal(ranges, set.TransformedRanges);
        }

        // The slope is exactly two standard errors, so the squares cancel. (3 + 2 w)² <= 4 (1 + w²) is 12 w + 5 <= 0.
        Check(ConfidenceSetKind.HalfLine, Solve(3, 2, 1, 0, 1), new DoseRange(-Infinity, -5d / 12));
        Check(ConfidenceSetKind.HalfLine, Solve(-3, 2, 1, 0, 1), new DoseRange(5d / 12, Infinity));
        Check(ConfidenceSetKind.HalfLine, Solve(3, -2, 1, 0, 1), new DoseRange(5d / 12, Infinity));

        // Here the terms in w cancel as well, so only the constants 1 <= 4 and 1 <= 0 remain.
        Check(ConfidenceSetKind.All, Solve(0, 2, 1, 0, 1), new DoseRange(-Infinity, Infinity));
        Check(ConfidenceSetKind.All, Solve(1, 0, 1, 0, 0), new DoseRange(-Infinity, Infinity));
        Check(ConfidenceSetKind.Empty, Solve(3, 0, 1, 0, 0));
        Check(ConfidenceSetKind.Empty, Solve(1, 0, 0, 0, 0));
        Check(ConfidenceSetKind.All, Solve(0, 0, 0, 0, 0), new DoseRange(-Infinity, Infinity));

        // A slope of zero with an uncertain slope: 9 <= 4 (1 + w²).
        var end = Math.Sqrt(5) / 2;
        var two = Solve(3, 0, 1, 0, 1);
        Assert.Equal(ConfidenceSetKind.TwoHalfLines, two.Kind);
        Near([-end, end], [two.Ranges[0].Upper, two.Ranges[1].Lower]);
        Assert.Equal((-Infinity, Infinity), (two.Ranges[0].Lower, two.Ranges[1].Upper));

        // Known coefficients give one dose.
        Check(ConfidenceSetKind.Interval, Solve(3, 2, 0, 0, 0), new DoseRange(-1.5, -1.5));
        Check(ConfidenceSetKind.Interval, Solve(0, 2, 0, 0, 0), new DoseRange(0, 0));

        // A tiny change of the slope turns the half-line into a very long interval or into two ranges.
        var above = Solve(3, 2 + 1e-12, 1, 0, 1);
        Assert.Equal(ConfidenceSetKind.Interval, above.Kind);
        Assert.InRange(above.Ranges[0].Lower, -1e14, -1e12);
        Near(-5d / 12, above.Ranges[0].Upper);
        var below = Solve(3, 2 - 1e-12, 1, 0, 1);
        Assert.Equal(ConfidenceSetKind.TwoHalfLines, below.Kind);
        Near(-5d / 12, below.Ranges[0].Upper);
        Assert.InRange(below.Ranges[1].Lower, 1e12, 1e14);
        Assert.Equal(["Empty", "[-1.5, -1.5]", "(-Infinity, -1.11803] or [1.11803, Infinity)"],
            new[] { Solve(3, 0, 1, 0, 0), Solve(3, 2, 0, 0, 0), two }.Select(set => set.ToString()));
    }

    [Fact]
    public void AZeroSlopeContrastHasNoObservedDoseRange()
    {
        var inference = FitGroups(Dispersion.Pearson);
        var schema = inference.Fit.Schema;
        var line = LinearEstimatePair.From(inference, Contrast.ForColumn(schema.Columns[0]), Contrast.Linear(schema, [0, 0, 0]));
        Assert.Null(line.Observed);
        Assert.Equal(0, line.Slope);
        Assert.Equal(0, line.SlopeVariance);
        Assert.False(InverseResponse.Estimate(line, 0, DoseTransform.Identity).IsIdentified);
    }

    [Theory]
    [InlineData(1000, 300, 500)]
    [InlineData(-1000, -200, -400)]
    [InlineData(-900, 200, 500)]
    public void TheStandardErrorCanFitWhenAnIntermediateProductDoesNot(int target, int slope, int error)
    {
        // With an exact zero intercept, the standard error is |target| times the slope error divided by the squared slope.
        var line = new LinearEstimatePair(0, -Math.ScaleB(1, slope), 0, 0, Math.ScaleB(1, 2 * error));
        var result = InverseResponse.Estimate(line, Math.ScaleB(1, target), DoseTransform.Identity);
        Assert.Equal(Math.ScaleB(1, target + error - 2 * slope), result.TransformedStandardError);
    }

    [Fact]
    public void ASlopeOfZeroHasNoEstimate()
    {
        var flat = new LinearEstimatePair(3, 0, 1, 0, 1);
        var estimate = InverseResponse.Estimate(flat, 1, DoseTransform.Log);
        Assert.False(estimate.IsIdentified);
        Assert.Null(estimate.IsExtrapolated);
        Assert.All([estimate.TransformedDose, estimate.TransformedStandardError, estimate.Dose, estimate.StandardError],
            value => Assert.True(double.IsNaN(value)));
        Assert.False(InverseResponse.Estimate(flat, 3, DoseTransform.Log).IsIdentified);
        foreach (var scale in Enum.GetValues<DoseScale>())
        {
            var set = InverseResponse.Delta(flat, 1, 2, DoseTransform.Log, scale);
            Assert.Equal(ConfidenceSetKind.Unidentified, set.Kind);
            Assert.Empty(set.Ranges);
            Assert.Empty(set.TransformedRanges);
            Assert.Equal("Unidentified", set.ToString());
        }

        // A slope close to zero has a delta interval, although the data exclude no dose.
        var weak = new LinearEstimatePair(1, 0.1, 1, 0, 1);
        Assert.Equal(ConfidenceSetKind.Interval, InverseResponse.Delta(weak, 0, 2, DoseTransform.Identity, DoseScale.Transformed).Kind);
        Assert.Equal(ConfidenceSetKind.All, InverseResponse.Fieller(weak, 0, 2, DoseTransform.Identity).Kind);
    }

    [Fact]
    public void ATransformTurnsEveryLimitIntoADose()
    {
        // The transform changes only the scale of the limits.
        var line = new LinearEstimatePair(-1.5, 1, 0.1, -0.05, 0.05);
        var plain = InverseResponse.Fieller(line, 0, 1, DoseTransform.Identity);
        var (low, high) = plain.Ranges[0];
        Assert.True(low is > 0 and < 1.5 && high > 1.5);
        var log = InverseResponse.Fieller(line, 0, 1, DoseTransform.Log);
        Near([Math.Exp(low), Math.Exp(high)], [log.Ranges[0].Lower, log.Ranges[0].Upper]);
        var root = InverseResponse.Fieller(line, 0, 1, s_root);
        Near([low * low, high * high], [root.Ranges[0].Lower, root.Ranges[0].Upper]);

        // The reciprocal falls, so the limits change places on the scale of the doses but not on the other.
        var falling = InverseResponse.Fieller(line, 0, 1, s_reciprocal);
        Near([1 / high, 1 / low], [falling.Ranges[0].Lower, falling.Ranges[0].Upper]);
        Assert.Equal(plain.Ranges, falling.TransformedRanges);
        Assert.Equal(ConfidenceSetKind.Interval, falling.Kind);
        var estimate = InverseResponse.Estimate(line, 0, s_reciprocal);
        Near([1.5, 1 / 1.5, estimate.TransformedStandardError / 2.25],
            [estimate.TransformedDose, estimate.Dose, estimate.StandardError]);
        var delta = InverseResponse.Delta(line, 0, 1, s_reciprocal, DoseScale.Original);
        Near([estimate.Dose - estimate.StandardError, estimate.Dose + estimate.StandardError], [delta.Ranges[0].Lower, delta.Ranges[0].Upper]);
        Near([1 / delta.Ranges[0].Upper, 1 / delta.Ranges[0].Lower],
            [delta.TransformedRanges[0].Lower, delta.TransformedRanges[0].Upper]);

        // Two ranges are in order on both scales.
        var weak = new LinearEstimatePair(-3, 0.5, 1, 0, 1);
        var two = InverseResponse.Fieller(weak, 0, 2, DoseTransform.Identity);
        var logs = InverseResponse.Fieller(weak, 0, 2, DoseTransform.Log);
        Assert.Equal((ConfidenceSetKind.TwoHalfLines, ConfidenceSetKind.TwoHalfLines), (two.Kind, logs.Kind));
        Assert.Equal((0, Infinity), (logs.Ranges[0].Lower, logs.Ranges[1].Upper));
        Near([Math.Exp(two.Ranges[0].Upper), Math.Exp(two.Ranges[1].Lower)], [logs.Ranges[0].Upper, logs.Ranges[1].Lower]);
        var negated = DoseTransform.Custom("minus log", dose => -Math.Log(dose), w => Math.Exp(-w), w => -Math.Exp(-w));
        var minus = InverseResponse.Fieller(weak, 0, 2, negated);
        Assert.Equal(two.Ranges, minus.TransformedRanges);
        Near([Math.Exp(-two.Ranges[1].Lower), Math.Exp(-two.Ranges[0].Upper)], [minus.Ranges[0].Upper, minus.Ranges[1].Lower]);
    }

    [Fact]
    public void PartsWithoutAPossibleDoseAreLeftOut()
    {
        // A square root is never negative, so only the upper of the two ranges has doses.
        var weak = new LinearEstimatePair(-3, 0.5, 1, 0, 1);
        var both = InverseResponse.Fieller(weak, 0, 2, DoseTransform.Identity).Ranges;
        Assert.True(both[0].Upper < 0 && both[1].Lower > 0);
        var root = InverseResponse.Fieller(weak, 0, 2, s_root);
        Assert.Equal(ConfidenceSetKind.HalfLine, root.Kind);
        Near(both[1].Lower * both[1].Lower, Assert.Single(root.Ranges).Lower);
        Assert.Equal(Infinity, root.Ranges[0].Upper);

        // An interval that crosses zero starts there.
        var crossing = InverseResponse.Fieller(new(-1, 1, 4, 0, 0.01), 0, 1, s_root);
        Assert.Equal((ConfidenceSetKind.HalfLine, 0, 0), (crossing.Kind, crossing.Ranges[0].Lower, crossing.TransformedRanges[0].Lower));

        // This line reaches the target only at a negative square root.
        var negative = new LinearEstimatePair(3, 1, 0.01, 0, 0.01);
        var estimate = InverseResponse.Estimate(negative, 0, s_root);
        Near(-3, estimate.TransformedDose);
        Assert.True(estimate.TransformedStandardError > 0);
        Assert.True(!estimate.IsIdentified && double.IsNaN(estimate.Dose) && double.IsNaN(estimate.StandardError));
        Assert.Equal(ConfidenceSetKind.Empty, InverseResponse.Fieller(negative, 0, 1, s_root).Kind);
        Assert.Equal(ConfidenceSetKind.Unidentified, InverseResponse.Delta(negative, 0, 1, s_root, DoseScale.Transformed).Kind);
        Assert.Equal(ConfidenceSetKind.Unidentified, InverseResponse.Delta(negative, 0, 1, s_root, DoseScale.Original).Kind);

        // The delta interval of a log dose can reach below zero on the scale of the doses only.
        var log = new LinearEstimatePair(0, 1, 1, 0, 0);
        var original = InverseResponse.Delta(log, 0, 2, DoseTransform.Log, DoseScale.Original);
        Assert.Equal((ConfidenceSetKind.HalfLine, new DoseRange(0, 3)), (original.Kind, original.Ranges[0]));
        Assert.Equal(new DoseRange(-Infinity, Math.Log(3)), original.TransformedRanges[0]);
        Assert.Equal("(0, 3]", original.ToString());
        var transformed = InverseResponse.Delta(log, 0, 2, DoseTransform.Log, DoseScale.Transformed);
        Assert.Equal(ConfidenceSetKind.Interval, transformed.Kind);
        Near([Math.Exp(-2), Math.Exp(2)], [transformed.Ranges[0].Lower, transformed.Ranges[0].Upper]);
        Assert.Equal(ConfidenceSetKind.All,
            InverseResponse.Delta(new(0, 1, 1, 0, 0), 0, 2, DoseTransform.Custom("logit", p => Math.Log(p / (1 - p)),
                w => 1 / (1 + Math.Exp(-w)), w => Math.Exp(-w) / Math.Pow(1 + Math.Exp(-w), 2), 0, 1), DoseScale.Original).Kind);
    }

    [Fact]
    public void ALineIsKnownFromAFit()
    {
        var inference = FitGroups(Dispersion.Pearson);
        var schema = inference.Fit.Schema;
        var line = LinearEstimatePair.From(inference, Contrast.Linear(schema, [1, 0, 1]), Contrast.ForTerm(schema.Term("x")));
        var coefficients = inference.Fit.Coefficients;
        var covariance = inference.Covariance;
        Near(coefficients[0] + coefficients[2], line.Intercept);
        Near(coefficients[1], line.Slope);
        Near(covariance[0, 0] + 2 * covariance[0, 2] + covariance[2, 2], line.InterceptVariance);
        Near(covariance[0, 1] + covariance[2, 1], line.Covariance);
        Near(covariance[1, 1], line.SlopeVariance);
        Assert.Equal((5, new DoseRange(-2, 1)), (line.DegreesOfFreedom, line.Observed));

        // Only the coefficient of one numeric column says which doses there were.
        Assert.Null(LinearEstimatePair.From(inference, Contrast.Linear(schema, [1, 0, 1]), Contrast.Linear(schema, [0, 2, 0])).Observed);
        Assert.Null(LinearEstimatePair.From(inference, Contrast.Linear(schema, [1, 0, 1]), Contrast.Linear(schema, [0, 1, 1])).Observed);
        Assert.Throws<ArgumentException>("inference", () => LinearEstimatePair.From(inference));

        // A row without observations is not data.
        var design = new DesignMatrixBuilder().Continuous("x", [1d, 2, 3, 4, 50]).Intercept().Build();
        var spec = GlmSpec.Create(design, Response.Gaussian([1d, 3, 4, 8, 0]), MeanLink.Identity, VarianceLaw.Constant,
            weights: ObservationWeights.Frequency([1, 1, 1, 1, 0]));
        var gaussian = LinearEstimatePair.From(Glm.Fit(spec).GetFitOrThrow().WithDispersion(Dispersion.Pearson));
        Near([-1.5, 2.2], [gaussian.Intercept, gaussian.Slope]);
        Assert.Equal((2, new DoseRange(1, 4)), (gaussian.DegreesOfFreedom, gaussian.Observed));
        Assert.False(InverseResponse.Estimate(gaussian, 6, DoseTransform.Identity).IsExtrapolated);
        Assert.True(InverseResponse.Estimate(gaussian, 9, DoseTransform.Identity).IsExtrapolated);
        Assert.True(InverseResponse.Estimate(gaussian, 0, DoseTransform.Identity).IsExtrapolated);
        Near(new Distributions.StudentTDistribution(2).UpperQuantile(0.05), gaussian.GetCriticalValue(0.9));
        Near(1.959963984540054, new LinearEstimatePair(0, 1, 1, 0, 1).GetCriticalValue());
    }

    [Fact]
    public void VeryLargeAndVerySmallNumbersGiveTheSameSet()
    {
        var expected = InverseResponse.Fieller(new(-1, 2, 0.5, -0.1, 0.25), 0.5, 1.5, DoseTransform.Identity).Ranges[0];
        foreach (var (first, second) in new[] { (300, 300), (-250, 200), (250, -200), (-300, -300), (0, 400) })
        {
            // Both parts of the line have units, and the dose has the unit of the first divided by that of the second.
            var (one, two) = (Math.ScaleB(1, first), Math.ScaleB(1, second));
            var line = new LinearEstimatePair(-one, 2 * two, 0.5 * one * one, -0.1 * one * two, 0.25 * two * two);
            var actual = InverseResponse.Fieller(line, 0.5 * one, 1.5, DoseTransform.Identity).Ranges[0];
            Assert.Equal((Math.ScaleB(expected.Lower, first - second), Math.ScaleB(expected.Upper, first - second)),
                (actual.Lower, actual.Upper));
        }

        // The interval is so short that a difference of squares would lose half of its digits.
        var narrow = InverseResponse.Fieller(new(-1000, 1, 1e-12, 0, 0), 0, 2, DoseTransform.Identity).Ranges[0];
        Assert.Equal(2e-6, narrow.Upper - 1000, 1e-12);
        Assert.Equal(2e-6, 1000 - narrow.Lower, 1e-12);
    }

    [Fact]
    public void ImpossibleNumbersThrow()
    {
        Assert.Throws<ArgumentOutOfRangeException>("intercept", () => new LinearEstimatePair(double.NaN, 1, 1, 0, 1));
        Assert.Throws<ArgumentOutOfRangeException>("slope", () => new LinearEstimatePair(1, Infinity, 1, 0, 1));
        Assert.Throws<ArgumentOutOfRangeException>("interceptVariance", () => new LinearEstimatePair(1, 1, -1, 0, 1));
        Assert.Throws<ArgumentOutOfRangeException>("slopeVariance", () => new LinearEstimatePair(1, 1, 1, 0, double.NaN));
        Assert.Throws<ArgumentOutOfRangeException>("covariance", () => new LinearEstimatePair(1, 1, 1, double.NaN, 1));
        Assert.Throws<ArgumentException>("covariance", () => new LinearEstimatePair(1, 1, 1, 1.001, 1));
        Assert.Throws<ArgumentException>("covariance", () => new LinearEstimatePair(1, 1, 0, 0.1, 1));
        Assert.Throws<ArgumentOutOfRangeException>("degreesOfFreedom", () => new LinearEstimatePair(1, 1, 1, 0, 1, 0));
        Assert.Throws<ArgumentException>("observed", () => new LinearEstimatePair(1, 1, 1, 0, 1, observed: new(2, 1)));

        // Rounding of a published covariance is allowed.
        Assert.Equal(1.000000001, new LinearEstimatePair(1, 1, 1, 1.000000001, 1).Covariance);

        var line = new LinearEstimatePair(1, 1, 1, 0, 1);
        var log = DoseTransform.Log;
        Assert.Throws<ArgumentNullException>("estimates", () => InverseResponse.Estimate(null!, 0, log));
        Assert.Throws<ArgumentNullException>("transform", () => InverseResponse.Estimate(line, 0, null!));
        Assert.Throws<ArgumentOutOfRangeException>("targetOnLinkScale", () => InverseResponse.Estimate(line, double.NaN, log));
        Assert.Throws<ArgumentOutOfRangeException>("targetOnLinkScale", () => InverseResponse.Fieller(line, Infinity, 2, log));
        foreach (var critical in new[] { 0, -1, double.NaN, Infinity })
        {
            Assert.Throws<ArgumentOutOfRangeException>("criticalValue", () => InverseResponse.Fieller(line, 0, critical, log));
            Assert.Throws<ArgumentOutOfRangeException>("criticalValue",
                () => InverseResponse.Delta(line, 0, critical, log, DoseScale.Original));
        }

        Assert.Throws<ArgumentOutOfRangeException>("scale", () => InverseResponse.Delta(line, 0, 2, log, (DoseScale)2));
        Assert.Throws<ArgumentOutOfRangeException>("level", () => line.GetCriticalValue(1));
        Assert.Throws<OverflowException>(() => InverseResponse.Fieller(new(1e308, 1, 1, 0, 1), -1e308, 2, log));
        Assert.Throws<OverflowException>(() => InverseResponse.Fieller(new(1, 1, 1e300, 0, 1), 0, 1e200, log));

        // A probability of zero or one has no target.
        Assert.Throws<ArgumentOutOfRangeException>("mean", () => MeanLink.Logit.GetPredictor(1));
        Assert.Throws<ArgumentOutOfRangeException>("mean", () => MeanLink.Probit.GetPredictor(1.5));

        var inference = FitGroups(Dispersion.Fixed(1));
        var (row, foreign) = (Contrast.ForColumn(inference.Fit.Schema.Columns[1]),
            Contrast.ForColumn(FitGroups(Dispersion.Fixed(1), interacts: true).Fit.Schema.Columns[1]));
        Assert.Throws<ArgumentNullException>("inference", () => LinearEstimatePair.From(null!));
        Assert.Throws<ArgumentNullException>("intercept", () => LinearEstimatePair.From(inference, null!, row));
        Assert.Throws<ArgumentException>("intercept", () => LinearEstimatePair.From(inference, foreign, row));
        Assert.Throws<ArgumentException>("slope", () => LinearEstimatePair.From(inference, row, Contrast.Stack(row, row)));
    }

    [Fact]
    public void ADoseTransformMustRiseOrFall()
    {
        Assert.Equal(["identity", "log", "square root"], new[] { DoseTransform.Identity, DoseTransform.Log, s_root }.Select(t => t.ToString()));
        Near(Math.Log(3), DoseTransform.Log.Transform(3));
        Near(3, DoseTransform.Log.GetDose(Math.Log(3)));
        Assert.True(double.IsNaN(DoseTransform.Log.Transform(double.NaN)) && double.IsNaN(DoseTransform.Log.GetDose(double.NaN)));
        Assert.Equal((0, Infinity), (s_root.LowestDose, s_root.HighestDose));
        Assert.Equal((0, 0), (s_root.Transform(0), s_root.GetDose(0)));
        Assert.Throws<ArgumentOutOfRangeException>("dose", () => DoseTransform.Log.Transform(0));
        Assert.Throws<ArgumentOutOfRangeException>("dose", () => DoseTransform.Log.Transform(-1));
        Assert.Throws<ArgumentOutOfRangeException>("transformed", () => s_root.GetDose(-1));
        Assert.Throws<ArgumentOutOfRangeException>("transformed", () => DoseTransform.Log.GetDose(Infinity));

        static double Same(double value) => value;
        Assert.Throws<ArgumentException>("name", () => DoseTransform.Custom(" ", Same, Same, Same));
        Assert.Throws<ArgumentNullException>("transform", () => DoseTransform.Custom("x", null!, Same, Same));
        Assert.Throws<ArgumentNullException>("dose", () => DoseTransform.Custom("x", Same, null!, Same));
        Assert.Throws<ArgumentNullException>("derivative", () => DoseTransform.Custom("x", Same, Same, null!));
        Assert.Throws<ArgumentException>("lowestDose", () => DoseTransform.Custom("x", Same, Same, Same, 2, 2));
        Assert.Throws<ArgumentException>("lowestDose", () => DoseTransform.Custom("x", Same, Same, Same, double.NaN));

        // A square has the same value at -1 and 1, and a sine has no value at infinity.
        Assert.Throws<ArgumentException>("transform", () => DoseTransform.Custom("square", dose => dose * dose, Math.Sqrt, Same, -1, 1));
        Assert.Throws<ArgumentException>("transform", () => DoseTransform.Custom("sine", Math.Sin, Math.Asin, Same));

        // A square also falls and rises between -1 and 2. Doses then come back in the wrong order or outside the limits.
        var square = DoseTransform.Custom("square", dose => dose * dose, w => -Math.Sqrt(w), w => 1 / (2 * Math.Sqrt(w)), -1, 2);
        Assert.Throws<InvalidOperationException>(() => square.Transform(0.5));
        var line = new LinearEstimatePair(-2, 1, 0.1, 0, 0);
        Assert.Throws<InvalidOperationException>(() => InverseResponse.Fieller(line, 0, 1, square));
        var wrong = DoseTransform.Custom("wrong", Same, w => -w, _ => 1, double.NegativeInfinity);
        Assert.Throws<InvalidOperationException>(() => InverseResponse.Fieller(line, 0, 1, wrong));
        var broken = DoseTransform.Custom("broken", Same, Same, _ => double.NaN, double.NegativeInfinity);
        Assert.Throws<InvalidOperationException>(() => InverseResponse.Estimate(line, 0, broken));

        // An exception from a function reaches the caller.
        var throwing = DoseTransform.Custom("throws", Same, _ => throw new NotSupportedException(), Same);
        Assert.Throws<NotSupportedException>(() => throwing.GetDose(1));
    }
}
