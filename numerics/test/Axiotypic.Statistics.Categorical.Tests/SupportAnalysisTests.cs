// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Collections;
using System.Numerics;
using Axiotypic.Statistics.Modeling;
using Axiotypic.Statistics.Modeling.Tables;
using Axiotypic.Statistics.Regression;
using Axiotypic.Testing;

namespace Axiotypic.Statistics.Categorical.Tests;

public sealed class SupportAnalysisTests
{
    private static readonly SupportOptions Options = new();

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public void C32OppositeCornersAreForcedToZeroBehindPositiveMargins()
    {
        var axes = Axes(2, 2, 2);
        var table = CountTable.Create(axes, [0, 9, 14, 6, 11, 8, 5, 0]);
        Assert.All(Margins(table, "AB AC BC"), margin => Assert.DoesNotContain(0L, margin.Counts.ToArray()));
        var found = Find(table, "AB AC BC");
        Assert.Equal([0, 7], found.ForcedZeros.ToArray());
        CheckFace(table, "AB AC BC", found, cells: 6, rank: 6);

        // One count in a corner makes every cell possible, although the other corner is still an observed zero.
        var changed = CountTable.Create(axes, [0, 9, 14, 6, 11, 8, 5, 1]);
        var full = Find(changed, "AB AC BC");
        Assert.True(full.ForcedZeros.IsEmpty);
        CheckFace(changed, "AB AC BC", full, cells: 8, rank: 7);
    }

    [Fact]
    public void C31OverlappingZeroMarginsGiveTheExpectedFace()
    {
        // Three combinations of T, S and A have no observations. Two cells beside them are also zero.
        var axes = Axes(4, 2, 3, 3);
        var shape = CountTable.Create(axes, new long[72]);
        var counts = Enumerable.Range(0, 72).Select(cell => 1L + (7 * cell % 11)).ToArray();
        foreach (var start in new[] { 9, 42, 66 })
            Array.Clear(counts, start, 3);
        counts[shape.GetIndex(0, 0, 0, 2)] = counts[shape.GetIndex(3, 0, 1, 0)] = 0;
        var table = CountTable.Create(axes, counts);

        var found = Find(table, "ABC AD CD");
        Assert.Equal([9, 10, 11, 42, 43, 44, 66, 67, 68], found.ForcedZeros.ToArray());
        CheckFace(table, "ABC AD CD", found, cells: 63, rank: 33);

        // With every total of T, A and R in the model, the two other zeros also have a zero margin.
        found = Find(table, "ABC ACD");
        Assert.Equal([2, 9, 10, 11, 42, 43, 44, 57, 66, 67, 68], found.ForcedZeros.ToArray());
        CheckFace(table, "ABC ACD", found, cells: 61, rank: 43);
        Assert.Equal(0, found.Pivots);
    }

    [Fact]
    public void C31AllTriplesLeaveTwentyFourOfThirtySixCells()
    {
        // Only cells 12, 18, 30 and 31 have a zero margin. The other eight need a weighted sum.
        int[] zeros = [2, 7, 9, 10, 12, 15, 18, 22, 29, 30, 31, 32];
        var counts = Enumerable.Range(0, 36).Select(cell => zeros.Contains(cell) ? 0 : 1L + (5 * cell % 7)).ToArray();
        var table = CountTable.Create(Axes(3, 2, 3, 2), counts);
        var found = Find(table, "ABC ABD ACD BCD");
        Assert.Equal(zeros, found.ForcedZeros.ToArray());
        CheckFace(table, "ABC ABD ACD BCD", found, cells: 24, rank: 24);
    }

    [Fact]
    public void C31ASparseBinaryTableAgreesWithLogisticRegression()
    {
        // 53 synthetic cases with five binary predictors. The first set of outcomes overlaps. In the second, an outcome of
        // one never occurs if A + B < C + D, and an outcome of zero never occurs if A + B > C + D.
        long[] low = [2, 1, 1, 0, 0, 0, 2, 0, 0, 0, 1, 1, 0, 1, 0, 1, 2, 1, 1, 0, 1, 0, 0, 3, 0, 0, 1, 0, 1, 1, 2, 4];
        long[] high = [6, 1, 1, 0, 0, 0, 0, 0, 3, 0, 0, 0, 0, 0, 0, 0, 1, 1, 1, 0, 2, 0, 0, 2, 1, 0, 0, 2, 0, 2, 3, 0];
        Assert.Empty(Compare(low, high));

        low = [3, 0, 0, 0, 3, 0, 1, 1, 0, 0, 0, 0, 2, 1, 1, 2, 0, 0, 1, 0, 1, 1, 1, 1, 0, 0, 0, 0, 0, 0, 2, 4];
        high = [0, 0, 0, 0, 0, 0, 0, 0, 2, 0, 1, 0, 2, 1, 0, 0, 3, 1, 1, 0, 3, 1, 0, 0, 1, 0, 0, 2, 2, 3, 4, 1];
        var expected = Enumerable.Range(0, 64).Where(cell =>
        {
            var (profile, outcome) = (cell / 2, cell % 2);
            var score = (profile >> 4 & 1) + (profile >> 3 & 1) - (profile >> 2 & 1) - (profile >> 1 & 1);
            return low[profile] + high[profile] > 0 && (outcome == 1 ? score < 0 : score > 0);
        });
        Assert.Equal(expected, Compare(low, high));

        static int[] Compare(long[] low, long[] high)
        {
            Assert.Equal(53, low.Sum() + high.Sum());
            var axes = Axes(2, 2, 2, 2, 2, 2);
            var table = CountTable.Create(axes, [.. low.Zip(high, (zero, one) => new[] { zero, one }).SelectMany(pair => pair)]);
            var plan = SamplingPlan.FixedBy([.. axes.Take(5)]);
            var found = Find(table, "ABCDE AF BF CF DF EF", plan);
            Assert.True(found.Pivots > 0);

            int[] used = [.. Enumerable.Range(0, 32).Where(profile => low[profile] + high[profile] > 0)];
            Assert.Equal(64 - (2 * used.Length), found.Cells.Count(CellSupport.Inactive));
            var builder = new DesignMatrixBuilder().Intercept();
            for (var axis = 0; axis < 5; axis++)
                builder.Continuous<int>(axes[axis].Name, [.. used.Select(profile => profile >> (4 - axis) & 1)]);
            var response = Response.Binomial([.. used.Select(profile => (int)high[profile])],
                [.. used.Select(profile => (int)(low[profile] + high[profile]))]);
            var logistic = GeneralizedLinearModel.FitBinomial(new RegressionSpec(builder.Build(), response, Link.Logit), Token);
            Assert.Equal(found.ForcedZeros.IsEmpty, logistic.Value is BinomialFit);
            Assert.Equal(!found.ForcedZeros.IsEmpty, logistic.Value is Separated);
            return found.ForcedZeros.ToArray();
        }
    }

    [Fact]
    public void C12TwoTablesWithTheSameMarginsHaveTheSameSupport()
    {
        // Eight counts change by one, so each table has a zero where the other has a count.
        long[] counts = [3, 1, 0, 2, 0, 4, 2, 0, 1, 1, 5, 0, 2, 3, 1, 0, 4, 2, 1, 0, 1, 0, 3, 0];
        long[] other = [2, 2, 0, 2, 1, 3, 2, 0, 2, 0, 5, 0, 1, 4, 1, 0, 4, 2, 1, 0, 1, 0, 3, 0];
        var axes = Axes(3, 2, 4);
        var (first, second) = (CountTable.Create(axes, counts), CountTable.Create(axes, other));
        var margins = Margins(first, "AB AC BC");
        for (var i = 0; i < 3; i++)
            Assert.Equal(margins[i].Counts, Margins(second, "AB AC BC")[i].Counts);

        // The fourth level of C occurs only with the first levels of A and B.
        int[] expected = [7, 11, 15, 19, 23];
        Assert.Equal(expected, Find(first, "AB AC BC").ForcedZeros.ToArray());
        Assert.Equal(expected, Find(second, "AB AC BC").ForcedZeros.ToArray());

        var found = Assert.IsType<SupportResult.Found>(SupportAnalysis.FindFromMargins(axes, margins, null, Options, Token));
        SupportProof.Check(found, axes, [.. Enumerable.Range(0, 24)], margins);
        Assert.Equal(expected, found.ForcedZeros.ToArray());

        // The order of the axes in a margin does not matter, and a total that follows from another adds nothing.
        margins = [first.Project(axes[2], axes[1]), first.Project(axes[2], axes[0]), first.Project(axes[1], axes[0]), first.Project(axes[1])];
        found = Assert.IsType<SupportResult.Found>(SupportAnalysis.FindFromMargins(axes, margins));
        SupportProof.Check(found, axes, [.. Enumerable.Range(0, 24)], margins);
        Assert.Equal(expected, found.ForcedZeros.ToArray());
    }

    [Fact]
    public void C12ContradictoryMarginsHaveAProof()
    {
        var axes = Axes(2, 2, 2);
        CountTable Pair(int left, int right, params long[] totals) => CountTable.Create([axes[left], axes[right]], totals);

        // Every single-factor total is 4. B and C would have to differ more often than A differs from either.
        Reject(null, Pair(0, 1, 3, 1, 1, 3), Pair(0, 2, 3, 1, 1, 3), Pair(1, 2, 1, 3, 3, 1));
        // The totals of A differ between two margins. So do the numbers of observations.
        Reject(null, Pair(0, 1, 3, 1, 1, 3), Pair(0, 2, 3, 2, 1, 2));
        Reject(null, Pair(0, 1, 3, 1, 1, 3), Pair(1, 2, 3, 1, 1, 4));
        // A positive total counts only impossible cells, or only cells with a zero total in another margin.
        Reject([true, true, true, true, true, true, false, false], Pair(0, 1, 3, 1, 1, 3));
        Reject(null, Pair(0, 1, 4, 0, 0, 4), Pair(0, 2, 4, 0, 0, 4), Pair(1, 2, 0, 4, 4, 0));

        void Reject(bool[]? allowed, params CountTable[] margins)
        {
            var support = allowed is null ? null : CellMask.Create(allowed);
            var result = SupportAnalysis.FindFromMargins(axes, margins, support, Options, Token);
            int[] active = [.. Enumerable.Range(0, 8).Where(cell => allowed?[cell] != false)];
            SupportProof.Check(Assert.IsType<SupportResult.Infeasible>(result), axes, active, margins);
        }
    }

    [Fact]
    public void AFractionShowsWhatNoTableOfCountsCan()
    {
        // Five observations of four binary factors, with all six pair totals. No other table of counts has these totals,
        // so a search through such tables would call every observed zero a forced one.
        int[] observed = [0, 5, 6, 11, 12];
        var counts = Enumerable.Range(0, 16).Select(cell => observed.Contains(cell) ? 1L : 0).ToArray();
        var table = CountTable.Create(Axes(2, 2, 2, 2), counts);
        var totals = Signature(observed);
        var tables = new List<int[]>();
        for (var code = 0; code < 1 << 20; code++)
        {
            int[] cells = [code & 15, code >> 4 & 15, code >> 8 & 15, code >> 12 & 15, code >> 16];
            if (cells[0] <= cells[1] && cells[1] <= cells[2] && cells[2] <= cells[3] && cells[3] <= cells[4]
                && Signature(cells) == totals)
            {
                tables.Add(cells);
            }
        }

        Assert.Equal(observed, Assert.Single(tables));
        var found = Find(table, "AB AC AD BC BD CD");
        Assert.True(found.ForcedZeros.IsEmpty);
        Assert.True(found.WitnessScale > 1);

        // The pair totals follow from how often each factor, and each pair of factors, is one. Use three bits for each.
        static long Signature(int[] cells) => cells.Sum(cell =>
        {
            var sum = 0L;
            for (int i = 0, place = 0; i < 4; i++)
            {
                for (var j = i; j < 4; j++, place += 3)
                    sum += (long)(cell >> i & cell >> j & 1) << place;
            }

            return sum;
        });
    }

    [Theory]
    [InlineData("AB AC BC", 3)]
    [InlineData("AB BC", 2)]
    [InlineData("A B C", 2)]
    [InlineData("AB C", 3)]
    public void EveryPatternOfZerosAgreesWithEverySmallestChange(string model, int levels)
    {
        ArgumentNullException.ThrowIfNull(model);
        int[] sizes = [2, 2, levels];
        var axes = Axes(sizes);
        var size = 4 * levels;
        int[][] margins = [.. model.Split(' ').Select(term => term.Select(letter => letter - 'A').ToArray())];
        var changes = FeasibilityReference.Changes(FeasibilityReference.Columns(sizes, margins));
        for (var pattern = 0; pattern < 1 << size; pattern++)
        {
            var counts = Enumerable.Range(0, size).Select(cell => pattern >> cell & 1L).ToArray();
            var spec = Model(CountTable.Create(axes, counts), model, SamplingPlan.Poisson);
            var found = Assert.IsType<SupportResult.Found>(SupportAnalysis.Find(spec));
            var expected = FeasibilityReference.Extend(changes, pattern);
            for (var cell = 0; cell < size; cell++)
                Assert.Equal((expected >> cell & 1) == 1 ? CellSupport.Supported : CellSupport.ForcedZero, found.Cells[cell]);
        }
    }

    [Theory]
    [InlineData("AB AC BC")]
    [InlineData("AB BC")]
    [InlineData("A B C")]
    public void ARegularFitExistsExactlyWhenNoZeroIsForced(string model)
    {
        var axes = Axes(2, 2, 2);
        var interiors = 0;
        for (var pattern = 1; pattern < 256; pattern++)
        {
            var counts = Enumerable.Range(0, 8).Select(cell => (pattern >> cell & 1) * (cell + 3L)).ToArray();
            var table = CountTable.Create(axes, counts);
            var found = Find(table, model);
            var fit = LogLinear.Fit(Model(table, model, SamplingPlan.Poisson), new LogLinearOptions(), Token);
            if (found.ForcedZeros.IsEmpty)
            {
                interiors++;
                Assert.IsType<TableFitResult.Regular>(fit);
                continue;
            }

            Assert.Equal(TableFitError.Separated, Assert.IsType<TableFitResult.Failure>(fit).Error);
            // Without the forced zeros the same totals have a fit with finite parameters.
            var face = CellMask.Create([.. found.Cells.ToArray().Select(cell => cell == CellSupport.Supported)]);
            fit = LogLinear.Fit(Model(CountTable.Create(axes, counts, face), model, SamplingPlan.Poisson), new LogLinearOptions(), Token);
            Assert.IsType<TableFitResult.Regular>(fit);
        }

        Assert.InRange(interiors, 20, 235);
    }

    [Fact]
    public void ImpossibleCellsAndEmptyProfilesAreNotForcedZeros()
    {
        // The first profile of A is empty. Cell 4 is impossible. Cell 9 is a zero whose column still has a count.
        var axes = Axes(3, 4);
        var mask = CellMask.Create([.. Enumerable.Range(0, 12).Select(cell => cell != 4)]);
        var table = CountTable.Create(axes, [0, 0, 0, 0, 0, 5, 7, 0, 2, 0, 1, 0], mask);
        var found = Find(table, "A B", SamplingPlan.FixedBy(axes[0]));
        Assert.Equal([7, 11], found.ForcedZeros.ToArray());
        Assert.Equal(5, found.Cells.Count(CellSupport.Inactive));
        Assert.Equal(CellSupport.Supported, found.Cells[9]);

        // Without fixed profiles, the empty one is an observation that forces four more zeros.
        found = Find(table, "A B");
        Assert.Equal([0, 1, 2, 3, 7, 11], found.ForcedZeros.ToArray());
        Assert.Equal(CellSupport.Inactive, found.Cells[4]);
        Assert.Equal(1, found.Cells.Count(CellSupport.Inactive));
    }

    [Fact]
    public void EmptyTablesAndFullTablesNeedNoSearch()
    {
        var axes = Axes(2, 3);
        var positive = Find(CountTable.Create(axes, [1, 2, 3, 4, 5, 6]), "A B");
        Assert.Equal(0, positive.Pivots);
        Assert.Equal(1, positive.WitnessScale);
        Assert.Equal([1, 2, 3, 4, 5, 6], positive.Witness.ToArray());

        var zero = Find(CountTable.Create(axes, new long[6]), "A B");
        Assert.Equal(0, zero.Pivots);
        Assert.Equal(6, zero.ForcedZeros.Length);
        var idle = Find(CountTable.Create(axes, new long[6]), "A B", SamplingPlan.FixedBy(axes[0]));
        Assert.True(idle.ForcedZeros.IsEmpty);
        Assert.Equal(6, idle.Cells.Count(CellSupport.Inactive));
        Assert.Empty(idle.Exclusion);
    }

    [Fact]
    public void AnAxisWithOneLevelAndAnOffsetChangeNothing()
    {
        var single = TableAxis.Create<int>("Z", [0]);
        var axes = Axes(2, 2, 2);
        long[] counts = [0, 1, 1, 1, 1, 1, 1, 0];
        var expected = Find(CountTable.Create(axes, counts), "AB AC BC");
        var table = CountTable.Create([axes[0], single, axes[1], axes[2]], counts);
        var terms = GeneratorSet.Maximal(Generator.Of(axes[0], axes[1], single), Generator.Of(axes[0], axes[2]),
            Generator.Of(axes[1], axes[2]), Generator.Of(single, axes[2]));
        var offset = Offset.LogExposure([1, 2, 3, 4, 5, 6, 7, 8]);
        var spec = LogLinearSpec.Create(table, terms, SamplingPlan.Poisson, offset);
        var found = Assert.IsType<SupportResult.Found>(SupportAnalysis.Find(spec));
        Assert.Equal(expected.Cells.ToArray(), found.Cells.ToArray());
        Assert.Equal(expected.Witness.ToArray(), found.Witness.ToArray());
        Assert.Equal(expected.Exclusion.Select(item => item.Weight), found.Exclusion.Select(item => item.Weight));
    }

    [Fact]
    public void TheSizeOfTheCountsDoesNotMatter()
    {
        const long large = long.MaxValue / 8;
        var axes = Axes(2, 2, 2);
        var small = Find(CountTable.Create(axes, [0, 1, 1, 1, 1, 1, 1, 0]), "AB AC BC");
        var table = CountTable.Create(axes, [0, large, 1, large, large, large, large, 0]);
        var found = Find(table, "AB AC BC");
        Assert.Equal(small.Cells.ToArray(), found.Cells.ToArray());
        Assert.Equal(small.Pivots, found.Pivots);

        // From margins alone the size does matter, and the search changes to longer numbers.
        var margins = Margins(table, "AB AC BC");
        found = Assert.IsType<SupportResult.Found>(SupportAnalysis.FindFromMargins(axes, margins));
        SupportProof.Check(found, axes, [.. Enumerable.Range(0, 8)], margins);
        Assert.Equal(small.Cells.ToArray(), found.Cells.ToArray());
    }

    [Fact]
    public void TheDefaultCellLimitIsTwoHundredAndFiftySix()
    {
        Assert.Equal((256, 128, 100_000), (Options.MaxCells, Options.MaxConstraints, Options.MaxPivots));
        // One zero in the largest square table under independence needs a search over every cell.
        var counts = Enumerable.Repeat(1L, 256).ToArray();
        counts[17] = 0;
        var found = Find(CountTable.Create(Axes(16, 16), counts), "A B");
        Assert.True(found.ForcedZeros.IsEmpty);
        Assert.True(found.Pivots > 0);

        var axis = Axes(257);
        var table = CountTable.Create(axis, new long[257]);
        var stopped = Assert.IsType<SupportResult.Indeterminate>(SupportAnalysis.Find(Model(table, "A", SamplingPlan.Poisson)));
        Assert.Equal((SupportError.CellLimit, 256L, 257L, 0), (stopped.Error, stopped.Limit, stopped.Requested, stopped.Pivots));
        Assert.True(stopped.Cells.IsEmpty);
        stopped = Assert.IsType<SupportResult.Indeterminate>(SupportAnalysis.FindFromMargins(axis, [table]));
        Assert.Equal((SupportError.CellLimit, 257L), (stopped.Error, stopped.Requested));

        // Only possible cells count. A caller can also raise the limit.
        var mask = CellMask.Create([.. Enumerable.Range(0, 257).Select(cell => cell != 100)]);
        Assert.IsType<SupportResult.Found>(SupportAnalysis.FindFromMargins(axis, [table], mask, Options, Token));
        Assert.IsType<SupportResult.Found>(SupportAnalysis.FindFromMargins(axis, [table], null, Options with { MaxCells = 257 }, Token));

        // The size of this shape is far beyond an array, and nothing is allocated for it.
        TableAxis[] huge = [.. Enumerable.Range(0, 80).Select(i => TableAxis.Create<int>($"x{i}", [0, 1]))];
        stopped = Assert.IsType<SupportResult.Indeterminate>(
            SupportAnalysis.FindFromMargins(huge, [CountTable.Create([huge[0]], [1, 1])]));
        Assert.Equal(long.MaxValue, stopped.Requested);
    }

    [Theory]
    [InlineData(2, true)]
    [InlineData(3, false)]
    public void TheDefaultConstraintLimitIsOneHundredAndTwentyEight(int extra, bool isWithin)
    {
        // Separate two by two blocks of possible cells have three independent totals each. A row alone has one for each
        // cell. So 42 blocks and a row of two have 128, and a row of three has 129.
        const int blocks = 42;
        var (rows, columns) = ((2 * blocks) + 1, (2 * blocks) + extra);
        var allowed = new bool[rows * columns];
        for (var row = 0; row < rows; row++)
        {
            for (var column = 0; column < columns; column++)
                allowed[(row * columns) + column] = Math.Min(row / 2, blocks) == Math.Min(column / 2, blocks);
        }

        var counts = Array.ConvertAll(allowed, cell => cell ? 1L : 0);
        counts[0] = 0;
        var table = CountTable.Create(Axes(rows, columns), counts, CellMask.Create(allowed));
        if (isWithin)
        {
            // The first cell is the only zero in its block, so its diagonal can grow.
            Assert.True(Find(table, "A B").ForcedZeros.IsEmpty);
            return;
        }

        var stopped = Assert.IsType<SupportResult.Indeterminate>(SupportAnalysis.Find(Model(table, "A B", SamplingPlan.Poisson)));
        Assert.Equal((SupportError.ConstraintLimit, 128L, 129L), (stopped.Error, stopped.Limit, stopped.Requested));
        Assert.Equal(CellSupport.Unresolved, stopped.Cells[0]);
        Assert.Equal(1, stopped.Cells.Count(CellSupport.Unresolved));
        Assert.Equal(CellSupport.Supported, stopped.Cells[1]);
    }

    [Fact]
    public void AStoppedSearchKeepsOnlyWhatItProved()
    {
        // The last level of C does not occur, so its cells have zero margins. The rest is the opposite corners table.
        var axes = Axes(2, 2, 3);
        var table = CountTable.Create(axes, [0, 1, 0, 1, 1, 0, 1, 1, 0, 1, 0, 0]);
        var spec = Model(table, "AB AC BC", SamplingPlan.Poisson);
        var complete = Find(table, "AB AC BC");
        Assert.Equal([0, 2, 5, 8, 10, 11], complete.ForcedZeros.ToArray());
        for (var limit = 1; limit < complete.Pivots; limit++)
        {
            var stopped = Assert.IsType<SupportResult.Indeterminate>(
                SupportAnalysis.Find(spec, Options with { MaxPivots = limit }, Token));
            Assert.Equal((SupportError.PivotLimit, (long)limit, limit + 1L), (stopped.Error, stopped.Limit, stopped.Requested));
            Assert.Equal(limit, stopped.Pivots);
            for (var cell = 0; cell < 12; cell++)
            {
                var expected = cell is 0 or 10 ? CellSupport.Unresolved : complete.Cells[cell];
                Assert.Equal(expected, stopped.Cells[cell]);
            }
        }

        Assert.IsType<SupportResult.Found>(SupportAnalysis.Find(spec, Options with { MaxPivots = complete.Pivots }, Token));
    }

    [Fact]
    public void AnUnsoundProofIsNeverAccepted()
    {
        var axes = Axes(2, 2, 2);
        var corners = CountTable.Create(axes, [0, 1, 1, 1, 1, 1, 1, 0]);
        // Accept the honest answer, so that each refusal below comes from its one change.
        Assert.IsType<SupportResult.Found>(Solve(answer => answer));

        Refuse(answer => answer with { Weights = null });
        Refuse(answer => answer with { Weights = answer.Weights![1..] });
        Refuse(answer => answer with { Weights = new BigInteger[answer.Weights!.Length] });
        Refuse(answer => answer with { Weights = Array.ConvertAll(answer.Weights!, weight => -weight) });
        Refuse(answer => answer with { Weights = [answer.Weights![0] + 1, .. answer.Weights[1..]] });
        // A solver that claims a contradiction or a positive corner cannot change what the counts show.
        Refuse(answer => new FeasibilityAnswer(null, 1, Array.ConvertAll(answer.Weights!, _ => -BigInteger.One), null, 1));
        Refuse(answer => new FeasibilityAnswer([1, 0, 0, 1, 0, 1, 1, 0], 1, null, null, 1));
        Refuse(_ => new FeasibilityAnswer(null, 1, null, null, 1));

        // The counts still prove their own cells, so a false witness costs nothing if the weights are sound.
        Assert.IsType<SupportResult.Found>(Solve(answer => answer with { Witness = null }));
        Assert.IsType<SupportResult.Found>(Solve(answer => answer with { Scale = 0 }));
        Assert.IsType<SupportResult.Found>(Solve(answer => answer with { Witness = [.. answer.Witness!.Select(value => value + 1)] }));

        // Without counts, nothing but the solver can show that the margins agree.
        var margins = Margins(corners, "AB AC BC");
        foreach (var change in new Func<FeasibilityAnswer, FeasibilityAnswer>[]
        {
            answer => answer with { Scale = -answer.Scale },
            answer => answer with { Witness = answer.Witness![1..] },
            answer => answer with { Witness = [.. answer.Witness!.Select(value => value + 1)] },
            answer => answer with { Witness = null },
        })
        {
            var result = SupportAnalysis.FindFromMargins(axes, margins, null, Options, new Altered(change), Token);
            Assert.Equal(SupportError.UnverifiedCertificate, Assert.IsType<SupportResult.Indeterminate>(result).Error);
        }

        SupportResult Solve(Func<FeasibilityAnswer, FeasibilityAnswer> change) =>
            SupportAnalysis.Find(Model(corners, "AB AC BC", SamplingPlan.Poisson), Options, new Altered(change), Token);

        void Refuse(Func<FeasibilityAnswer, FeasibilityAnswer> change)
        {
            var result = Assert.IsType<SupportResult.Indeterminate>(Solve(change));
            Assert.Equal(SupportError.UnverifiedCertificate, result.Error);
            Assert.Null(result.Limit);
            Assert.Null(result.Requested);
            for (var cell = 0; cell < 8; cell++)
                Assert.Equal(cell is 0 or 7 ? CellSupport.Unresolved : CellSupport.Supported, result.Cells[cell]);
        }
    }

    [Fact]
    public void CancellationReturnsNoResult()
    {
        var axes = Axes(2, 2, 2);
        var spec = Model(CountTable.Create(axes, [0, 1, 1, 1, 1, 1, 1, 0]), "AB AC BC", SamplingPlan.Poisson);
        using var early = new CancellationTokenSource();
        early.Cancel();
        // The token comes before the limits.
        var stopped = Assert.Throws<OperationCanceledException>(() =>
            SupportAnalysis.Find(spec, Options with { MaxCells = 1 }, early.Token));
        Assert.Equal(early.Token, stopped.CancellationToken);
        Assert.Throws<OperationCanceledException>(() =>
            SupportAnalysis.FindFromMargins(axes, Margins(spec.Table, "AB"), null, Options, early.Token));
        var problem = new FeasibilityProblem([[(0, 1)]], [1]);
        Assert.Throws<OperationCanceledException>(() => new IntegerSimplex().Solve(problem, Options, early.Token));

        // A request that arrives during the search also discards an answer that is complete.
        using var late = new CancellationTokenSource();
        var solver = new Altered(answer =>
        {
            late.Cancel();
            return answer;
        });
        stopped = Assert.Throws<OperationCanceledException>(() => SupportAnalysis.Find(spec, Options, solver, late.Token));
        Assert.Equal(late.Token, stopped.CancellationToken);
    }

    [Fact]
    public void CallersCannotChangeAProof()
    {
        var axes = Axes(2, 2, 2);
        var found = Find(CountTable.Create(axes, [0, 1, 1, 1, 1, 1, 1, 0]), "AB AC BC");
        var infeasible = Assert.IsType<SupportResult.Infeasible>(SupportAnalysis.FindFromMargins(axes,
            [CountTable.Create([axes[0]], [2, 1]), CountTable.Create([axes[1]], [2, 2])]));
        foreach (var proof in new[] { found.Exclusion, infeasible.Contradiction })
        {
            Assert.NotEmpty(proof);
            // A read-only wrapper would expose the writable array here.
            Assert.Throws<NotSupportedException>(() => ((ICollection)proof).SyncRoot);
            Assert.Throws<NotSupportedException>(() => ((IList<MarginWeight>)proof)[0] = proof[^1]);
            Assert.All(proof, item => Assert.Throws<NotSupportedException>(() => ((ICollection)item.Axes).SyncRoot));
        }
    }

    [Fact]
    public void AProofCanGiveAnImpossibleCellAnyWeight()
    {
        // The first level of B has a total of one, but both of its cells are impossible.
        var axes = Axes(2, 2);
        CountTable[] margins = [CountTable.Create([axes[1]], [1, 0])];
        var mask = CellMask.Create([false, true, false, true]);
        var infeasible = Assert.IsType<SupportResult.Infeasible>(
            SupportAnalysis.FindFromMargins(axes, margins, mask, Options, Token));
        SupportProof.Check(infeasible, axes, [1, 3], margins);
        var item = Assert.Single(infeasible.Contradiction);
        Assert.Equal((0, 1L, BigInteger.MinusOne), (item.Cell, item.Total, item.Weight));

        // The first level of A has a total of zero, which excludes cell 0. It also counts cell 1, which is impossible.
        margins = [CountTable.Create([axes[0]], [0, 3])];
        mask = CellMask.Create([true, false, true, true]);
        var found = Assert.IsType<SupportResult.Found>(SupportAnalysis.FindFromMargins(axes, margins, mask, Options, Token));
        SupportProof.Check(found, axes, [0, 2, 3], margins);
        Assert.Equal([0], found.ForcedZeros.ToArray());
        Assert.Equal(CellSupport.Inactive, found.Cells[1]);
        item = Assert.Single(found.Exclusion);
        Assert.Equal((0, 0L, BigInteger.One), (item.Cell, item.Total, item.Weight));
    }

    [Fact]
    public void AMarginCanExcludeCells()
    {
        // The margin says that the first level of A never occurs with the first level of B. Its axes are in another order.
        TableAxis[] axes = [.. Axes(2, 2, 2), TableAxis.Create<int>("Z", [0])];
        var pair = CountTable.Create([axes[1], axes[3], axes[0]], [0, 4, 3, 5], CellMask.Create([false, true, true, true]));
        CountTable[] margins = [pair, CountTable.Create([axes[2]], [6, 6])];
        var found = Assert.IsType<SupportResult.Found>(SupportAnalysis.FindFromMargins(axes, margins));
        SupportProof.Check(found, axes, [.. Enumerable.Range(2, 6)], margins);
        Assert.Equal([CellSupport.Inactive, CellSupport.Inactive], found.Cells[..2].ToArray());
        Assert.Equal(6, found.Cells.Count(CellSupport.Supported));
        // A finite fit exists, so no cell can be a forced zero.
        Assert.IsType<MarginFitResult.Regular>(Ipf.Fit(MarginProblem.Create(axes, margins)));

        // The mask of the table and that of the margin add up, and only the cells that both allow count toward the limit.
        var mask = CellMask.Create([true, true, true, false, true, true, true, true]);
        found = Assert.IsType<SupportResult.Found>(
            SupportAnalysis.FindFromMargins(axes, margins, mask, Options with { MaxCells = 5 }, Token));
        SupportProof.Check(found, axes, [2, 4, 5, 6, 7], margins);
        Assert.Equal(3, found.Cells.Count(CellSupport.Inactive));
        var stopped = Assert.IsType<SupportResult.Indeterminate>(
            SupportAnalysis.FindFromMargins(axes, margins, mask, Options with { MaxCells = 4 }, Token));
        Assert.Equal((SupportError.CellLimit, (long?)4, (long?)5), (stopped.Error, stopped.Limit, stopped.Requested));

        // Another margin needs observations in the cells that the first one excludes.
        margins = [pair, CountTable.Create([axes[0], axes[1]], [1, 3, 4, 5])];
        var infeasible = Assert.IsType<SupportResult.Infeasible>(SupportAnalysis.FindFromMargins(axes, margins));
        SupportProof.Check(infeasible, axes, [.. Enumerable.Range(2, 6)], margins);
        Assert.Equal(1, Assert.Single(infeasible.Contradiction).Total);
    }

    [Fact]
    public void TheSearchSettlesFitsThatDoNotConverge()
    {
        // Every pair of margins agrees, but A and C can differ in at most four of the 20 observations, not in 18.
        var axes = Axes(2, 2, 2);
        CountTable[] margins =
        [
            CountTable.Create([axes[0], axes[1]], [9, 1, 1, 9]),
            CountTable.Create([axes[1], axes[2]], [9, 1, 1, 9]),
            CountTable.Create([axes[0], axes[2]], [1, 9, 9, 1]),
        ];
        Assert.Equal(MarginFitError.NotConverged, Fail(margins));
        var infeasible = Assert.IsType<SupportResult.Infeasible>(SupportAnalysis.FindFromMargins(axes, margins));
        SupportProof.Check(infeasible, axes, [.. Enumerable.Range(0, 8)], margins);

        margins = Margins(CountTable.Create(axes, [0, 1, 1, 1, 1, 1, 1, 0]), "AB AC BC");
        Assert.Equal(MarginFitError.NotConverged, Fail(margins));
        var found = Assert.IsType<SupportResult.Found>(SupportAnalysis.FindFromMargins(axes, margins));
        Assert.Equal([0, 7], found.ForcedZeros.ToArray());

        // One sweep is not enough here, although a finite fit exists.
        margins = Margins(CountTable.Create(axes, [9, 1, 2, 3, 1, 5, 4, 8]), "AB AC BC");
        Assert.Equal(MarginFitError.NotConverged, Fail(margins, new IpfOptions { MaxSweeps = 1 }));
        found = Assert.IsType<SupportResult.Found>(SupportAnalysis.FindFromMargins(axes, margins));
        Assert.True(found.ForcedZeros.IsEmpty);
        Assert.IsType<MarginFitResult.Regular>(Ipf.Fit(MarginProblem.Create(axes, margins)));

        MarginFitError Fail(CountTable[] given, IpfOptions? options = null) => Assert.IsType<MarginFitResult.Failure>(
            Ipf.Fit(MarginProblem.Create(axes, given), options ?? new IpfOptions(), Token)).Error;
    }

    [Fact]
    public void ARepeatedMarginAddsNothing()
    {
        var axes = Axes(256);
        var margin = CountTable.Create(axes, new long[256]);
        var found = Assert.IsType<SupportResult.Found>(SupportAnalysis.FindFromMargins(axes, Repeat(1024)));
        Assert.Equal(256, found.ForcedZeros.Length);
        Assert.Equal(256, found.Exclusion.Count);
        Assert.Equal(0, found.Pivots);
        // A repeat costs a few small objects, however many cells there are. One more proof entry per cell would cost far more.
        Assert.InRange(Bytes(1024) - Bytes(1), 0, 1023 * 160);
        Assert.Equal(Estimate(1), Estimate(1024));

        // An axis with one level does not divide a total, so each of these margins has only the grand total.
        TableAxis[] single = [.. Enumerable.Range(0, 512).Select(i => TableAxis.Create<int>($"z{i}", [0]))];
        CountTable[] totals = Array.ConvertAll(single, axis => CountTable.Create([axis], [3]));
        found = Assert.IsType<SupportResult.Found>(SupportAnalysis.FindFromMargins(single, totals));
        Assert.Equal(1, found.Pivots);
        // Twice as many axes and margins need about twice the memory, not four times.
        var half = AllocationCounter.Allocated(() => SupportAnalysis.FindFromMargins(single[..256], totals[..256]));
        var all = AllocationCounter.Allocated(() => SupportAnalysis.FindFromMargins(single, totals));
        Assert.InRange(all / (double)half, 1, 2.5);

        long? Estimate(int copies) => Assert.IsType<SupportResult.Indeterminate>(SupportAnalysis.FindFromMargins(
            axes, Repeat(copies), null, Options with { MaxWorkspaceBytes = 1 }, Token)).Requested;
        CountTable[] Repeat(int copies) => [.. Enumerable.Repeat(margin, copies)];
        long Bytes(int copies)
        {
            var margins = Repeat(copies);
            return AllocationCounter.Allocated(() => SupportAnalysis.FindFromMargins(axes, margins));
        }
    }

    [Fact]
    public void RepeatedMarginsMustAgree()
    {
        TableAxis[] axes = [.. Axes(2, 3), TableAxis.Create<int>("Z", [0])];
        var table = CountTable.Create(axes, [0, 2, 0, 4, 0, 0]);
        var plain = SupportAnalysis.FindFromMargins(axes, [table.Project(axes[0], axes[1])]);
        CountTable[] agreeing = [table.Project(axes[0], axes[1]), table.Project(axes[1], axes[2], axes[0]), table];
        var found = Assert.IsType<SupportResult.Found>(SupportAnalysis.FindFromMargins(axes, agreeing));
        SupportProof.Check(found, axes, [.. Enumerable.Range(0, 6)], agreeing);
        Assert.Equal(Assert.IsType<SupportResult.Found>(plain).Exclusion.Count, found.Exclusion.Count);
        Assert.Equal(plain.Pivots, found.Pivots);

        // B varies slowest in the second margin. The first case moves one observation between two positive cells. The second
        // puts one in a cell that the first margin gives a zero. A zero total can have any weight in a proof.
        Check([0, 3, 3, 0, 0, 0], [2, 3]);
        Check([1, 3, 2, 0, 0, 0], [1]);
        void Check(long[] counts, long[] totals)
        {
            CountTable[] margins = [table.Project(axes[0], axes[1]), CountTable.Create([axes[1], axes[0]], counts), table];
            var result = Assert.IsType<SupportResult.Infeasible>(SupportAnalysis.FindFromMargins(axes, margins));
            SupportProof.Check(result, axes, [.. Enumerable.Range(0, 6)], margins);
            Assert.Equal(totals, result.Contradiction.Select(item => item.Total).Where(total => total != 0).Order());
        }

        // Each total counts three cells here. The first one is lower in the second margin, which any one of its cells allows.
        CountTable[] conflict = [CountTable.Create([axes[0]], [3, 3]), CountTable.Create([axes[0]], [2, 4])];
        var infeasible = Assert.IsType<SupportResult.Infeasible>(SupportAnalysis.FindFromMargins(axes, conflict));
        SupportProof.Check(infeasible, axes, [.. Enumerable.Range(0, 6)], conflict);
        Assert.Equal([2L, 3L], infeasible.Contradiction.Select(item => item.Total).Order());

        // The margins agree about every possible cell. The second also has observations in an impossible one.
        conflict = [CountTable.Create([axes[0]], [5, 0]), CountTable.Create([axes[0]], [5, 1])];
        var mask = CellMask.Create([true, true, true, false, false, false]);
        infeasible = Assert.IsType<SupportResult.Infeasible>(
            SupportAnalysis.FindFromMargins(axes, conflict, mask, Options, Token));
        SupportProof.Check(infeasible, axes, [0, 1, 2], conflict);
        Assert.Equal(1, Assert.Single(infeasible.Contradiction).Total);
    }

    [Fact]
    public void AnArrayLimitsTheCellsToo()
    {
        // The product is 2,147,483,646. An Int32 can hold it, but the longest array has 2,147,483,591 elements.
        var axes = Axes(2, 3, 3, 7, 11, 31, 151, 331);
        CountTable[] margins = [CountTable.Create([axes[0]], [1, 2])];
        var options = Options with { MaxCells = int.MaxValue, MaxWorkspaceBytes = long.MaxValue };
        var stopped = Assert.IsType<SupportResult.Indeterminate>(
            SupportAnalysis.FindFromMargins(axes, margins, null, options, Token));
        Assert.Equal((SupportError.CellLimit, (long?)Array.MaxLength, (long?)2_147_483_646),
            (stopped.Error, stopped.Limit, stopped.Requested));
        Assert.True(stopped.Cells.IsEmpty);
    }

    [Fact]
    public void AWorkspaceBudgetStopsTheSearchBeforeItStarts()
    {
        var table = CountTable.Create(Axes(2, 2, 2), [0, 1, 1, 1, 1, 1, 1, 0]);
        var spec = Model(table, "AB AC BC", SamplingPlan.Poisson);
        CheckBudget(options => SupportAnalysis.Find(spec, options, Token));
        CheckBudget(options => SupportAnalysis.FindFromMargins([.. table.Axes], Margins(table, "AB AC BC"), null, options, Token));

        // Only one cell of a large table is possible. The size of the table and the number of margins then set the storage.
        var axes = Axes([.. Enumerable.Repeat(2, 16)]);
        var mask = new bool[1 << 16];
        mask[0] = true;
        CountTable[] margins = [.. Enumerable.Range(1, 4095).Select(set =>
        {
            TableAxis[] some = [.. axes.Where((_, i) => (set >> i & 1) == 1)];
            var counts = new long[1 << some.Length];
            counts[0] = 1;
            return CountTable.Create(some, counts);
        })];
        var one = CellMask.Create(mask);
        var many = CheckBudget(options => SupportAnalysis.FindFromMargins(axes, margins, one, options, Token));
        var single = CheckBudget(options => SupportAnalysis.FindFromMargins(axes, margins[..1], one, options, Token));
        Assert.InRange(many - single, 4094 * 64, long.MaxValue);
        // With one pivot, the search allocates little that it does not still hold at the end.
        Assert.InRange(AllocationCounter.Allocated(() => SupportAnalysis.FindFromMargins(axes, margins[..1], one, Options, Token)),
            36 << 16, single);

        static long CheckBudget(Func<SupportOptions, SupportResult> find)
        {
            var stopped = Assert.IsType<SupportResult.Indeterminate>(find(Options with { MaxWorkspaceBytes = 1 }));
            Assert.Equal((SupportError.WorkspaceLimit, (long?)1), (stopped.Error, stopped.Limit));
            Assert.True(stopped.Cells.IsEmpty);
            Assert.Equal(0, stopped.Pivots);
            var bytes = Assert.NotNull(stopped.Requested);
            Assert.IsType<SupportResult.Found>(find(Options with { MaxWorkspaceBytes = bytes }));
            stopped = Assert.IsType<SupportResult.Indeterminate>(find(Options with { MaxWorkspaceBytes = bytes - 1 }));
            Assert.Equal(bytes, stopped.Requested);
            return bytes;
        }
    }

    [Fact]
    public void CancellationDuringTheKeyComparisonComesBeforeALimit()
    {
        using var source = new CancellationTokenSource();
        var isArmed = false;
        TableAxis Axis() => TableAxis.Create<Key>("A", [new Key(0, Compared), new Key(1, Compared)]);
        void Compared()
        {
            if (isArmed)
                source.Cancel();
        }

        var margin = CountTable.Create([Axis()], [1, 2]);
        TableAxis[] axes = [Axis()];
        isArmed = true;
        var stopped = Assert.Throws<OperationCanceledException>(() =>
            SupportAnalysis.FindFromMargins(axes, [margin], null, Options with { MaxCells = 1 }, source.Token));
        Assert.Equal(source.Token, stopped.CancellationToken);
    }

    [Fact]
    public void ArgumentErrorsNameTheParameterOfTheCaller()
    {
        var axes = Axes(2, 3);
        var margin = CountTable.Create([axes[0]], [1, 2]);
        var spec = Model(CountTable.Create(axes, new long[6]), "A B", SamplingPlan.Poisson);
        Assert.Throws<ArgumentNullException>("spec", () => SupportAnalysis.Find(null!));
        Assert.Throws<ArgumentNullException>("options", () => SupportAnalysis.Find(spec, null!, Token));
        Assert.Throws<ArgumentOutOfRangeException>("MaxCells", () => SupportAnalysis.Find(spec, Options with { MaxCells = 0 }, Token));
        Assert.Throws<ArgumentOutOfRangeException>("MaxConstraints", () =>
            SupportAnalysis.Find(spec, Options with { MaxConstraints = 0 }, Token));
        Assert.Throws<ArgumentOutOfRangeException>("MaxPivots", () => SupportAnalysis.Find(spec, Options with { MaxPivots = -1 }, Token));
        Assert.Throws<ArgumentOutOfRangeException>("MaxWorkspaceBytes", () =>
            SupportAnalysis.Find(spec, Options with { MaxWorkspaceBytes = 0 }, Token));

        Assert.Throws<ArgumentNullException>("axes", () => SupportAnalysis.FindFromMargins(null!, [margin]));
        Assert.Throws<ArgumentNullException>("margins", () => SupportAnalysis.FindFromMargins(axes, null!));
        Assert.Throws<ArgumentException>("axes", () => SupportAnalysis.FindFromMargins([], [margin]));
        Assert.Throws<ArgumentNullException>("axes", () => SupportAnalysis.FindFromMargins([axes[0], null!], [margin]));
        Assert.Throws<ArgumentException>("axes", () => SupportAnalysis.FindFromMargins([axes[0], axes[0]], [margin]));
        Assert.Throws<ArgumentException>("margins", () => SupportAnalysis.FindFromMargins(axes, []));
        Assert.Throws<ArgumentException>("margins", () => SupportAnalysis.FindFromMargins(axes, [margin, null!]));
        Assert.Throws<ArgumentException>("margins", () => SupportAnalysis.FindFromMargins([axes[1]], [margin]));
        var renamed = TableAxis.Create<int>("A", [5, 6]);
        Assert.Throws<ArgumentException>("margins", () => SupportAnalysis.FindFromMargins([renamed, axes[1]], [margin]));
        Assert.Throws<ArgumentException>("support", () =>
            SupportAnalysis.FindFromMargins(axes, [margin], CellMask.Create(new bool[5]), Options, Token));
    }

    private static TableAxis[] Axes(params int[] levels) =>
        [.. levels.Select((count, i) => TableAxis.Create<int>(((char)('A' + i)).ToString(), [.. Enumerable.Range(0, count)]))];

    private static Generator[] Generators(CountTable table, string model) =>
        [.. model.Split(' ').Select(term => Generator.Of([.. term.Select(letter => table.Axes[letter - 'A'])]))];

    private static CountTable[] Margins(CountTable table, string model) =>
        [.. Generators(table, model).Select(generator => table.Project([.. generator.Axes]))];

    private static LogLinearSpec Model(CountTable table, string model, SamplingPlan plan) =>
        LogLinearSpec.Create(table, GeneratorSet.Maximal(Generators(table, model)), plan);

    // Search, then repeat the proof from the margins of the model alone.
    private static SupportResult.Found Find(CountTable table, string model, SamplingPlan? plan = null)
    {
        var spec = Model(table, model, plan ?? SamplingPlan.Poisson);
        var found = Assert.IsType<SupportResult.Found>(SupportAnalysis.Find(spec, Options, Token));
        SupportProof.Check(found, [.. table.Axes], spec.Sample.ActiveCells.ToArray(), Margins(table, model));
        return found;
    }

    // Treat the forced zeros as impossible. The rank then comes from the numerical basis of an ordinary fit.
    private static void CheckFace(CountTable table, string model, SupportResult.Found found, int cells, int rank)
    {
        Assert.Equal(cells, found.Cells.Count(CellSupport.Supported));
        var face = CellMask.Create([.. found.Cells.ToArray().Select(cell => cell == CellSupport.Supported)]);
        var spec = Model(CountTable.Create([.. table.Axes], table.Counts.ToArray(), face), model, SamplingPlan.Poisson);
        var fit = Assert.IsType<TableFitResult.Regular>(LogLinear.Fit(spec, new LogLinearOptions(), Token)).Fit;
        Assert.Equal(rank, fit.Rank);
        Assert.Equal(cells - rank, fit.DegreesOfFreedom);
        for (var cell = 0; cell < found.Cells.Length; cell++)
            Assert.Equal(found.Cells[cell] == CellSupport.Supported, fit.FittedCounts[cell] > 0);
    }

    private sealed class Key(int value, Action compared) : IEquatable<Key>
    {
        private readonly int _value = value;

        public bool Equals(Key? other)
        {
            compared();
            return other is not null && _value == other._value;
        }

        public override bool Equals(object? obj) => Equals(obj as Key);

        public override int GetHashCode() => _value;
    }

    private sealed class Altered(Func<FeasibilityAnswer, FeasibilityAnswer> change) : IFeasibilitySolver
    {
        public FeasibilityAnswer Solve(FeasibilityProblem problem, SupportOptions options, CancellationToken cancellationToken) =>
            change(new IntegerSimplex().Solve(problem, options, cancellationToken));
    }
}
