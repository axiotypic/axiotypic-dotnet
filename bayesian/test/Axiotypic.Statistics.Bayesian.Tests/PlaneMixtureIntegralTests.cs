// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Numerics.RandomNumbers;
using Axiotypic.Statistics.Distributions;

namespace Axiotypic.Statistics.Bayesian;

/// <summary>Checks integrals of mixtures over the plane against sums of normal integrals.</summary>
/// <remarks>
/// Both variables have a standard normal prior. Each row has a reading with mean <c>x + slope * y</c> and noise that is a
/// mixture of normals, or of Student t distributions if a part has degrees of freedom.
/// </remarks>
public sealed class PlaneMixtureIntegralTests
{
    internal readonly record struct Part(double Weight, double Shift, double Deviation, double Freedom = double.PositiveInfinity)
    {
        internal double LogDensity(double rest)
        {
            var z = (rest - Shift) / Deviation;
            return Math.Log(Weight / Deviation) + (double.IsInfinity(Freedom) ? -0.5 * ((z * z) + s_logTwoPi)
                : new StudentTDistribution(Freedom).LogDensity(z));
        }
    }

    internal readonly record struct Row(double Slope, double Reading, Part[] Parts);

    private static readonly double s_logTwoPi = Math.Log(2 * Math.PI);
    private static readonly PlaneFrame s_prior = PlaneFrame.Normal(0, 0, 1, 1, 0);

    private static Part[] PreciseAndCoarse(double precise) => [new(0.5, 0, precise), new(0.5, 0, 1)];

    // An instrument that can slip by any whole number of notches. The likelihood is then a row of equal peaks that run into
    // each other, and it ripples by about 1%.
    internal static Part[] Notches(double notch)
    {
        var count = (int)Math.Ceiling(9 / notch);
        return [.. Enumerable.Range(-count, (2 * count) + 1).Select(slip => new Part(1.0 / ((2 * count) + 1), slip * notch, notch / 2))];
    }

    private static PlaneMixtureIntegral Integrate(Row[] rows, PlaneFrame start)
    {
        var integral = new PlaneMixtureIntegral([.. rows.Select(row => row.Parts.Length)]);
        Run(integral, rows, start);
        return integral;
    }

    private static void Run(PlaneMixtureIntegral integral, Row[] rows, PlaneFrame start)
    {
        var shares = new double[rows.Sum(row => row.Parts.Length)];
        var logs = new double[shares.Length];
        integral.Start(start, s_prior);
        while (integral.IsActive)
        {
            var value = (-0.5 * ((integral.X * integral.X) + (integral.Y * integral.Y))) - s_logTwoPi;
            var next = 0;
            for (var r = 0; r < rows.Length; r++)
            {
                var row = rows[r];
                var own = shares.AsSpan(next, row.Parts.Length);
                for (var p = 0; p < own.Length; p++)
                {
                    own[p] = row.Parts[p].LogDensity(row.Reading - integral.X - (row.Slope * integral.Y));
                }

                own.CopyTo(logs.AsSpan(next));
                var total = LogSum(own);
                foreach (ref var share in own)
                {
                    share -= total;
                }

                (value, next) = (value + total, next + own.Length);
            }

            integral.Add(value, shares, logs);
        }
    }

    private static double LogSum(ReadOnlySpan<double> logs)
    {
        var highest = double.NegativeInfinity;
        foreach (var log in logs)
        {
            highest = Math.Max(highest, log);
        }

        var sum = 0.0;
        foreach (var log in logs)
        {
            sum += Math.Exp(log - highest);
        }

        return highest + Math.Log(sum);
    }

    /// <summary>Returns the logarithm of the integral.</summary>
    /// <remarks>
    /// Suppose we knew which part each reading comes from. Then the integral is that of a normal density, so this adds up
    /// every choice of parts. The two priors are two more readings of zero. The determinant of the precision is a sum over
    /// pairs of readings, and the squares that the best fit leaves are a sum over triples. No term is negative, so the result
    /// is accurate for any width.
    /// </remarks>
    internal static double ClosedForm(Row[] rows)
    {
        (double First, double Second, double Reading, double Precision)[] all =
            [(1, 0, 0, 1), (0, 1, 0, 1), .. rows.Select(row => (1.0, row.Slope, 0.0, 0.0))];
        var logs = new List<double>();
        Choose(0, 0);
        return LogSum([.. logs]);

        void Choose(int next, double logScale)
        {
            if (next < rows.Length)
            {
                foreach (var part in rows[next].Parts)
                {
                    all[next + 2].Reading = rows[next].Reading - part.Shift;
                    all[next + 2].Precision = 1 / (part.Deviation * part.Deviation);
                    Choose(next + 1, logScale + Math.Log(part.Weight / part.Deviation) - (0.5 * s_logTwoPi));
                }

                return;
            }

            var (determinant, squares) = (0.0, 0.0);
            for (var i = 0; i < all.Length; i++)
            {
                for (var j = i + 1; j < all.Length; j++)
                {
                    var both = all[i].Precision * all[j].Precision;
                    var cross = Cross(i, j);
                    determinant += both * cross * cross;
                    for (var k = j + 1; k < all.Length; k++)
                    {
                        var miss = (all[k].Reading * cross) - (all[j].Reading * Cross(i, k)) + (all[i].Reading * Cross(j, k));
                        squares += both * all[k].Precision * miss * miss;
                    }
                }
            }

            logs.Add(logScale - (0.5 * ((squares / determinant) + Math.Log(determinant))));
        }

        double Cross(int i, int j) => (all[i].First * all[j].Second) - (all[j].First * all[i].Second);
    }

    /// <summary>Returns the logarithm of the integral for one or two rows with any parts.</summary>
    /// <remarks>
    /// The means of the rows take the place of the two variables. For each part, the points for a mean are at a distance of
    /// s sinh(v) from its top, with equal steps of v. So they are close together at the top and also reach the far tails.
    /// </remarks>
    internal static double AddUpPoints(params Row[] rows)
    {
        const double Step = 0.06;
        var points = Array.ConvertAll(rows, row => row.Parts.SelectMany(part =>
        {
            var count = (int)Math.Ceiling(Math.Asinh(20 / part.Deviation) / Step);
            return Enumerable.Range(-count, (2 * count) + 1).Select(i =>
            {
                var rest = part.Shift + (part.Deviation * Math.Sinh(i * Step));
                return (Mean: row.Reading - rest, Weight: Math.Exp(part.LogDensity(rest)) * part.Deviation * Math.Cosh(i * Step) * Step);
            });
        }).ToArray());
        if (rows is [var only])
        {
            var variance = 1 + (only.Slope * only.Slope);
            return Math.Log(points[0].Sum(point => point.Weight * Math.Exp(-0.5 * point.Mean * point.Mean / variance)))
                - (0.5 * (s_logTwoPi + Math.Log(variance)));
        }

        var difference = rows[1].Slope - rows[0].Slope;
        return Math.Log(points[0].Sum(one => one.Weight * points[1].Sum(two =>
        {
            var y = (two.Mean - one.Mean) / difference;
            var x = one.Mean - (rows[0].Slope * y);
            return two.Weight * Math.Exp(-0.5 * ((x * x) + (y * y)));
        }))) - s_logTwoPi - Math.Log(Math.Abs(difference));
    }

    private static void CheckFromManyStarts(Row[] rows, int starts, double tolerance) =>
        CheckFromManyStarts(rows, ClosedForm(rows), starts, tolerance);

    // The starts are random draws from the prior, so most of them are not near a narrow peak.
    private static void CheckFromManyStarts(Row[] rows, double expected, int starts, double tolerance)
    {
        var random = new Philox(1721);
        PlaneFrame[] all = [.. Enumerable.Range(0, starts).Select(_ => PlaneFrame.Normal(NormalDistribution.Standard.Sample(random),
            NormalDistribution.Standard.Sample(random), 0.8, 0.8, -0.3))];
        Parallel.ForEach(all, start =>
        {
            var integral = Integrate(rows, start);
            Assert.True(integral.IsSettled, $"The integral from ({start.X}, {start.Y}) did not settle.");
            Assert.Equal(expected, integral.Value, tolerance);
            Assert.InRange(integral.Evaluations, 1, PlaneMixtureIntegral.MaximumEvaluations);
        });
    }

    [Theory]
    [InlineData(0.05)]
    [InlineData(0.01)]
    [InlineData(1e-3)]
    [InlineData(1e-5)]
    [InlineData(1e-8)]
    public void ANarrowRidgeOfAMixtureIsNotMissed(double precise)
    {
        foreach (var reading in (double[])[0, 1, 2])
        {
            CheckFromManyStarts([new(1, reading, PreciseAndCoarse(precise))], starts: 40, tolerance: 1e-6);
        }
    }

    // Each narrow part is a ridge along a line. The peak where both rows take their narrow part is narrow in every
    // direction. A lattice that fits one ridge has long steps along it, which can pass over the other one.
    [Theory]
    [InlineData(0.05)]
    [InlineData(0.01)]
    [InlineData(1e-3)]
    [InlineData(1e-4)]
    public void ACrossingOfTwoNarrowRidgesIsNotMissed(double precise)
    {
        foreach (var reading in (double[])[0, 1])
        {
            CheckFromManyStarts([new(0, reading, PreciseAndCoarse(precise)), new(1, reading, PreciseAndCoarse(precise))],
                starts: 40, tolerance: 1e-6);
        }
    }

    // Both readings come from the precise part, or both from the one with a bias. Each of those peaks is almost zero at
    // the other one. A change of one row alone lowers the function everywhere, so no search for one part finds the other peak.
    [Fact]
    public void TwoNarrowPartsThatOnlyFitTogetherAreNotMissed()
    {
        Part[] parts = [new(0.6, 0, 1e-4), new(0.4, 3.1, 0.35)];
        CheckFromManyStarts([new(-0.1, 3.4, parts), new(0.1, 3.5, parts)], starts: 40, tolerance: 1e-6);
    }

    // Away from its top, a narrow part with long tails looks like a wide one. A search that climbs from the lattice finds
    // the peak of the wide part instead.
    [Theory]
    [InlineData(1e-3)]
    [InlineData(1e-5)]
    [InlineData(1e-8)]
    public void ANarrowRidgeWithLongTailsIsNotMissed(double precise)
    {
        foreach (var reading in (double[])[0, 1, 2])
        {
            Row row = new(0.7, reading, [new(0.3, 0, precise, Freedom: 5), new(0.7, 0, 1)]);
            CheckFromManyStarts([row], AddUpPoints(row), starts: 40, tolerance: 1e-6);
        }
    }

    // The prior makes the wide part highest far from the ridge. The search for the ridge then has to go nearly as far as it can.
    [Theory]
    [InlineData(3)]
    [InlineData(4.2)]
    [InlineData(5)]
    public void ADistantRidgeWithLongTailsIsNotMissed(double reading)
    {
        Row row = new(1, reading, [new(0.5, 0, 1e-5, 5), new(0.5, reading, 10)]);
        var integral = Integrate([row], s_prior);
        Assert.True(integral.IsSettled);
        Assert.Equal(AddUpPoints(row), integral.Value, 1e-6);
    }

    [Fact]
    public void ACrossingOfTwoRidgesWithLongTailsIsNotMissed()
    {
        Part[] parts = [new(0.3, 0, 0.002, Freedom: 8), new(0.7, 0, 1)];
        Row[] rows = [new(-0.5, 0.4, parts), new(0.7, 1.1, parts)];
        CheckFromManyStarts(rows, AddUpPoints(rows), starts: 40, tolerance: 1e-6);
    }

    // With two degrees of freedom, the tails are so long that a lattice for the narrow top needs too many points.
    [Fact]
    public void ANarrowRidgeWithVeryLongTailsDoesNotSettle()
    {
        Row row = new(0.7, 1, [new(0.3, 0, 1e-5, Freedom: 2), new(0.7, 0, 1)]);
        var random = new Philox(1721);
        for (var i = 0; i < 20; i++)
        {
            var start = PlaneFrame.Normal(NormalDistribution.Standard.Sample(random), NormalDistribution.Standard.Sample(random), 0.8, 0.8, -0.3);
            var integral = Integrate([row], start);
            Assert.False(integral.IsSettled);
            Assert.True(double.IsNaN(integral.Value));
        }
    }

    // Each reading has two precise parts, and a lattice for the peak of one of them sees nothing of the other. The parts that
    // it does see must decide whether a split saves points. Otherwise the first few lattices can use up the limit.
    [Fact]
    public void APartThatTheLatticeDoesNotSeeDoesNotStopASplit()
    {
        Part[] parts = [new(0.3, 0.4, 0.002), new(0.3, -1.1, 0.01), new(0.4, 0, 1)];
        Row[] rows = [new(-0.5, 0.2, parts), new(1, 0.7, parts)];
        var expected = ClosedForm(rows);
        var random = new Philox(1721);
        for (var i = 0; i < 400; i++)
        {
            var start = PlaneFrame.Normal(NormalDistribution.Standard.Sample(random), NormalDistribution.Standard.Sample(random), 0.6, 0.7, 0);
            var integral = Integrate(rows, start);
            Assert.True(integral.IsSettled);
            Assert.Equal(expected, integral.Value, 1e-6);
            Assert.InRange(integral.Evaluations, 1, PlaneMixtureIntegral.MaximumEvaluations / 2);
        }
    }

    // The two narrow parts together have long tails in four directions, so an integral for only those parts needs too many
    // points. One lattice for all parts needs fewer, so this must try without a split.
    [Theory]
    [InlineData(1.45, 0.18)]
    [InlineData(1.25, -0.59)]
    [InlineData(0.6, -1)]
    public void AFailureAfterASplitLeadsToAnAttemptWithoutOne(double x, double y)
    {
        Part[] parts = [new(0.07, 0, 0.1, Freedom: 2), new(0.93, 0, 1)];
        Row[] rows = [new(-0.5, 1.6, parts), new(0.7, 1.2, parts)];
        var integral = Integrate(rows, PlaneFrame.Normal(x, y, 0.57, 0.86, -0.14));
        Assert.True(integral.IsSettled);
        Assert.Equal(AddUpPoints(rows), integral.Value, 1e-6);
    }

    // At some of these spacings the ripple fits the lattice, and so the coarser ones in it. The sums then agree, but see only
    // the tops of the ripple.
    [Theory]
    [InlineData(0)]
    [InlineData(0.5)]
    [InlineData(1)]
    public void ARippleThatFitsTheLatticeIsNotMissed(double slope)
    {
        for (var i = 0; i < 12; i++)
        {
            CheckFromManyStarts([new(slope, 0, Notches(0.24 + (0.02 * i)))], starts: 4, tolerance: 1e-5);
        }
    }

    // This ripple gives nearly the same error in the second place too, from about one start in six.
    [Fact]
    public void ARippleThatNearlyFitsTwoPlacesIsNotMissed() =>
        CheckFromManyStarts([new(1, 0, Notches(0.18))], starts: 60, tolerance: 1e-5);

    // Four of the six readings are close to a line and two are far from it, which is the usual reason for a mixture. The cost
    // must stay well below that of a single lattice for the narrowest part.
    [Theory]
    [InlineData(0.5, 2, 4_000)]
    [InlineData(0.1, 10, 12_000)]
    [InlineData(0.03, 30, 40_000)]
    public void OutliersNeedNoMorePointsThanTheirLimit(double deviation, double ratio, int mostPoints)
    {
        Part[] parts = [new(0.95, 0, deviation), new(0.05, 0, ratio * deviation)];
        double[] errors = [0.4, -1.1, 0.2, 0.9 * ratio, -0.3, -1.4 * ratio];
        Row[] rows = [.. errors.Select((error, i) =>
        {
            var slope = -1 + (0.4 * i);
            return new Row(slope, 0.7 - (0.5 * slope) + (deviation * error), parts);
        })];
        var integral = Integrate(rows, PlaneFrame.Normal(0.7, -0.5, deviation, deviation, 0));
        Assert.True(integral.IsSettled);
        Assert.Equal(ClosedForm(rows), integral.Value, 1e-6);
        Assert.InRange(integral.Evaluations, 1, mostPoints);
    }

    [Fact]
    public void AFunctionWithoutMixturesGivesTheSameAsAPlaneIntegral()
    {
        var both = new PlaneMixtureIntegral([]);
        var plain = new PlaneIntegral();
        both.Start(s_prior, s_prior);
        plain.Start(s_prior, s_prior);
        while (plain.IsActive || plain.Continue())
        {
            Assert.True(both.IsActive);
            Assert.Equal((plain.X, plain.Y), (both.X, both.Y));
            var value = -Math.Pow(plain.X, 4) - Math.Exp(plain.Y - (0.5 * plain.X)) - (0.5 * plain.Y * plain.Y);
            plain.Add(value);
            both.Add(value, [], []);
        }

        Assert.False(both.IsActive);
        Assert.True(both.IsSettled);
        Assert.Equal(plain.Value, both.Value);
        Assert.Equal(plain.Evaluations, both.Evaluations);
    }

    // A part can be impossible for a reading, such as extra zeros for a count of three.
    [Fact]
    public void APartThatIsAlwaysZeroChangesNothing()
    {
        Row[] rows = [new(0, 1, PreciseAndCoarse(0.01)), new(1, 1, PreciseAndCoarse(0.01))];
        var start = PlaneFrame.Normal(0.4, 0.2, 1, 1, 0);
        var expected = Integrate(rows, start);
        // The same function, with a third part of zero in each mixture.
        var integral = new PlaneMixtureIntegral([3, 3]);
        var inner = new PlaneMixtureIntegral([2, 2]);
        inner.Start(start, s_prior);
        integral.Start(start, s_prior);
        var own = new double[4];
        var logs = new double[4];
        while (inner.IsActive)
        {
            Assert.Equal((inner.X, inner.Y), (integral.X, integral.Y));
            var value = (-0.5 * ((inner.X * inner.X) + (inner.Y * inner.Y))) - s_logTwoPi;
            for (var r = 0; r < 2; r++)
            {
                for (var p = 0; p < 2; p++)
                {
                    var z = (1 - inner.X - (r * inner.Y)) / rows[r].Parts[p].Deviation;
                    own[(2 * r) + p] = (-0.5 * ((z * z) + s_logTwoPi)) + Math.Log(0.5 / rows[r].Parts[p].Deviation);
                }

                own.AsSpan(2 * r, 2).CopyTo(logs.AsSpan(2 * r));
                var total = LogSum(own.AsSpan(2 * r, 2));
                value += total;
                own[2 * r] -= total;
                own[(2 * r) + 1] -= total;
            }

            inner.Add(value, own, logs);
            integral.Add(value, [own[0], double.NegativeInfinity, own[1], own[2], own[3], double.NegativeInfinity],
                [logs[0], double.NegativeInfinity, logs[1], logs[2], logs[3], double.NegativeInfinity]);
        }

        Assert.True(integral.IsSettled);
        Assert.Equal(expected.Value, integral.Value);
    }

    [Fact]
    public void OneInstanceCanIntegrateAgain()
    {
        // The middle integral has narrow parts and needs several lattices.
        Row[][] functions = [Function(0.5), Function(0.001), Function(0.5)];
        var integral = new PlaneMixtureIntegral([2, 2]);
        var values = new double[3];
        for (var i = 0; i < 3; i++)
        {
            Run(integral, functions[i], s_prior);
            Assert.True(integral.IsSettled);
            Assert.Equal(ClosedForm(functions[i]), integral.Value, 1e-6);
            values[i] = integral.Value;
        }

        Assert.Equal(values[0], values[2]);

        static Row[] Function(double precise) => [new(0, 0.3, PreciseAndCoarse(precise)), new(1, 1, PreciseAndCoarse(precise))];
    }
}
