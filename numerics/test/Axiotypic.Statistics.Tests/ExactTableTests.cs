// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Text.Json;
using Axiotypic.Numerics;
using Axiotypic.Statistics.Distributions;

namespace Axiotypic.Statistics;

public sealed class ExactTableTests
{
    private static readonly ExactTail[] s_tails =
        [ExactTail.Lower, ExactTail.Upper, ExactTail.Doubled, ExactTail.ProbabilityOrder];

    private static readonly JsonElement s_reference = ReferenceFile.Load("exact_tests.json");

    [Fact]
    public void C06_FisherSubtable_MatchesTheFourMassesInThePlan()
    {
        // Rows of 5 and 8 with ten successes. The masses for two to five successes are 10, 80, 140 and 56 over 286.
        var table = TwoWayTable.Analyze([3, 2, 7, 1], 2, 2);
        var ordered = FisherExact.Test(table, ExactTail.ProbabilityOrder);
        Assert.Equal(3, ordered.Observed);
        Assert.Equal((2, 5), ordered.Support);
        Assert.Equal(80.0 / 286, ordered.ObservedProbability);
        Assert.Equal(ExactTail.ProbabilityOrder, ordered.Tail);
        Assert.Equal(146.0 / 286, ordered.PValue);
        Assert.Equal(90.0 / 286, FisherExact.Test(table, ExactTail.Lower).PValue);
        Assert.Equal(276.0 / 286, FisherExact.Test(table, ExactTail.Upper).PValue);
        Assert.Equal(180.0 / 286, FisherExact.Test(table, ExactTail.Doubled).PValue);

        double[] masses = [10, 80, 140, 56];
        for (var k = 2; k <= 5; k++)
        {
            var possible = TwoWayTable.Analyze([k, 5 - k, 10 - k, k - 2], 2, 2);
            var other = FisherExact.Test(possible, ExactTail.ProbabilityOrder);
            Assert.Equal(masses[k - 2] / 286, other.ObservedProbability);
            Assert.Equal(masses.Where(m => m <= masses[k - 2]).Sum() / 286, other.PValue);
        }
    }

    [Fact]
    public void C06_PairedResponses_GiveTheBinomialTailOfTheDiscordances()
    {
        // Of 205 pairs 28 changed one way and 20 the other. The sum of C(48, j) for j from 28 up is 43956090429826.
        var pairs = TwoWayTable.Analyze([60, 28, 20, 97], 2, 2);
        const double Upper = 43956090429826.0 / (1L << 48);
        var test = McNemar.Exact(pairs, ExactTail.Upper);
        Assert.Equal(28, test.Observed);
        Assert.Equal((0, 48), test.Support);
        Assert.Equal(Upper, test.PValue);
        Assert.Equal(2 * Upper, McNemar.Exact(pairs, ExactTail.Doubled).PValue);
        Assert.Equal(2 * Upper, McNemar.Exact(pairs, ExactTail.ProbabilityOrder).PValue);

        // The pairs that agree carry no information about a change.
        Assert.Equal(test, McNemar.Exact(TwoWayTable.Analyze([0, 28, 20, 0], 2, 2), ExactTail.Upper));
    }

    [Fact]
    public void C46_SmallTables_MatchAListOfAllArrangements()
    {
        // Give each observation a place. The first places are the first row and each set of places can be the first
        // column. Equal masses are equal whole numbers here, so the list settles every tie.
        for (var total = 1; total <= 9; total++)
        {
            for (var row = 0; row <= total; row++)
            {
                for (var column = 0; column <= total; column++)
                {
                    var ways = Enumerable.Range(0, 1 << total)
                        .Where(set => int.PopCount(set) == column)
                        .GroupBy(set => int.PopCount(set & ((1 << row) - 1)))
                        .ToDictionary(g => g.Key, g => g.Count());
                    var all = (double)ways.Values.Sum();

                    foreach (var (k, mass) in ways)
                    {
                        var table = TwoWayTable.Analyze([k, row - k, column - k, total - row - column + k], 2, 2);
                        var lower = ways.Where(w => w.Key <= k).Sum(w => w.Value);
                        var upper = ways.Where(w => w.Key >= k).Sum(w => w.Value);
                        double[] expected =
                        [
                            lower / all, upper / all, Math.Min(1.0, 2 * Math.Min(lower, upper) / all),
                            ways.Values.Where(w => w <= mass).Sum() / all,
                        ];
                        var tests = s_tails.Select(tail => FisherExact.Test(table, tail)).ToArray();
                        Assert.Equal(expected, tests.Select(t => t.PValue));
                        Assert.All(tests, t => Assert.Equal(mass / all, t.ObservedProbability));
                        Assert.All(tests, t => Assert.Equal((ways.Keys.Min(), ways.Keys.Max()), t.Support));
                        Assert.Equal(ways.Count, tests[0].Support.Upper - tests[0].Support.Lower + 1);
                    }
                }
            }
        }
    }

    [Fact]
    public void C46_EmptyMargins_LeaveOnePossibleTable()
    {
        int[][] tables = [[0, 5, 0, 8], [5, 0, 8, 0], [0, 0, 3, 4], [3, 4, 0, 0], [0, 0, 0, 1]];

        foreach (var counts in tables)
        {
            foreach (var tail in s_tails)
            {
                var test = FisherExact.Test(TwoWayTable.Analyze(counts, 2, 2), tail);
                Assert.Equal((counts[0], counts[0]), test.Support);
                Assert.Equal(1.0, test.ObservedProbability);
                Assert.Equal(1.0, test.PValue);
            }
        }
    }

    [Fact]
    public void NoDiscordancesLeaveOnePossibleCount()
    {
        // The chi-squared statistic is zero over zero here. The exact distribution has a single count.
        var pairs = TwoWayTable.Analyze([3, 0, 0, 8], 2, 2);
        Assert.True(double.IsNaN(PairedTable.McNemar(pairs, continuityCorrection: false).PValue));

        foreach (var tail in s_tails)
        {
            var test = McNemar.Exact(pairs, tail);
            Assert.Equal((0, 0), test.Support);
            Assert.Equal(1.0, test.ObservedProbability);
            Assert.Equal(1.0, test.PValue);
        }
    }

    [Fact]
    public void ThreeAgainstThreeReachesOneInTwentyExactly()
    {
        // An error of one rounding here would change the answer to "is p at most 0.05?".
        var separated = TwoWayTable.Analyze([3, 0, 0, 3], 2, 2);
        Assert.Equal(0.05, FisherExact.Test(separated, ExactTail.Upper).PValue);
        Assert.Equal(0.1, FisherExact.Test(separated, ExactTail.ProbabilityOrder).PValue);
    }

    [Fact]
    public void EveryFisherReferenceMatches()
    {
        var cases = s_reference.GetProperty("fisher").EnumerateArray().ToArray();
        Assert.Equal(31, cases.Length);
        Assert.Contains(cases, c => c.GetProperty("tied").GetInt32() == 2);

        foreach (var reference in cases)
        {
            var counts = Integers(reference, "table");
            AssertMatches(
                reference, tail => FisherExact.Test(TwoWayTable.Analyze(counts, 2, 2), tail), FisherSteps(counts));
        }
    }

    [Fact]
    public void EveryMcNemarReferenceMatches()
    {
        var cases = s_reference.GetProperty("mcnemar").EnumerateArray().ToArray();
        Assert.Equal(17, cases.Length);

        foreach (var reference in cases)
        {
            var pairs = Integers(reference, "pairs");
            AssertMatches(
                reference, tail => McNemar.Exact(TwoWayTable.Analyze([7, pairs[0], pairs[1], 4], 2, 2), tail),
                CountRoundings.FairTrials(pairs[0] + pairs[1], pairs[0]));
        }
    }

    [Fact]
    public void TransposingATableChangesNothing()
    {
        foreach (var counts in FisherTables())
        {
            var table = TwoWayTable.Analyze(counts, 2, 2);
            var transposed = TwoWayTable.Analyze([counts[0], counts[2], counts[1], counts[3]], 2, 2);

            foreach (var tail in s_tails)
            {
                var expected = FisherExact.Test(table, tail);
                var actual = FisherExact.Test(transposed, tail);
                Assert.Equal(expected.Observed, actual.Observed);
                Assert.Equal(expected.Support, actual.Support);
                AssertClose(expected.ObservedProbability, actual.ObservedProbability, 2 * FisherSteps(counts));
                AssertClose(expected.PValue, actual.PValue, 2 * FisherSteps(counts));
            }
        }
    }

    [Fact]
    public void SwappingTheEventExchangesOnlyTheTwoOneSidedTests()
    {
        foreach (var counts in FisherTables())
        {
            var table = TwoWayTable.Analyze(counts, 2, 2);
            TwoWayTable[] swaps =
            [
                TwoWayTable.Analyze([counts[1], counts[0], counts[3], counts[2]], 2, 2),
                TwoWayTable.Analyze([counts[2], counts[3], counts[0], counts[1]], 2, 2),
            ];

            foreach (var swapped in swaps)
            {
                AssertExchanged(
                    tail => FisherExact.Test(table, tail), tail => FisherExact.Test(swapped, tail),
                    2 * FisherSteps(counts));
            }
        }

        foreach (var pairs in s_reference.GetProperty("mcnemar").EnumerateArray().Select(c => Integers(c, "pairs")))
        {
            var table = TwoWayTable.Analyze([7, pairs[0], pairs[1], 4], 2, 2);
            var reversed = TwoWayTable.Analyze([4, pairs[1], pairs[0], 7], 2, 2);
            AssertExchanged(
                tail => McNemar.Exact(table, tail), tail => McNemar.Exact(reversed, tail),
                2 * CountRoundings.FairTrials(pairs[0] + pairs[1], pairs[0]));
        }
    }

    [Fact]
    public void LargeTablesKeepTheirSmallTails()
    {
        // With so many observations the exact one-sided p-value is close to the normal one with half a count taken off
        // the difference. The exact comparison is in the distribution's reference tests.
        var table = TwoWayTable.Analyze([50_200_000, 49_800_000, 50_000_000, 50_000_000], 2, 2);
        var exact = FisherExact.Test(table, ExactTail.Upper);
        var z = Math.Sqrt(table.Independence(continuityCorrection: true).Statistic);
        var approximate = new NormalDistribution(0, 1).UpperProbability(z);
        Assert.InRange(exact.PValue, 1e-300, 1e-100);
        Assert.Equal(1.0, exact.PValue / approximate, 0.01);

        // The order of probabilities is settled at once, although the p-value is too small for a double.
        var separated = TwoWayTable.Analyze([1_000_000_000, 0, 1, 1_000_000_000], 2, 2);
        Assert.Equal(0.0, FisherExact.Test(separated, ExactTail.ProbabilityOrder).PValue);
        Assert.Equal(0.0, McNemar.Exact(TwoWayTable.Analyze([0, 1_000_000_000, 3, 0], 2, 2), ExactTail.Doubled).PValue);
    }

    [Fact]
    public void TablesAndTailsThatTheTestsCannotTakeAreRefused()
    {
        var table = TwoWayTable.Analyze([3, 1, 1, 3], 2, 2);
        var wide = TwoWayTable.Analyze([2, 1, 1, 3, 3, 2], 2, 3);
        var huge = TwoWayTable.Analyze([int.MaxValue, 1, 1, 0], 2, 2);
        var discordant = TwoWayTable.Analyze([0, int.MaxValue, 1, 0], 2, 2);

        foreach (var test in new Func<TwoWayTable, ExactTail, ExactTestResult>[] { FisherExact.Test, McNemar.Exact })
        {
            Assert.Throws<ArgumentNullException>("table", () => test(null!, ExactTail.Upper));
            Assert.Throws<ArgumentException>("table", () => test(wide, ExactTail.Upper));
            Assert.Throws<ArgumentOutOfRangeException>("tail", () => test(table, (ExactTail)4));
            Assert.Throws<ArgumentOutOfRangeException>("tail", () => test(table, (ExactTail)(-1)));
            Assert.Throws<ArgumentOutOfRangeException>("table", () => test(discordant, ExactTail.Upper));
        }

        var exception = Assert.Throws<ArgumentOutOfRangeException>(
            "table", () => FisherExact.Test(huge, ExactTail.Upper));
        Assert.Equal(int.MaxValue + 2L, exception.ActualValue);
        Assert.Contains("2147483647", exception.Message, StringComparison.Ordinal);

        // Only pairs that differ count towards the limit of the paired test.
        Assert.Equal((0, 2), McNemar.Exact(huge, ExactTail.Upper).Support);
    }

    [Theory]
    [InlineData(ExactTail.Doubled)]
    [InlineData(ExactTail.ProbabilityOrder)]
    public void TwoTailsThatAreEachTooSmallForADoubleStillAddUp(ExactTail tail)
    {
        // Each tail is half of the smallest double here, and about a third of it in the other table.
        var pairs = TwoWayTable.Analyze([0, 1075, 0, 0], 2, 2);
        Assert.Equal(0.0, McNemar.Exact(pairs, ExactTail.Upper).PValue);
        Assert.Equal(double.Epsilon, McNemar.Exact(pairs, tail).PValue);

        var groups = TwoWayTable.Analyze([544, 0, 1, 545], 2, 2);
        Assert.Equal(0.0, FisherExact.Test(groups, ExactTail.Upper).PValue);
        Assert.Equal(double.Epsilon, FisherExact.Test(groups, tail).PValue);

        // One more pair makes the sum of both tails half of the smallest double, which rounds to zero.
        Assert.Equal(0.0, McNemar.Exact(TwoWayTable.Analyze([0, 1076, 0, 0], 2, 2), tail).PValue);
        Assert.Equal(2 * double.Epsilon, McNemar.Exact(TwoWayTable.Analyze([0, 1074, 0, 0], 2, 2), tail).PValue);
    }

    [Fact]
    public void AnEmptyRowOrNoDiscordanceSettlesOnlyOneOfTheTests()
    {
        var emptyRow = TwoWayTable.Analyze([0, 0, 8, 2], 2, 2);
        Assert.Equal((0, 0), FisherExact.Test(emptyRow, ExactTail.Doubled).Support);
        Assert.Equal((0, 8), McNemar.Exact(emptyRow, ExactTail.Doubled).Support);
        Assert.Equal(1.0 / 128, McNemar.Exact(emptyRow, ExactTail.Doubled).PValue);

        var noDiscordance = TwoWayTable.Analyze([3, 0, 0, 3], 2, 2);
        Assert.Equal(1.0, McNemar.Exact(noDiscordance, ExactTail.ProbabilityOrder).PValue);
        Assert.Equal(0.1, FisherExact.Test(noDiscordance, ExactTail.ProbabilityOrder).PValue);
    }

    private static IEnumerable<int[]> FisherTables() =>
        s_reference.GetProperty("fisher").EnumerateArray().Select(c => Integers(c, "table"));

    private static int[] Integers(JsonElement reference, string name) =>
        [.. reference.GetProperty(name).EnumerateArray().Select(e => e.GetInt32())];

    private static double FisherSteps(int[] counts) => CountRoundings.Hypergeometric(
        new HypergeometricDistribution(counts.Sum(), counts[0] + counts[2], counts[0] + counts[1]), counts[0]);

    private static void AssertMatches(JsonElement reference, Func<ExactTail, ExactTestResult> test, double steps)
    {
        foreach (var (tail, name) in s_tails.Zip(["lower", "upper", "doubled", "probabilityOrder"]))
        {
            var result = test(tail);
            var support = Integers(reference, "support");
            Assert.Equal(tail, result.Tail);
            Assert.Equal(reference.GetProperty("observed").GetInt32(), result.Observed);
            Assert.Equal((support[0], support[1]), result.Support);
            AssertClose(reference.GetProperty("observedProbability").GetDouble(), result.ObservedProbability, steps);
            AssertClose(reference.GetProperty(name).GetDouble(), result.PValue, steps);
        }
    }

    private static void AssertExchanged(
        Func<ExactTail, ExactTestResult> test, Func<ExactTail, ExactTestResult> swapped, double steps)
    {
        AssertClose(test(ExactTail.Lower).PValue, swapped(ExactTail.Upper).PValue, steps);
        AssertClose(test(ExactTail.Upper).PValue, swapped(ExactTail.Lower).PValue, steps);
        AssertClose(test(ExactTail.Doubled).PValue, swapped(ExactTail.Doubled).PValue, steps);
        AssertClose(test(ExactTail.ProbabilityOrder).PValue, swapped(ExactTail.ProbabilityOrder).PValue, steps);
        AssertClose(test(ExactTail.Lower).ObservedProbability, swapped(ExactTail.Upper).ObservedProbability, steps);
    }

    private static void AssertClose(double expected, double actual, double steps)
    {
        Assert.True(expected > 0.0);
        var allowed = CountRoundings.Allowed(expected, steps);
        Assert.True(
            Math.Abs(actual - expected) <= allowed,
            FormattableString.Invariant($"Expected {expected:R}, got {actual:R}, and {allowed:R} is allowed."));
    }
}
