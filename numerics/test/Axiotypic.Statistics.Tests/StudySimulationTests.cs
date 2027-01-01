// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Content;
using Axiotypic.Numerics.RandomNumbers;
using Axiotypic.Statistics.Distributions;

namespace Axiotypic.Statistics;

/// <summary>
/// Checks simulated studies against the exact power of the same tests, and checks what a report says when studies fail or the
/// run is canceled. Effects are in units of a standard deviation of one unless a test says otherwise.
/// </summary>
public sealed class StudySimulationTests
{
    private static readonly NormalDistribution s_standard = NormalDistribution.Standard;

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public void ARateMatchesTheExactPowerOfTheTestThatRan()
    {
        const int Studies = 100_000;
        var report = Assert.Single(StudySimulation.Run([5], Studies, seed: 1, TwoGroups(0.2),
            (data, _, _) => (Equal: PValue(data, equalVariances: true), Welch: PValue(data, equalVariances: false)),
            cancellationToken: Token));

        var exact = PlannedTTest.TwoSample(1).GetPower(5, 0.2);
        var allowed = 4 * Math.Sqrt(exact * (1 - exact) / Studies);
        Assert.Equal(exact, report.GetRate(p => p.Equal <= 0.05).Rate, allowed);

        // The allowance is small enough to notice the wrong test. Welch's test has a power of about 5.2% and not 5.9%.
        Assert.NotInRange(report.GetRate(p => p.Welch <= 0.05).Rate, exact - allowed, exact + allowed);
    }

    [Fact]
    public void AGoalCanUseTheTruthThatTheAnalysisDidNotSee()
    {
        const int Studies = 40_000;
        var gains = new NormalDistribution(0.1, 0.3);
        var report = Assert.Single(StudySimulation.Run([64], Studies, seed: 7,
            (size, random) =>
            {
                var gain = gains.Sample(random);
                return new SimulatedStudy<(double[] Control, double[] Treated)>(Groups(size, gain, random), gain);
            },
            (data, _, _) => TTest.TwoSample<double, double>(data.Treated, data.Control,
                alternative: AlternativeHypothesis.Greater, equalVariances: true).PValue, cancellationToken: Token));

        var exact = PlannedTTest.TwoSample(1, AlternativeHypothesis.Greater, 0.025).GetProbabilityOfSuccess(64, gains);
        var claims = report.GetRate(p => p <= 0.025);
        var right = report.GetRate((p, gain) => p <= 0.025 && gain > 0);
        Assert.Equal(exact, right.Rate, 4 * Math.Sqrt(exact * (1 - exact) / Studies));
        Assert.True(right.Met < claims.Met, "Some claims of a gain must be wrong with these effects.");
        Assert.Equal(right, report.GetRate(p => p <= 0.025, truth: gain => gain > 0));
    }

    [Fact]
    public void WorkersAndOtherSizesChangeNoResult()
    {
        var expected = Run([4, 9, 30], workers: 1);
        foreach (var workers in new[] { 2, 5, -1 })
        {
            Assert.Equal(expected.SelectMany(Describe), Run([4, 9, 30], workers).SelectMany(Describe));
        }

        // A size gives the same studies alone, in another place in the list and with fewer studies.
        Assert.Equal(Describe(expected[1]), Describe(Run([9], workers: 1)[0]));
        Assert.Equal(Describe(expected[1]), Describe(Run([30, 200, 9], workers: 3)[2]));
        Assert.Equal(Describe(expected[1]).Take(20), Describe(Run([9], workers: 1, studies: 20)[0]));

        static IReadOnlyList<StudySimulationReport<double>> Run(int[] sizes, int workers, int studies = 150) =>
            StudySimulation.Run(sizes, studies, seed: 42, TwoGroups(0.5), (data, _, _) => PValue(data, equalVariances: false), workers,
                cancellationToken: Token);

        static IEnumerable<(StudyReplicate, StudyStatus, double?, double)> Describe(StudySimulationReport<double> report) =>
            report.Outcomes.Select(outcome => (outcome.Study, outcome.Status, outcome.Truth, outcome.Result));
    }

    [Fact]
    public void AStudyCanBeRepeatedFromItsStream()
    {
        var report = StudySimulation.Run([3, 8], replicates: 25, seed: 0xFF12_3456_789A_BCDE,
            (size, random) => new SimulatedStudy<double[]>(s_standard.Sample(size, random), 0), (data, _, _) => data,
            cancellationToken: Token)[1];

        var streams = report.Streams;
        Assert.Equal((RandomStreamOperation.NumericsStudySimulation, 8L, 0L, 25L),
            (streams.Operation, streams.Run, streams.First, streams.Count));
        foreach (var outcome in report.Outcomes)
        {
            var random = PhiloxStreams.Create(streams.Seed, streams.Operation, streams.Run, outcome.Study.Index);
            Assert.Equal(random.NextUInt64(), outcome.Study.AnalysisSeed);
            Assert.Equal(s_standard.Sample(8, random), outcome.Result);
        }
    }

    [Fact]
    public void NeighboringSeedsSizesAndStudiesShareNoAnalysisSeed()
    {
        var seeds = new List<ulong>();
        foreach (var seed in new ulong[] { 0, 1, 41, 42, 43, ulong.MaxValue })
        {
            var reports = StudySimulation.Run([1, 2, 3], replicates: 300, seed, (_, _) => new SimulatedStudy<int>(0, 0),
                (_, study, _) => study.AnalysisSeed, cancellationToken: Token);
            seeds.AddRange(reports.SelectMany(report => report.Outcomes).Select(outcome => outcome.Result));
            Assert.All(reports.SelectMany(report => report.Outcomes),
                outcome => Assert.Equal(outcome.Study.AnalysisSeed, outcome.Result));
        }

        Assert.Equal(6 * 3 * 300, seeds.Distinct().Count());
    }

    [Fact]
    public void ALargerEffectWithTheSameSeedKeepsEveryStudyThatFoundTheSmallerOne()
    {
        // Both runs draw the same people, so only the effect differs between them.
        var smaller = Run(0.3);
        var larger = Run(0.4);
        Assert.All(smaller.Outcomes.Zip(larger.Outcomes), pair => Assert.True(pair.Second.Result < pair.First.Result));
        Assert.True(smaller.GetRate(p => p <= 0.05).Met < larger.GetRate(p => p <= 0.05).Met);

        static StudySimulationReport<double> Run(double effect) =>
            StudySimulation.Run([30], 500, seed: 3, TwoGroups(effect), (data, _, _) => TTest.TwoSample<double, double>(data.Treated,
                data.Control, alternative: AlternativeHypothesis.Greater).PValue, cancellationToken: Token)[0];
    }

    [Theory]
    [InlineData(1)]
    [InlineData(4)]
    public void AFailureStaysInTheCountAndLeavesTheOtherStudiesAlone(int workers)
    {
        // About one study in ten starts with a value below -1.3. Its data fail. The analysis fails in every seventh study.
        var full = Run(fail: false);
        var report = Run(fail: true);
        var failed = 0;
        foreach (var (expected, actual) in full.Outcomes.Zip(report.Outcomes))
        {
            Assert.Equal(expected.Study, actual.Study);
            var index = actual.Study.Index;
            if (expected.Result.First >= -1.3 && index % 7 != 2)
            {
                Assert.Equal((StudyStatus.Completed, 0.5, expected.Result, null),
                    (actual.Status, actual.Truth, actual.Result, actual.Failure));
                Assert.True(actual.TryGetResult(out var result));
                Assert.Equal(expected.Result, result);
                continue;
            }

            failed++;
            Assert.Equal(StudyStatus.Failed, actual.Status);
            Assert.False(actual.TryGetResult(out _));
            Assert.Throws<InvalidOperationException>(() => actual.Result);
            if (expected.Result.First < -1.3)
            {
                Assert.Null(actual.Truth);
                Assert.Equal("No data.", Assert.IsType<FormatException>(actual.Failure).Message);
            }
            else
            {
                Assert.Equal(0.5, actual.Truth);
                Assert.Equal($"Study {index} did not converge.", Assert.IsType<NotSupportedException>(actual.Failure).Message);
            }
        }

        Assert.InRange(failed, 50, 100);
        Assert.Equal((300, 300 - failed, failed, 0, 0),
            (report.Scheduled, report.Completed, report.Failed, report.Canceled, report.NotStarted));
        AssertBounds(full.GetRate(result => result.PValue <= 0.05), report.GetRate(result => result.PValue <= 0.05), failed);
        Assert.Equal($"Size 20, seed 42: 300 studies, {300 - failed} completed, {failed} failed, 0 canceled. "
            + "Study 2 failed first with NotSupportedException.", report.ToString());
        Assert.Equal("Size 20, seed 42: 300 studies, 300 completed, 0 failed, 0 canceled", full.ToString());

        StudySimulationReport<(double First, double PValue)> Run(bool fail) => StudySimulation.Run([20], 300, seed: 42,
            (size, random) =>
            {
                var data = Groups(size, 0.5, random);
                return fail && data.Control[0] < -1.3
                    ? throw new FormatException("No data.")
                    : new SimulatedStudy<(double[] Control, double[] Treated)>(data, 0.5);
            },
            (data, study, _) => fail && study.Index % 7 == 2
                ? throw new NotSupportedException($"Study {study.Index} did not converge.")
                : (data.Control[0], PValue(data, equalVariances: false)), workers, cancellationToken: Token)[0];
    }

    [Theory]
    [InlineData(1, 1)]
    [InlineData(1, 250)]
    [InlineData(4, 1)]
    [InlineData(4, 250)]
    public void ACanceledRunReturnsWhatItHas(int workers, int stop)
    {
        const int Studies = 200;
        var full = Run(null, null, Token);
        using var source = CancellationTokenSource.CreateLinkedTokenSource(Token);
        var progress = new StudySimulationProgress();
        var partial = Run(source, progress, source.Token);

        Assert.Equal(2, partial.Count);
        var completed = partial.Sum(report => report.Completed);
        Assert.InRange(completed, stop - 1, 2 * Studies - 1);
        // The other workers can be making data when the token is canceled.
        Assert.InRange(partial.Sum(report => report.Canceled), 1, workers);
        if (workers == 1)
        {
            // Other workers could finish every study before the cancellation reaches them.
            Assert.Equal((stop - 1, 2 * Studies - stop), (completed, partial.Sum(report => report.NotStarted)));
        }

        Assert.Equal(new StudySimulationSnapshot(completed, 0, 2 * Studies), progress.Read());
        foreach (var (whole, part) in full.Zip(partial))
        {
            Assert.Equal(Studies, part.Scheduled);
            Assert.Equal(Studies, part.Completed + part.Failed + part.Canceled + part.NotStarted);
            Assert.All(whole.Outcomes.Zip(part.Outcomes), pair =>
            {
                Assert.Equal(pair.First.Study, pair.Second.Study);
                Assert.True(!pair.Second.TryGetResult(out var result) || result == pair.First.Result);
                Assert.Equal(pair.Second.Status == StudyStatus.NotStarted, pair.Second.Truth is null);
                Assert.Equal(pair.Second.Status == StudyStatus.Canceled, pair.Second.Failure is OperationCanceledException);
            });
            AssertBounds(whole.GetRate(p => p <= 0.05), part.GetRate(p => p <= 0.05), Studies - part.Completed);
        }

        IReadOnlyList<StudySimulationReport<double>> Run(CancellationTokenSource? cancel, StudySimulationProgress? monitor,
            CancellationToken token)
        {
            var calls = 0;
            return StudySimulation.Run([10, 20], Studies, seed: 5, TwoGroups(0.8), (data, _, cancellation) =>
            {
                if (Interlocked.Increment(ref calls) == stop && cancel is not null)
                {
                    cancel.Cancel();
                    cancellation.ThrowIfCancellationRequested();
                }

                return PValue(data, equalVariances: false);
            }, workers, monitor, token);
        }
    }

    [Theory]
    [InlineData(1)]
    [InlineData(4)]
    public void ARunThatIsCanceledBeforeItStartsCallsNothing(int workers)
    {
        var calls = 0;
        var report = StudySimulation.Run([6], replicates: 40, seed: 1, (_, _) => new SimulatedStudy<int>(++calls, 1),
            (data, _, _) => data + ++calls, workers, cancellationToken: new CancellationToken(canceled: true))[0];
        Assert.Equal(0, calls);
        Assert.Equal((40, 0, 0, 0, 40),
            (report.Scheduled, report.Completed, report.Failed, report.Canceled, report.NotStarted));
        Assert.Equal(40, report.Outcomes.Select(outcome => outcome.Study.AnalysisSeed).Distinct().Count());

        var rate = report.GetRate(_ => true);
        Assert.Equal((0, 40, double.NaN, 0.0, 1.0, 0.0, 1.0),
            (rate.Met, rate.Missing, rate.Rate, rate.LowestRate, rate.HighestRate, rate.Lower, rate.Upper));
    }

    [Fact]
    public void StudiesThatNeverStartedCostNoWorkUntilSomeoneReadsThem()
    {
        const int Studies = 100_000;
        StudySimulationReport<int> Run() => StudySimulation.Run([6], Studies, seed: 1, (_, _) => new SimulatedStudy<int>(0, 0),
            (data, _, _) => data, maxDegreeOfParallelism: 1, cancellationToken: new CancellationToken(canceled: true))[0];

        // An array of references needs 8 bytes for each study. A random stream and an outcome need about 200 more.
        Run();
        var before = AllocationCounter.Start();
        var report = Run();
        var rate = report.GetRate(_ => true);
        Assert.InRange(GC.GetAllocatedBytesForCurrentThread() - before, 0, 10 * Studies);
        Assert.Equal((Studies, Studies, 0.0, 1.0), (rate.Missing, report.NotStarted, rate.LowestRate, rate.HighestRate));

        // An outcome that is made later still names the study and the seed that a full run uses.
        var outcomes = report.Outcomes;
        Assert.Equal(Studies, outcomes.Count);
        foreach (var index in new[] { 0, 1, Studies - 1 })
        {
            var random = PhiloxStreams.Create(1, RandomStreamOperation.NumericsStudySimulation, 6, index);
            Assert.Equal((new StudyReplicate(6, index, random.NextUInt64()), StudyStatus.NotStarted, null, null),
                (outcomes[index].Study, outcomes[index].Status, outcomes[index].Truth, outcomes[index].Failure));
        }

        Assert.Equal([0, 1, 2], outcomes.Take(3).Select(outcome => outcome.Study.Index));
        Assert.Throws<ArgumentOutOfRangeException>(() => outcomes[-1]);
        Assert.Throws<ArgumentOutOfRangeException>(() => outcomes[Studies]);
    }

    [Fact]
    public void TheTextOfAReportLeavesOutTheMessageOfAFailure()
    {
        // The message can hold data of the caller, or characters that change a log.
        const string Message = "name=Ann\n\u001b[31mA line of its own";
        var report = StudySimulation.Run([6], replicates: 2, seed: 1, (_, _) => new SimulatedStudy<int>(0, 0),
            int (_, _, _) => throw new FormatException(Message), cancellationToken: Token)[0];
        Assert.Equal("Size 6, seed 1: 2 studies, 0 completed, 2 failed, 0 canceled. Study 0 failed first with FormatException.",
            report.ToString());
        Assert.Equal(Message, report.Outcomes[0].Failure?.Message);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(double.NaN)]
    public void AWrongLevelIsRefusedBeforeTheGoalIsCalled(double level)
    {
        var report = StudySimulation.Run([1], replicates: 3, seed: 0, (_, _) => new SimulatedStudy<int>(0, 0), (data, _, _) => data,
            cancellationToken: Token)[0];
        Assert.Throws<ArgumentOutOfRangeException>(nameof(level), () => report.GetRate(bool (_) => throw new FormatException(), level));
        Assert.Throws<ArgumentOutOfRangeException>(nameof(level), () => report.GetRate(bool (_, _) => throw new FormatException(), level));
        Assert.Throws<ArgumentOutOfRangeException>(nameof(level),
            () => report.GetRate(bool (_) => throw new FormatException(), bool (_) => throw new FormatException(), level));
    }

    [Fact]
    public void TheStatusSaysWhetherTheRunOrTheStudyStopped()
    {
        // A study can stop itself, for example after a time limit of its own. Nobody canceled the run.
        var limit = new CancellationToken(canceled: true);
        Assert.Equal(StudyStatus.Failed, Run(_ => limit.ThrowIfCancellationRequested()).Status);

        // The run is canceled, and the analysis reports it with a token that it linked to that of the run.
        Assert.Equal(StudyStatus.Canceled, Run(source =>
        {
            source.Cancel();
            using var linked = CancellationTokenSource.CreateLinkedTokenSource(source.Token);
            linked.Token.ThrowIfCancellationRequested();
        }).Status);

        // A cancellation does not hide a failure or a result.
        Assert.IsType<FormatException>(Run(source =>
        {
            source.Cancel();
            throw new FormatException();
        }).Failure);
        Assert.Equal(StudyStatus.Completed, Run(source => source.Cancel()).Status);

        static StudyOutcome<int> Run(Action<CancellationTokenSource> act)
        {
            using var source = CancellationTokenSource.CreateLinkedTokenSource(Token);
            return StudySimulation.Run([1], replicates: 1, seed: 0, (_, _) => new SimulatedStudy<int>(0, 0), (_, _, _) =>
            {
                act(source);
                return 1;
            }, cancellationToken: source.Token)[0].Outcomes[0];
        }
    }

    [Fact]
    public void AStudyThatIsCanceledWhileItMakesDataIsNotAnalyzed()
    {
        using var source = CancellationTokenSource.CreateLinkedTokenSource(Token);
        var outcome = StudySimulation.Run([1], replicates: 1, seed: 0, (_, _) =>
        {
            source.Cancel();
            return new SimulatedStudy<int>(0, 2);
        }, int (_, _, _) => throw new InvalidOperationException("The analysis ran."), cancellationToken: source.Token)[0].Outcomes[0];
        Assert.Equal((StudyStatus.Canceled, 2.0), (outcome.Status, outcome.Truth));
    }

    [Theory]
    [InlineData(1)]
    [InlineData(4)]
    public void ALackOfMemoryEndsTheRun(int workers)
    {
        // The array is longer than the runtime allows, so this needs no memory.
        Assert.Throws<OutOfMemoryException>(() => StudySimulation.Run([1], replicates: 20, seed: 0,
            (_, _) => new SimulatedStudy<int>(0, 0),
            (_, study, _) => study.Index == 7 ? new long[int.MaxValue].Length : 0, workers, cancellationToken: Token));
    }

    [Fact]
    public void ARateHasTheWilsonIntervalAndCallsTheGoalOncePerResult()
    {
        var report = StudySimulation.Run([1], replicates: 80, seed: 0, (_, _) => new SimulatedStudy<int>(0, 0),
            (_, study, _) => study.Index, cancellationToken: Token)[0];
        var calls = 0;
        var rate = report.GetRate(index =>
        {
            calls++;
            return index < 20;
        });
        Assert.Equal(80, calls);
        Assert.Equal((20, 0, 80, 0.95), (rate.Met, rate.Missing, rate.Studies, rate.Level));
        Assert.Equal((0.25, 0.25, 0.25), (rate.Rate, rate.LowestRate, rate.HighestRate));
        Assert.Equal(ProportionInterval.Wilson(20, 80), (rate.Lower, rate.Upper));

        var wider = report.GetRate(index => index < 20, level: 0.99);
        Assert.Equal(ProportionInterval.Wilson(20, 80, 0.99), (wider.Lower, wider.Upper));
        Assert.Throws<ArgumentOutOfRangeException>(() => report.GetRate(_ => true, level: 1));
        Assert.Throws<ArgumentNullException>(() => report.GetRate((Func<int, bool>)null!));
        Assert.Throws<ArgumentNullException>(() => report.GetRate((Func<int, double, bool>)null!));
        Assert.Throws<ArgumentNullException>("goal", () => report.GetRate(null!, truth: _ => true));
        Assert.Throws<ArgumentNullException>("truth", () => report.GetRate(_ => true, truth: null!));
    }

    [Fact]
    public void AStudyThatItsTrueEffectRulesOutIsNotMissing()
    {
        // Each study claims a gain or not, or fails. The last one fails before anyone knows its true effect.
        (double Gain, bool? Claims)[] plan =
            [(1, true), (2, true), (1, false), (-1, true), (-1, false), (1, null), (-1, null), (-2, null), (0, null), (double.NaN, null)];
        var next = 0;
        var report = StudySimulation.Run([1], plan.Length, seed: 0, (_, _) =>
        {
            var (gain, claims) = plan[next++];
            return double.IsNaN(gain) ? throw new FormatException() : new SimulatedStudy<bool?>(claims, gain);
        }, (claims, _, _) => claims ?? throw new FormatException(), maxDegreeOfParallelism: 1, cancellationToken: Token)[0];

        // Studies 0 and 1 meet the goal. Only 5 and the last one could have met it too.
        var (goals, truths) = (0, new List<double>());
        var right = report.GetRate(claims =>
        {
            goals++;
            return claims;
        }, truth: gain =>
        {
            truths.Add(gain);
            return gain > 0;
        });
        Assert.Equal((2, 2, 10, 0.95), (right.Met, right.Missing, right.Studies, right.Level));
        Assert.Equal((double.NaN, 0.2, 0.4), (right.Rate, right.LowestRate, right.HighestRate));
        Assert.Equal((ProportionInterval.Wilson(2, 10).Lower, ProportionInterval.Wilson(4, 10).Upper), (right.Lower, right.Upper));
        Assert.Equal(3, goals);
        Assert.Equal(plan.SkipLast(1).Select(study => study.Gain), truths);
        Assert.Equal(ProportionInterval.Wilson(4, 10, 0.8).Upper, report.GetRate(claims => claims, gain => gain > 0, 0.8).Upper);

        // A goal that reads both cannot say that a study without a result is ruled out.
        Assert.Equal((2, 5), (report.GetRate((claims, gain) => claims && gain > 0).Met, report.Failed));
        Assert.Equal(5, report.GetRate((claims, gain) => claims && gain > 0).Missing);

        // Every study is ruled out except the one with an unknown true effect.
        var none = report.GetRate(_ => true, truth: _ => false);
        Assert.Equal((0, 1, 10), (none.Met, none.Missing, none.Studies));
    }

    [Fact]
    public void AStudyThatNeverStartedCouldHaveMetAnyGoal()
    {
        // The run stops in the second study, which has no gain. Nobody knows the true effects of the last three.
        using var source = CancellationTokenSource.CreateLinkedTokenSource(Token);
        var next = 0;
        var report = StudySimulation.Run([1], replicates: 5, seed: 0, (_, _) => new SimulatedStudy<int>(0, next++ == 0 ? 1 : -1),
            (data, study, token) =>
            {
                if (study.Index == 1)
                {
                    source.Cancel();
                    token.ThrowIfCancellationRequested();
                }

                return data;
            }, maxDegreeOfParallelism: 1, cancellationToken: source.Token)[0];
        Assert.Equal((1, 1, 3), (report.Completed, report.Canceled, report.NotStarted));

        var rate = report.GetRate(_ => true, truth: gain => gain > 0);
        Assert.Equal((1, 3, 5), (rate.Met, rate.Missing, rate.Studies));
    }

    // The intervals come from Wilson's formula in Python.
    [Theory]
    [InlineData(125, 0, 200, "62.5% (55.6 to 68.9)")]
    [InlineData(124, 1, 200, "62.0-62.5% (55.1 to 68.9)")]
    [InlineData(0, 0, 200, "0.0% (0.0 to 1.9)")]
    [InlineData(200, 0, 200, "100.0% (98.1 to 100.0)")]
    [InlineData(0, 3, 3, "0.0-100.0% (0.0 to 100.0)")]
    [InlineData(0, 0, 0, "-")]
    public void ARateWritesItselfInPercent(int met, int missing, int studies, string expected)
    {
        var rate = new SimulatedRate(met, missing, studies, 0.95);
        Assert.Equal(expected + "\n", TextContentWriter.Render(rate));
        Assert.Equal(expected, rate.ToString());
        Assert.Throws<ArgumentNullException>("options", () => rate.ToContent(null!));
    }

    [Fact]
    public void ARateFitsInACellOfATableInAnyCulture()
    {
        var german = new ContentOptions { FormatProvider = CultureInfo.GetCultureInfo("de-DE") };
        var table = TableBlock.Create(german, [new SimulatedRate(125, 0, 200, 0.95), new SimulatedRate(124, 1, 200, 0.95)],
            new("Studies", rate => rate.Studies), new("Power", rate => rate));
        Assert.Equal("""
            Studies  Power
            -------  -------------------------
                200  62,5% (55,6 to 68,9)
                200  62,0-62,5% (55,1 to 68,9)

            """, TextContentWriter.Render(table), ignoreLineEndingDifferences: true);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(4)]
    public void ProgressCountsFinishedStudiesOverAllSizes(int workers)
    {
        var progress = new StudySimulationProgress();
        Assert.Equal(new StudySimulationSnapshot(0, 0, null), progress.Read());
        var reports = Run();
        Assert.Equal(new StudySimulationSnapshot(135, 15, 150), progress.Read());
        Assert.Equal((135, 15), (reports.Sum(report => report.Completed), reports.Sum(report => report.Failed)));
        Assert.Throws<InvalidOperationException>(Run);
        Assert.Equal(new StudySimulationSnapshot(135, 15, 150), progress.Read());

        IReadOnlyList<StudySimulationReport<int>> Run() => StudySimulation.Run([1, 2, 3], replicates: 50, seed: 0,
            (_, _) => new SimulatedStudy<int>(0, 0), (_, study, _) =>
            {
                var (completed, failed, scheduled) = progress.Read();
                Assert.Equal(150, scheduled);
                Assert.InRange(completed + failed, 0, 149);
                return study.Index % 10 == 4 ? throw new FormatException() : 0;
            }, workers, progress, Token);
    }

    [Fact]
    public void InvalidArgumentsAreRefusedBeforeAnyStudyRuns()
    {
        Assert.Throws<ArgumentException>("sizes", () => Run([], 10));
        Assert.Throws<ArgumentException>("sizes", () => Run([5, 8, 5], 10));
        Assert.Throws<ArgumentOutOfRangeException>("sizes", () => Run([5, 0], 10));
        Assert.Throws<ArgumentOutOfRangeException>("sizes", () => Run([-1], 10));
        Assert.Throws<ArgumentOutOfRangeException>("replicates", () => Run([5], 0));
        Assert.Throws<ArgumentOutOfRangeException>("replicates", () => Run([5, 6], int.MaxValue));
        Assert.Throws<ArgumentOutOfRangeException>("maxDegreeOfParallelism", () => Run([5], 10, workers: 0));
        Assert.Throws<ArgumentNullException>("sizes", () => Run(null!, 10));
        Assert.Throws<ArgumentNullException>("generate", () => StudySimulation.Run<int, int>([5], 1, 0, null!, (_, _, _) => 0,
            cancellationToken: Token));
        Assert.Throws<ArgumentNullException>("analyze", () => StudySimulation.Run<int, int>([5], 1, 0,
            (_, _) => new SimulatedStudy<int>(0, 0), null!, cancellationToken: Token));

        // A refused call leaves the monitor free for the next one.
        static void Run(int[] sizes, int replicates, int workers = 1)
        {
            var progress = new StudySimulationProgress();
            try
            {
                StudySimulation.Run<int, int>(sizes, replicates, seed: 0,
                    (_, _) => throw new InvalidOperationException("A study ran."), (_, _, _) => 0, workers, progress, Token);
            }
            finally
            {
                Assert.Null(progress.Read().Scheduled);
            }
        }
    }

    private static void AssertBounds(SimulatedRate full, SimulatedRate partial, int missing)
    {
        Assert.Equal((0, missing), (full.Missing, partial.Missing));
        Assert.Equal(missing == 0 ? full.Rate : double.NaN, partial.Rate);
        Assert.Equal((double)missing / partial.Studies, partial.HighestRate - partial.LowestRate, 1e-12);
        Assert.InRange(full.Rate, partial.LowestRate, partial.HighestRate);
        Assert.InRange(full.Lower, partial.Lower, partial.Upper);
        Assert.InRange(full.Upper, partial.Lower, partial.Upper);
    }

    private static Func<int, IRandomSource, SimulatedStudy<(double[] Control, double[] Treated)>> TwoGroups(double effect) =>
        (size, random) => new(Groups(size, effect, random), effect);

    private static (double[] Control, double[] Treated) Groups(int size, double effect, IRandomSource random) =>
        (s_standard.Sample(size, random), new NormalDistribution(effect, 1).Sample(size, random));

    private static double PValue((double[] Control, double[] Treated) data, bool equalVariances) =>
        TTest.TwoSample<double, double>(data.Treated, data.Control, equalVariances: equalVariances).PValue;
}
