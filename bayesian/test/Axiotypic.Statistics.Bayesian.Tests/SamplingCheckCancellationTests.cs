// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Runtime.CompilerServices;
using static Axiotypic.Statistics.Bayesian.SummaryPhase;

namespace Axiotypic.Statistics.Bayesian;

public sealed class SamplingCheckCancellationTests
{
    private static readonly NutsOptions s_short = new(1937) { Chains = 2, Warmup = 50, Draws = 20 };

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public void CallsWithoutATokenKeepTheirMeaningAndAgreeWithTheTokenOverload()
    {
        var fit = TwoQuantities().Sample(s_short, cancellationToken: Token);
        var limits = new SamplingCheckOptions(minEssPerChain: 150);
        var usual = Describe(fit.CheckSampling(null, Token));
        var strict = Describe(fit.CheckSampling(limits, Token));
        Assert.NotEmpty(usual.Findings);
        Assert.NotEqual(usual.Findings, strict.Findings);

        Func<SamplingCheckOptions?, SamplingCheck> original = fit.CheckSampling;
        SamplingCheck[] defaults = [.. WithoutAToken(fit), original(null), fit.CheckSampling(default, Token),
            fit.CheckSampling(options: null, cancellationToken: CancellationToken.None),
            fit.CheckSampling(cancellationToken: Token, options: null)];
        Assert.All(defaults, check => AssertSame(usual, check));
        AssertSame(strict, original(limits));
        AssertSame(strict, fit.CheckSampling(options: limits, cancellationToken: Token));

        // The ranking itself supplies the expected values.
        foreach (var quantity in fit.Quantities)
        {
            var ranks = ChainDiagnostics.EvaluateRanks(quantity.Variable.ByChain(quantity.Element));
            Assert.Contains((SamplingDiagnostic.BulkEffectiveSampleSize, quantity, null, ranks.BulkEffectiveSampleSize, 200), usual.Findings);
            Assert.Contains((SamplingDiagnostic.TailEffectiveSampleSize, quantity, null, ranks.TailEffectiveSampleSize, 200), usual.Findings);
        }
    }

#pragma warning disable xUnit1051 // These calls must still choose the overload without a token.
    private static SamplingCheck[] WithoutAToken(Posterior fit) =>
        [fit.CheckSampling(), fit.CheckSampling(null), fit.CheckSampling(default), fit.CheckSampling(options: null)];
#pragma warning restore xUnit1051

    [Fact]
    public void APreCanceledCallStopsBeforeAnyWorkWhateverTheDraws()
    {
        var model = TwoQuantities();
        var canceled = new CancellationToken(canceled: true);
        ParameterDraws[] sources =
        [
            model.Sample(s_short, cancellationToken: Token),
            model.SamplePrior(20, 1, Token),
            NetMCImportTests.Import("original"),
            NetMCImportTests.Import("weighted"),
        ];
        Assert.All(sources, draws =>
        {
            Check(() => draws.CheckSampling(null, canceled));
            Check(() => draws.CheckSampling(options: new SamplingCheckOptions(), cancellationToken: canceled));
            Check(() => draws.CheckSamplingCore(null, new SummaryCancellation(canceled, _ => Assert.Fail("The check began."))));
        });

        void Check(Action call) =>
            Assert.Equal(canceled, Assert.Throws<OperationCanceledException>(call).CancellationToken);
    }

    // Keep leaves one quantity, so a stop in its last phase must be seen just before the check returns.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void AStopInTheFirstQuantityPreventsEveryLaterStepAndLeavesTheFitReadyForARetry(bool one)
    {
        // With one chain, each phase starts once before the second quantity.
        var fit = TwoQuantities().Sample(s_short with { Chains = 1 }, cancellationToken: Token);
        // A fit that has been checked keeps its ranks and has no later step to stop, so another set with the same draws gives the
        // expected result.
        string[] names = one ? ["x"] : ["x", "y"];
        var expected = DescribeByName(fit.Keep(names).CheckSampling(null, Token));
        fit = one ? fit.Keep("x") : fit;
        Assert.Equal(one ? 1 : 2, fit.Quantities.Count);
        var before = fit.Quantities.SelectMany(quantity => quantity.Draws()).ToArray();

        SummaryCancellationTests.CheckStops(cancellation => fit.CheckSamplingCore(null, cancellation),
            [Setup, Chains, Quantity, PrepareRanks, SortRanks, LowerTail, UpperTail, Scores, Bulk, Fold, Folded]);

        var actual = DescribeByName(fit.CheckSampling(null, Token));
        Assert.NotEmpty(actual.Findings);
        Assert.Equal(expected.Findings, actual.Findings);
        Assert.Equal(expected.Unavailable, actual.Unavailable);
        Assert.Equal(before, fit.Quantities.SelectMany(quantity => quantity.Draws()));
    }

    [Fact]
    public void AStopDuringSetupIsSeenEvenWhenTheDrawsCannotBeChecked()
    {
        ParameterDraws[] sources =
            [TwoQuantities().SamplePrior(20, 1, Token), NetMCImportTests.Import("weighted"), NetMCImportTests.Import("moved")];
        Assert.All(sources, draws =>
        {
            Assert.Equal(6, draws.CheckSampling(null, Token).Unavailable.Count);
            SummaryCancellationTests.CheckStops(cancellation => draws.CheckSamplingCore(null, cancellation), [Setup]);
        });
    }

    // A fit lists its quantities when something first asks for them, and a large fit has many.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void AStopInAnyChainPreventsTheNextOneAndTheListOfQuantities(bool imported)
    {
        ParameterDraws fit = imported ? NetMCImportTests.Import("original") : TwoQuantities().Sample(s_short, cancellationToken: Token);
        Assert.True(fit.Chains > 1);
        for (var last = 1; last <= fit.Chains; last++)
        {
            using var stop = CancellationTokenSource.CreateLinkedTokenSource(Token);
            var phases = new List<SummaryPhase>();
            var cancellation = new SummaryCancellation(stop.Token, phase =>
            {
                phases.Add(phase);
                if (phases.Count == last + 1)
                {
                    stop.Cancel();
                }
            });
            var error = Assert.Throws<OperationCanceledException>(() => fit.CheckSamplingCore(null, cancellation));
            Assert.Equal(stop.Token, error.CancellationToken);
            Assert.Equal([Setup, .. Enumerable.Repeat(Chains, last)], phases);
            Assert.Null(ListedQuantities(fit));
        }

        fit.CheckSampling(null, Token);
        Assert.NotNull(ListedQuantities(fit));
    }

    [UnsafeAccessor(UnsafeAccessorKind.Field, Name = "_quantities")]
    private static safe extern ref IReadOnlyList<ElementDraws>? ListedQuantities(DrawSet draws);

    [Fact]
    public void AnUncanceledCheckRanksEachQuantityOnce()
    {
        var fit = TwoQuantities().Sample(s_short, cancellationToken: Token);
        var phases = new List<SummaryPhase>();
        fit.CheckSamplingCore(null, new SummaryCancellation(Token, phases.Add));
        SummaryPhase[] quantity = [Quantity, PrepareRanks, SortRanks, LowerTail, UpperTail, Scores, Bulk, Fold, Folded];
        Assert.Equal([Setup, Chains, Chains, .. quantity, .. quantity], phases);
    }

    [Fact]
    public void ALaterCheckRanksNothingAndStillReadsTheToken()
    {
        var fit = TwoQuantities().Sample(s_short, cancellationToken: Token);
        var expected = Describe(fit.CheckSampling(null, Token));

        var phases = new List<SummaryPhase>();
        AssertSame(expected, fit.CheckSamplingCore(null, new SummaryCancellation(Token, phases.Add)));
        Assert.Equal([Setup, Chains, Chains], phases);

        SummaryCancellationTests.CheckStops(cancellation => fit.CheckSamplingCore(null, cancellation), [Setup, Chains]);
    }

    // The second check starts and ends while the first one is ranking, so it must not wait for the first.
    [Fact]
    public async Task ACheckThatStopsDoesNotAffectAnotherOneOfTheSameFit()
    {
        var fit = TwoQuantities().Sample(s_short, cancellationToken: Token);
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(Token);
        SamplingCheck? other = null;
        var cancellation = new SummaryCancellation(stop.Token, phase =>
        {
            if (phase == SortRanks)
            {
                var run = Task.Run(() => fit.CheckSampling(null, Token), Token);
                Assert.True(run.Wait(TimeSpan.FromSeconds(30), Token), "The second check waited for the first.");
                other = run.Result;
                stop.Cancel();
            }
        });

        var error = await Assert.ThrowsAsync<OperationCanceledException>(
            () => Task.Run(() => fit.CheckSamplingCore(null, cancellation), Token));

        Assert.Equal(stop.Token, error.CancellationToken);
        Assert.NotNull(other);
        AssertSame(Describe(other), fit.CheckSampling(null, Token));
    }

    [Fact]
    public void ARefitCanStopWhileItsCheckRanksTheDraws()
    {
        var training = TwoQuantities().Compile();
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(Token);
        var phases = new List<SummaryPhase>();
        var job = new RefitJob(7, s_short, 0);
        job.Execute(() => job.CheckedFit(training, null, stop.Token, phase =>
        {
            phases.Add(phase);
            if (phase == SortRanks)
            {
                stop.Cancel();
            }
        }) is not null, stop.Token);
        Assert.Equal([Setup, Chains, Chains, Quantity, PrepareRanks, SortRanks], phases);
        Assert.Equal(RefitStatus.Canceled, job.Status);
        Assert.Null(job.Check);
        Assert.Equal(stop.Token, Assert.IsType<OperationCanceledException>(job.Failure).CancellationToken);

        var retry = new RefitJob(7, s_short, 0);
        retry.Execute(() => retry.CheckedFit(training, null, Token) is not null, Token);
        Assert.Equal(RefitStatus.CheckFailed, retry.Status);
        Assert.Null(retry.Failure);
        var direct = training.Sample(retry.Options, cancellationToken: Token).CheckSampling(null, Token);
        Assert.Equal(direct.ToString(), retry.Check!.ToString());
    }

    // So few draws always leave the sample sizes below the default limit.
    private static Model TwoQuantities()
    {
        var model = new Model();
        model.Parameter("x", new Normal(0, 1));
        model.Parameter("y", new Normal(0, 1));
        return model;
    }

    private static void AssertSame(Result expected, SamplingCheck check)
    {
        var actual = Describe(check);
        Assert.Equal(expected.Findings, actual.Findings);
        Assert.Equal(expected.Unavailable, actual.Unavailable);
    }

    private static Result Describe(SamplingCheck check) => new(
        [.. check.Findings.Select(item => (item.Diagnostic, item.Quantity, item.Chain, item.Value, item.Limit))],
        [.. check.Unavailable.Select(item => (item.Diagnostic, item.Reason, item.IsIncomplete))]);

    // For two sets with the same draws, whose quantities are different objects.
    private static ((SamplingDiagnostic Diagnostic, string? Quantity, int? Chain, double Value, double Limit)[] Findings,
        (SamplingDiagnostic Diagnostic, string Reason, bool IsIncomplete)[] Unavailable) DescribeByName(SamplingCheck check)
    {
        var (findings, unavailable) = Describe(check);
        return ([.. findings.Select(item => (item.Diagnostic, item.Quantity?.Name, item.Chain, item.Value, item.Limit))], unavailable);
    }

    private sealed record Result(
        (SamplingDiagnostic Diagnostic, ElementDraws? Quantity, int? Chain, double Value, double Limit)[] Findings,
        (SamplingDiagnostic Diagnostic, string Reason, bool IsIncomplete)[] Unavailable);
}
