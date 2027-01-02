// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Statistics.Modeling;
using Axiotypic.Statistics.Modeling.Tables;
using Axiotypic.Statistics.Regression;

namespace Axiotypic.Statistics.Categorical.Tests;

public sealed class FactorizationTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;
    private static TableAxis Axis(string name) => TableAxis.Create<int>(name, [0, 1]);

    [Fact]
    public void C20RepeatedAndEmptySeparatorsAndOffsets()
    {
        var a = Axis("A");
        var b = Axis("B");
        var c = Axis("C");
        var d = Axis("D");
        var e = Axis("E");
        var counts = Enumerable.Range(1, 32).Select(i => (long)i).ToArray();
        var table = CountTable.Create([a, b, c, d, e], counts);
        var terms = GeneratorSet.Maximal(Generator.Of(a, b), Generator.Of(a, c), Generator.Of(a, d), Generator.Of(e));
        var offsets = Enumerable.Range(0, 32).Select(i => (i % 2) * 0.3 + (i / 4 % 2) * 0.6).ToArray();
        Decomposable Fit() => Decomposable.Fit(LogLinearSpec.Create(table, terms, SamplingPlan.FixedTotal, Offset.Fixed(offsets)),
            cancellationToken: Token);
        var fit = Fit();
        Assert.Null(fit.Ineligibility);
        // The first three clique totals are 1..8, 1..4 + 9..12, and 1,2,5,6,9,10,13,14.
        Assert.Equal(36.0 * 52 * 60 * 256 / (136 * 136 * 528), fit.FittedCounts[0], 1e-10);
        offsets[0] += 1;
        Assert.Contains("offset", Fit().Ineligibility, StringComparison.Ordinal);

        var masked = CountTable.Create([a, b], [0, 3, 4, 5], CellMask.Create([false, true, true, true]));
        var independent = GeneratorSet.Maximal(Generator.Of(a), Generator.Of(b));
        Assert.Contains("support", Decomposable.Fit(LogLinearSpec.Create(masked, independent, SamplingPlan.Poisson),
            cancellationToken: Token).Ineligibility, StringComparison.Ordinal);
    }

    [Fact]
    public void C20ACommonOffsetCannotHideAnInteraction()
    {
        var a = Axis("A");
        var b = Axis("B");
        var table = CountTable.Create([a, b], [10, 10, 10, 10]);
        var terms = GeneratorSet.Maximal(Generator.Of(a), Generator.Of(b));
        foreach (var shift in new[] { 0.0, 1e10 })
        {
            var offset = Offset.Fixed(new[] { shift + 1, shift, shift, shift });
            var fit = Decomposable.Fit(LogLinearSpec.Create(table, terms, SamplingPlan.FixedTotal, offset), cancellationToken: Token);
            Assert.Contains("offset", fit.Ineligibility, StringComparison.Ordinal);
            Assert.True(fit.FittedCounts.IsEmpty);
        }
    }

    [Fact]
    public void C20ALargeRowEffectCannotHideAnOddsRatioOfFour()
    {
        var a = Axis("A");
        var b = Axis("B");
        var table = CountTable.Create([a, b], [10, 10, 10, 10]);
        var terms = GeneratorSet.Maximal(Generator.Of(a), Generator.Of(b));
        Decomposable Fit(double x, double y, double z) => Decomposable.Fit(LogLinearSpec.Create(table, terms,
            SamplingPlan.FixedTotal, Offset.Fixed(new[] { x, x, y, z })), cancellationToken: Token);

        // The row terms cancel in the cross product. The last cell changes the odds ratio from one to four.
        var interaction = Fit(1e17, 0, Math.Log(4));
        Assert.Contains("offset", interaction.Ineligibility, StringComparison.Ordinal);
        Assert.True(interaction.FittedCounts.IsEmpty);

        var rows = Fit(double.MaxValue, double.MinValue, double.MinValue);
        Assert.Null(rows.Ineligibility);
        Assert.All(rows.FittedCounts.ToArray(), count => Assert.Equal(10, count, 1e-10));
    }

    [Fact]
    public void C20TheOffsetToleranceAppliesToTheFullSpreadAcrossRows()
    {
        var a = TableAxis.Create<int>("A", [0, 1, 2]);
        var b = Axis("B");
        var table = CountTable.Create([a, b], [10, 10, 10, 10, 10, 10]);
        var terms = GeneratorSet.Maximal(Generator.Of(a), Generator.Of(b));
        Decomposable Fit(double x, double y, double z) => Decomposable.Fit(LogLinearSpec.Create(table, terms,
            SamplingPlan.FixedTotal, Offset.Fixed(new[] { 0, x, 0, y, 0, z })), cancellationToken: Token);

        // Each extreme is close to zero, but the two differ by 1.8 times the tolerance.
        Assert.Contains("offset", Fit(0, 9e-11, -9e-11).Ineligibility, StringComparison.Ordinal);
        Assert.Contains("offset", Fit(9e-11, 0, -9e-11).Ineligibility, StringComparison.Ordinal);
        Assert.Null(Fit(0, 5e-11, -5e-11).Ineligibility);
    }

    [Fact]
    public void C20TheSeparatorDeterminesWhichLevelsArePossible()
    {
        var r = Axis("R");
        var s = Axis("S");
        var o = Axis("O");
        var a = Axis("A");
        // At O = 0 only A = 1 is possible. At O = 1 the RS totals are 10, 20, 30, 40 and A splits 35:65.
        long[] counts = [0, 4, 3, 7, 0, 6, 9, 11, 0, 2, 10, 20, 0, 8, 13, 27];
        var support = CellMask.Create(Array.ConvertAll(counts, count => count > 0));
        var table = CountTable.Create([r, s, o, a], counts, support);
        var terms = GeneratorSet.Maximal(Generator.Of(r, s, o), Generator.Of(o, a));
        var offsets = Enumerable.Range(0, 16).Select(i => i % 4 == 0 ? double.MaxValue : i / 2 + (i % 2) * 0.25).ToArray();
        Decomposable Fit() => Decomposable.Fit(LogLinearSpec.Create(table, terms, SamplingPlan.FixedBy(o), Offset.Fixed(offsets)),
            cancellationToken: Token);
        var fit = Fit();
        Assert.Null(fit.Ineligibility);
        double[] expected = [0, 4, 3.5, 6.5, 0, 6, 7, 13, 0, 2, 10.5, 19.5, 0, 8, 14, 26];
        for (var i = 0; i < expected.Length; i++)
            Assert.Equal(expected[i], fit.FittedCounts[i], 1e-10);

        offsets[15] += 1;
        Assert.Contains("offset", Fit().Ineligibility, StringComparison.Ordinal);
    }

    [Fact]
    [Trait("Tier", "Slow")]
    public void C20AnActiveMeanCannotUnderflowToZero()
    {
        var axes = Enumerable.Range(0, 19).Select(i => Axis($"A{i}")).ToArray();
        var counts = new long[1 << axes.Length];
        counts[0] = 2_000_000_000_000_000_000;
        counts[^1] = 1;
        var table = CountTable.Create(axes, counts);
        var terms = GeneratorSet.Maximal([.. axes.Select(axis => Generator.Of(axis))]);
        // The last cell has fitted count 1 / total^18, below the smallest positive double.
        var fit = Decomposable.Fit(LogLinearSpec.Create(table, terms, SamplingPlan.FixedTotal), cancellationToken: Token);
        Assert.NotNull(fit.Ineligibility);
        Assert.True(fit.FittedCounts.IsEmpty);
    }

    [Fact]
    public void C21TheFirstSamplingPlanFixesProfileWeightsEvenWithALooseFitTolerance()
    {
        var site = Axis("site");
        var a = Axis("A");
        var b = Axis("B");
        var table = CountTable.Create([site, a, b], [2, 1, 1, 6, 20, 9, 11, 50]);
        var stage = LogLinearSpec.Create(table, GeneratorSet.Maximal(Generator.Of(a, b)), SamplingPlan.FixedBy(site));
        var options = new LogLinearOptions { Counts = new CountFitOptions { Tolerance = 0.1 } };
        var fit = StageFit.Combine(RecursiveSpec.Create(stage), options, Token);
        Assert.Null(fit.Rejection);
        var probabilities = fit.JointProbabilities.ToArray();
        Assert.Equal(0.1, probabilities.Take(4).Sum(), 1e-12);
        Assert.Equal(0.9, probabilities.Skip(4).Sum(), 1e-12);
        Assert.Equal(3, fit.DegreesOfFreedom);

        // Both sites split evenly. Any error in the fitted site totals drops out after conditioning.
        var balanced = CountTable.Create([site, a], [1_000_000, 1_000_000, 2_000_000, 2_000_000]);
        var even = LogLinearSpec.Create(balanced, GeneratorSet.Maximal(), SamplingPlan.FixedBy(site));
        var exact = StageFit.Combine(RecursiveSpec.Create(even), options, Token);
        Assert.Null(exact.Rejection);
        Assert.Equal(2, exact.DegreesOfFreedom);
        Assert.Equal(0, exact.Deviance, 1e-12);

        // If a preceding stage gives each site half the mass, only that stage contributes to deviance.
        var equalSites = LogLinearSpec.Create(balanced.Project(site), GeneratorSet.Maximal(), SamplingPlan.FixedTotal);
        var twoStages = StageFit.Combine(RecursiveSpec.Create(equalSites, even), options, Token);
        Assert.Null(twoStages.Rejection);
        var expectedDeviance = 2 * (2_000_000 * Math.Log(2.0 / 3) + 4_000_000 * Math.Log(4.0 / 3));
        Assert.Equal(expectedDeviance, twoStages.Deviance, 1e-8);

        // Without a loose tolerance, check the full joint block. Its four pooled counts are 22, 10, 12 and 56.
        var first = LogLinearSpec.Create(table.Project(site), GeneratorSet.Maximal(Generator.Of(site)), SamplingPlan.FixedTotal);
        var joint = StageFit.Combine(RecursiveSpec.Create(first, stage), cancellationToken: Token);
        Assert.Null(joint.Rejection);
        Assert.Equal(3, joint.DegreesOfFreedom);
        double[] expected = [0.022, 0.010, 0.012, 0.056, 0.198, 0.090, 0.108, 0.504];
        for (var i = 0; i < expected.Length; i++)
            Assert.Equal(expected[i], joint.JointProbabilities[i], 1e-10);
    }

    [Fact]
    public void C21AReferenceForALaterResponseAppliesWhenItEnters()
    {
        var a = Axis("A");
        var b = Axis("B");
        var table = CountTable.Create([a, b], [1, 2, 3, 4]);
        var first = LogLinearSpec.Create(table.Project(a), GeneratorSet.Maximal(Generator.Of(a)), SamplingPlan.FixedTotal);
        var last = LogLinearSpec.Create(table, GeneratorSet.Maximal(Generator.Of(a, b)), SamplingPlan.FixedBy(a));
        var spec = RecursiveSpec.Create(first, last);
        var options = new LogLinearOptions { Coding = CodingOptions.Sum.With(b, Coding.Treatment(1)) };
        var joint = StageFit.Combine(spec, options, Token);
        Assert.Null(joint.Rejection);
        Assert.Null(Assert.Single(joint.Stages[0].Basis.Design.Coding).ReferenceIndex);
        Assert.Equal(1, joint.Stages[1].Basis.Design.Coding[1].ReferenceIndex);
        for (var i = 0; i < 4; i++)
            Assert.Equal((i + 1) / 10.0, joint.JointProbabilities[i], 1e-10);
        var bad = options with { Coding = options.Coding.With(Axis("C"), Coding.Treatment(1)) };
        Assert.Throws<ArgumentException>(() => StageFit.Combine(spec, bad, Token));
    }

    [Fact]
    public void C21ThreeResponseBlocksGiveTheJointLikelihoodInOriginalOrder()
    {
        var m = Axis("M");
        var d = Axis("D");
        var w = Axis("W");
        var t = Axis("T");
        long[] counts = [8, 2, 5, 6, 7, 3, 10, 12, 6, 4, 3, 11, 8, 5, 13, 18];
        var table = CountTable.Create([m, d, w, t], counts);
        var first = LogLinearSpec.Create(table.Project(d, m), GeneratorSet.Maximal(Generator.Of(m), Generator.Of(d)),
            SamplingPlan.FixedTotal);
        var second = LogLinearSpec.Create(table.Project(w, m, d), GeneratorSet.Maximal(Generator.Of(w, m)), SamplingPlan.FixedBy(m, d));
        var last = LogLinearSpec.Create(table, GeneratorSet.Maximal(Generator.Of(t, m, d)), SamplingPlan.FixedBy(w, m, d));
        LogLinearSpec[] stages = [first, second, last];
        Assert.True(RecursiveSpec.TryCreate(stages, out var spec, out var reason), reason);
        stages[0] = last;
        var joint = StageFit.Combine(spec, cancellationToken: Token);
        Assert.Null(joint.Rejection);
        Assert.Equal([1, 2, 4], joint.Stages.Select(stage => stage.DegreesOfFreedom));
        Assert.Equal(0.23854129615945, joint.Stages[0].Deviance, 1e-8);
        Assert.Equal(2.44469565466284, joint.Stages[1].Deviance, 1e-8);
        Assert.Equal(9.61078668121735, joint.Stages[2].Deviance, 1e-8);
        Assert.Equal(1 + 2 + 4, joint.DegreesOfFreedom);
        Assert.Equal(1, joint.JointProbabilities.ToArray().Sum(), 1e-12);

        // T given M,D uses every available parameter. W now accounts for both conditional restrictions.
        var tFirst = LogLinearSpec.Create(table.Project(m, d, t), GeneratorSet.Maximal(Generator.Of(t, m, d)),
            SamplingPlan.FixedBy(m, d));
        var wLast = LogLinearSpec.Create(table, GeneratorSet.Maximal(Generator.Of(w, m)), SamplingPlan.FixedBy(m, d, t));
        var reordered = StageFit.Combine(RecursiveSpec.Create(first, tFirst, wLast), cancellationToken: Token);
        Assert.Null(reordered.Rejection);
        Assert.Equal([1, 0, 6], reordered.Stages.Select(stage => stage.DegreesOfFreedom));
        Assert.Equal(joint.Deviance, reordered.Deviance, 1e-8);

        double deviance = 0;
        for (var i = 0; i < counts.Length; i++)
        {
            long Sum(int mask) => counts.Where((_, j) => (i & mask) == (j & mask)).Sum();
            // P(M) P(D) P(W|M) P(T|M,D), with P(M) canceled.
            var probability = (double)Sum(4) / Sum(0) * Sum(10) / Sum(0) * Sum(13) / Sum(12);
            Assert.Equal(probability, joint.JointProbabilities[i], 1e-10);
            Assert.Equal(probability, reordered.JointProbabilities[i], 1e-10);
            deviance += 2 * counts[i] * Math.Log(counts[i] / (probability * table.Total));
        }

        Assert.Equal(deviance, joint.Deviance, 1e-8);
        Assert.Throws<ArgumentException>(() => RecursiveSpec.Create(second, first, last));
        var changed = CountTable.Create([d, m], [2, 3, 5, 7]);
        var wrong = LogLinearSpec.Create(changed, GeneratorSet.Maximal(), SamplingPlan.FixedTotal);
        Assert.Throws<ArgumentException>(() => RecursiveSpec.Create(wrong, second, last));
        Assert.False(RecursiveSpec.TryCreate([wrong, second, last], out var rejected, out reason));
        Assert.Null(rejected);
        Assert.Contains("denominator", reason, StringComparison.Ordinal);
    }

    [Fact]
    public void C21AResponseCannotConditionOnItselfThroughAnotherStage()
    {
        var a = Axis("A");
        var b = Axis("B");
        var table = CountTable.Create([a, b], [2, 4, 6, 8]);
        var terms = GeneratorSet.Maximal(Generator.Of(a, b));
        var aGivenB = LogLinearSpec.Create(table, terms, SamplingPlan.FixedBy(b));
        var bGivenA = LogLinearSpec.Create(table, terms, SamplingPlan.FixedBy(a));
        Assert.False(RecursiveSpec.TryCreate([aGivenB, bGivenA], out var spec, out var reason));
        Assert.Null(spec);
        Assert.Contains("Stage 1", reason, StringComparison.Ordinal);
    }

    [Fact]
    public void C21OnlyAnImpossibleProfileCanOmitTheDenominator()
    {
        var a = Axis("A");
        var b = Axis("B");
        var table = CountTable.Create([a, b], [0, 0, 6, 4], CellMask.Create([false, false, true, true]));
        var terms = GeneratorSet.Maximal(Generator.Of(a, b));
        var last = LogLinearSpec.Create(table, terms, SamplingPlan.FixedBy(a));
        var first = LogLinearSpec.Create(table.Project(a), GeneratorSet.Maximal(Generator.Of(a)), SamplingPlan.Poisson);
        var fit = StageFit.Combine(RecursiveSpec.Create(first, last), cancellationToken: Token);
        Assert.Null(fit.Rejection);
        Assert.Equal(0, fit.DegreesOfFreedom);
        Assert.Equal(0, fit.JointProbabilities[0]);
        Assert.Equal(0, fit.JointProbabilities[1]);
        Assert.Equal(0.6, fit.JointProbabilities[2], 1e-10);
        Assert.Equal(0.4, fit.JointProbabilities[3], 1e-10);

        var empty = CountTable.Create([a, b], [0, 0, 6, 4]);
        var possible = LogLinearSpec.Create(empty.Project(a), GeneratorSet.Maximal(Generator.Of(a)), SamplingPlan.Poisson);
        Assert.False(RecursiveSpec.TryCreate([possible, last], out _, out var reason));
        Assert.Contains("support", reason, StringComparison.Ordinal);
        var undefined = LogLinearSpec.Create(empty, terms, SamplingPlan.FixedBy(a));
        Assert.False(RecursiveSpec.TryCreate([possible, undefined], out _, out reason));
        Assert.Contains("zero denominator", reason, StringComparison.Ordinal);
    }

    [Fact]
    public void C21OnlyTheFinalWeightedProbabilityMayRoundToZero()
    {
        var site = Axis("site");
        var a = Axis("A");
        StageFit Fit(long[] counts, double offset)
        {
            var table = CountTable.Create([site, a], counts);
            var stage = LogLinearSpec.Create(table, GeneratorSet.Maximal(), SamplingPlan.FixedBy(site),
                Offset.Fixed(new[] { offset, 0, 0, 0 }));
            return StageFit.Combine(RecursiveSpec.Create(stage), cancellationToken: Token);
        }

        // Both conditionals round to double.Epsilon. The weighted values are about 0.562 and 0.360 of it.
        var positive = Fit([0, 400_000, 300_000, 300_000], -744.1);
        Assert.Null(positive.Rejection);
        Assert.Equal(double.Epsilon, positive.JointProbabilities[0]);
        var zero = Fit([0, 600_000, 200_000, 200_000], -744.95);
        var failure = Assert.IsType<TableFitResult.Failure>(zero.Rejection);
        Assert.Equal(TableFitError.InvalidSolution, failure.Error);
        Assert.Equal(0, failure.Cell);
        Assert.True(zero.JointProbabilities.IsEmpty);
    }

    [Fact]
    public void C21APositiveMeanCanBeTooSmallToRepresentAsAProbability()
    {
        // The first mean is about 10⁻³¹⁸. Dividing by a million would round it to zero.
        var table = CountTable.Create([Axis("A")], [0, 1_000_000]);
        var stage = LogLinearSpec.Create(table, GeneratorSet.Maximal(), SamplingPlan.Poisson, Offset.Fixed(new[] { -746.0, 0 }));
        var fit = StageFit.Combine(RecursiveSpec.Create(stage), cancellationToken: Token);
        var failure = Assert.IsType<TableFitResult.Failure>(fit.Rejection);
        Assert.Equal(TableFitError.InvalidSolution, failure.Error);
        Assert.Equal(0, failure.Cell);
        Assert.True(fit.JointProbabilities.IsEmpty);
    }

    [Fact]
    public void C21ABoundaryStageDoesNotSupplyOrdinaryJointStatistics()
    {
        var a = Axis("A");
        var b = Axis("B");
        var table = CountTable.Create([a, b], [0, 4, 6, 4]);
        var first = LogLinearSpec.Create(table.Project(a), GeneratorSet.Maximal(Generator.Of(a)), SamplingPlan.FixedTotal);
        var last = LogLinearSpec.Create(table, GeneratorSet.Maximal(Generator.Of(a, b)), SamplingPlan.FixedBy(a));
        var spec = RecursiveSpec.Create(first, last);
        var fit = StageFit.Combine(spec, new LogLinearOptions { BoundaryHandling = BoundaryHandling.Extend }, Token);
        Assert.Same(first, Assert.Single(fit.Stages).Spec);
        Assert.IsType<TableFitResult.Extended>(fit.Rejection);
        Assert.True(fit.JointProbabilities.IsEmpty);
        Assert.Null(fit.DegreesOfFreedom);
        Assert.True(double.IsNaN(fit.Deviance));
    }

    [Fact]
    public void C30SplitCategoriesPreserveCountsAndPartitionDeviance()
    {
        var original = TableAxis.Create<int>("group", [0, 1, 2]);
        var parent = Axis("parent");
        var child = Axis("child");
        var outcome = Axis("outcome");
        var table = CountTable.Create([original, outcome], [2, 8, 6, 4, 7, 3]);
        var split = SplitCategories.Recode(table, original, parent, child, [(0, 0), (0, 1), (1, 0)]);
        Assert.False(split.Support[6]);
        Assert.False(split.Support[7]);
        Assert.Equal([10L, 10, 10, 0], split.Margin(parent, child));
        var spec = LogLinearSpec.Create(split, GeneratorSet.Maximal(Generator.Of(outcome)), SamplingPlan.FixedBy(parent, child));
        var fit = Assert.IsType<TableFitResult.Regular>(LogLinear.Fit(spec)).Fit;
        var (pooled, within) = SplitCategories.Partition(fit, child);
        Assert.Equal(2 * (8 * Math.Log(0.8) + 12 * Math.Log(1.2) + 7 * Math.Log(1.4) + 3 * Math.Log(0.6)), pooled, 1e-9);
        Assert.Equal(fit.Deviance, pooled + within, 1e-9);
        Assert.Throws<ArgumentException>(() => SplitCategories.Recode(table, original, parent, child, [(0, 0), (0, 0), (1, 1)]));
    }

    [Fact]
    public void C31ARegularSamplingZeroAndAnExclusionSurviveTheFaceRefit()
    {
        var a = TableAxis.Create<int>("A", [0, 1, 2]);
        var b = Axis("B");
        var table = CountTable.Create([a, b], [0, 4, 6, 2, 0, 0], CellMask.Create([true, true, true, true, true, false]));
        var spec = LogLinearSpec.Create(table, GeneratorSet.Maximal(Generator.Of(a), Generator.Of(b)), SamplingPlan.FixedTotal);
        var options = new LogLinearOptions { BoundaryHandling = BoundaryHandling.Extend };
        var fit = Assert.IsType<TableFitResult.Extended>(LogLinear.Fit(spec, options, Token)).Fit;
        Assert.Equal(CellSupport.Supported, fit.Support.Cells[0]);
        Assert.Equal(2.0, fit.FittedCounts[0], 1e-9);
        Assert.Equal(CellSupport.ForcedZero, fit.Support.Cells[4]);
        Assert.Equal(CellSupport.Inactive, fit.Support.Cells[5]);
        Assert.False(fit.Spec.Table.Support[5]);
        Assert.Equal(1, fit.FaceDegreesOfFreedom);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void AFaceRefitKeepsTheScoreAssociationOnTheRemainingRows(bool center)
    {
        var a = TableAxis.Create<int>("A", [0, 1, 2]);
        var b = Axis("B");
        var table = CountTable.Create([a, b], [0, 0, 5, 15, 10, 10]);
        var spec = LogLinearSpec.Create(table, GeneratorSet.Maximal(Generator.Of(a), Generator.Of(b)), SamplingPlan.FixedTotal);
        var association = ScoreTerms.LinearByLinear(a, [10, 11, 12], b, [3, 4], center);
        var options = new LogLinearOptions { BoundaryHandling = BoundaryHandling.Extend };

        var fit = Assert.IsType<TableFitResult.Extended>(LogLinear.FitScored(spec, [association], options, Token)).Fit;

        Assert.Same(association, Assert.Single(fit.NominalBasis.Scores));
        Assert.Same(association, Assert.Single(fit.FaceBasis.Scores));
        Assert.Equal(5, fit.NominalBasis.ColumnRank.Rank);
        Assert.Equal([0, 1], fit.Support.ForcedZeros.ToArray());
        // On the remaining two-by-two table the score association saturates the model.
        Assert.Equal(0, fit.FaceDegreesOfFreedom);
        for (var cell = 0; cell < table.Counts.Length; cell++)
            Assert.Equal((double)table.Counts[cell], fit.FittedCounts[cell], 1e-9);
    }

    [Fact]
    public void C32OnlyAnExplicitPolicyFitsTheSixPositiveCells()
    {
        var a = Axis("A");
        var b = Axis("B");
        var c = Axis("C");
        var table = CountTable.Create([a, b, c], [0, 2, 3, 4, 5, 6, 7, 0]);
        var terms = GeneratorSet.Maximal(Generator.Of(a, b), Generator.Of(a, c), Generator.Of(b, c));
        var spec = LogLinearSpec.Create(table, terms, SamplingPlan.FixedTotal);
        Assert.IsType<TableFitResult.Failure>(LogLinear.Fit(spec));
        var options = new LogLinearOptions { BoundaryHandling = BoundaryHandling.Extend };
        var fit = Assert.IsType<TableFitResult.Extended>(LogLinear.Fit(spec, options, Token)).Fit;
        Assert.Equal([0, 7], fit.Support.ForcedZeros.ToArray());
        Assert.Equal(1, fit.NominalDegreesOfFreedom);
        Assert.Equal(0, fit.FaceDegreesOfFreedom);
        Assert.Equal(6, fit.FaceBasis.ColumnRank.Rank);
        Assert.Same(spec, fit.Spec);
        for (var i = 0; i < 8; i++)
            Assert.Equal((double)table.Counts[i], fit.FittedCounts[i], 1e-9);
        var limited = options with { Support = new SupportOptions { MaxCells = 7 } };
        Assert.Equal(SupportError.CellLimit, Assert.IsType<TableFitResult.Failure>(LogLinear.Fit(spec, limited, Token)).SupportFailure!.Error);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    public void C35AnIterationToleranceCannotReconcileContradictoryTotals(int scale)
    {
        var design = new DesignMatrixBuilder().Intercept().Continuous<int>("x", [scale, scale]).Build();
        const double Total = 2_000_000_000_000;
        var statistics = SufficientStatistics.Create(design, [Total, scale * (Total + 1)]);
        var failure = Assert.IsType<MatrixFitResult.Failure>(MatrixIpf.Fit(statistics, new IpfOptions(), Token));
        Assert.Equal(MatrixFitError.IncompatibleTargets, failure.Error);
        Assert.Null(failure.Diagnostics);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    public void C35ALargeOffsetInTheDesignCannotChangeTheOddsRatio(int scale)
    {
        var design = new DesignMatrixBuilder().Intercept().Continuous<int>("B", [0, scale, 0, scale])
            .Continuous<int>("A", [0, 0, 1, 1]).Build();
        var offset = Offset.Fixed(new[] { 1e17, 1e17, 0, 0 });
        var statistics = SufficientStatistics.Create(design, [8, 4 * scale, 4], offset);
        var fit = Assert.IsType<MatrixFitResult.Regular>(MatrixIpf.Fit(statistics, new IpfOptions(), Token));
        Assert.Equal(scale == 1 ? MatrixIpfMethod.IndicatorUpdates : MatrixIpfMethod.CoordinateSolve, fit.Method);
        // The offset is a multiple of 1 − A. Both margins split evenly and the odds ratio is one.
        Assert.All(fit.FittedCounts.ToArray(), mean => Assert.Equal(2.0, mean, 1e-10));

        // A component outside the design still contributes its odds ratio of four.
        var changed = Offset.Fixed(new[] { 1e17, 1e17, 0, Math.Log(4) });
        var interaction = SufficientStatistics.Create(design, [8, 4 * scale, 4], changed);
        var adjusted = Assert.IsType<MatrixFitResult.Regular>(MatrixIpf.Fit(interaction, new IpfOptions(), Token));
        for (var i = 0; i < 4; i++)
            Assert.Equal(i is 0 or 3 ? 8.0 / 3 : 4.0 / 3, adjusted.FittedCounts[i], 1e-10);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    public void C35AnUnresolvedTinyMeanCannotCertifyAPositiveFit(int scale)
    {
        // Both targets fix the first mean at the total. The other mean must be zero,
        // even though adding exp(−40) to one rounds back to one.
        var design = new DesignMatrixBuilder().Intercept().Continuous<int>("x", [scale, 0]).Build();
        var statistics = SufficientStatistics.Create(design, [1, scale], Offset.Fixed(new[] { 0.0, -40 }));
        var options = new IpfOptions { MaxSweeps = 3 };
        var failure = Assert.IsType<MatrixFitResult.Failure>(MatrixIpf.Fit(statistics, options, Token));
        Assert.Equal(MatrixFitError.NotConverged, failure.Error);
        Assert.Equal(Math.Exp(-40), failure.Diagnostics!.MaximumScaledMarginError, 1e-30);
    }

    [Fact]
    public void C35SignedCoordinatesRespectOffsetsAndRescaling()
    {
        // Offset factors 2, 1, 3 times 8 × 2^x give 8, 8, 48. Their sum is 64 and their signed total is 40.
        var offset = Offset.Fixed(new[] { Math.Log(2), 0, Math.Log(3) });
        foreach (var scale in new[] { 1.0, 7.0, -3.0 })
        {
            var design = new DesignMatrixBuilder().Intercept().Continuous<double>("x", [-scale, 0, scale]).Build();
            var statistics = SufficientStatistics.Create(design, [64, 40 * scale], offset);
            var fit = Assert.IsType<MatrixFitResult.Regular>(MatrixIpf.Fit(statistics, new IpfOptions(), Token));
            Assert.Equal(8, fit.FittedCounts[0], 1e-8);
            Assert.Equal(8, fit.FittedCounts[1], 1e-8);
            Assert.Equal(48, fit.FittedCounts[2], 1e-8);
            // The perturbation (+1, −2, +1) leaves both sufficient statistics unchanged.
            var model = new RegressionSpec(design, Response.Poisson<long>([9, 6, 49]), Link.Log, offset);
            var poisson = GeneralizedLinearModel.FitPoisson(model, Token).GetFitOrThrow();
            for (var i = 0; i < 3; i++)
                Assert.Equal(poisson.FittedValues[i], fit.FittedCounts[i], 1e-8);
            var limited = MatrixIpf.Fit(statistics, new IpfOptions { MaxWorkspaceBytes = 1 }, Token);
            Assert.Equal(MatrixFitError.WorkspaceLimit, Assert.IsType<MatrixFitResult.Failure>(limited).Error);
        }
    }

    [Fact]
    public void C09AndC35MatchIndicatorAndSignedTotals()
    {
        var dummy = new DesignMatrixBuilder().Intercept().Continuous<int>("x", [0, 0, 1, 1])
            .Continuous<int>("y", [0, 1, 0, 1]).Continuous<int>("repeat", [0, 1, 0, 1]).Build();
        var signed = new DesignMatrixBuilder().Intercept().Continuous<int>("x", [-3, -3, 3, 3])
            .Continuous<int>("y", [-1, 1, -1, 1]).Build();
        var targets = SufficientStatistics.Create(signed, [30, 18, 10]);
        var counts = SufficientStatistics.Create(dummy, [30, 18, 20, 20]);
        var indicator = Assert.IsType<MatrixFitResult.Regular>(MatrixIpf.Fit(counts, new IpfOptions(), Token));
        var scored = Assert.IsType<MatrixFitResult.Regular>(MatrixIpf.Fit(targets, new IpfOptions(), Token));
        Assert.Equal(MatrixIpfMethod.IndicatorUpdates, indicator.Method);
        Assert.Equal(MatrixIpfMethod.CoordinateSolve, scored.Method);
        foreach (var fit in new[] { indicator, scored })
        {
            double[] expected = [4, 8, 6, 12];
            for (var i = 0; i < 4; i++)
                Assert.Equal(expected[i], fit.FittedCounts[i], 1e-9);
        }

        var bad = SufficientStatistics.Create(dummy, [30, 18, 20, 21]);
        var empty = SufficientStatistics.Create(dummy, [30, 0, 20, 20]);
        Assert.Equal(MatrixFitError.IncompatibleTargets, Assert.IsType<MatrixFitResult.Failure>(MatrixIpf.Fit(bad)).Error);
        Assert.Equal(MatrixFitError.BoundaryTarget, Assert.IsType<MatrixFitResult.Failure>(MatrixIpf.Fit(empty)).Error);
    }
}
