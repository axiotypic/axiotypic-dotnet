// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Globalization;
using System.Numerics;
using System.Text.Json;
using Axiotypic.Content;
using Axiotypic.DataFrames;
using Axiotypic.Numerics;
using Axiotypic.Numerics.RandomNumbers;

namespace Axiotypic.Statistics.ItemResponse;

public sealed class ItemPairCheckTests
{
    private const double SciPyTolerance = 1e-7;

    private static readonly JsonElement s_pairs = ReferenceFile.Load("pairs.json").GetProperty("cases");
    private static readonly ItemBank s_bank = ItemFitTests.MakeBank(12);
    private static readonly ItemResponses s_responses = s_bank.Simulate(600, seed: 20);

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Theory]
    [MemberData(nameof(CheckCases.All), MemberType = typeof(CheckCases))]
    public void ThePairsMatchSciPy(string name, ItemModel model)
    {
        var expected = CheckCases.Find(s_pairs, name, model).GetProperty("pairs");
        var (responses, groups) = CheckCases.Read(name);
        var fit = CheckCases.Fit(name, model);

        var checks = fit.CheckPairs(responses, groups, cancellationToken: Token);

        Assert.Equal(fit.Items.Count * (fit.Items.Count - 1) / 2, checks.Count);
        Assert.Equal(expected.GetArrayLength(), checks.Count);
        Assert.Equal(expected.EnumerateArray().Count(pair => pair.GetProperty("pValue").ValueKind != JsonValueKind.Null),
            checks.TestedCount);
        var place = 0;
        for (var first = 0; first < fit.Items.Count; first++)
        {
            for (var second = first + 1; second < fit.Items.Count; second++)
            {
                var pair = expected[place++];
                var check = checks[$"item {first}", $"item {second}"];
                Assert.Equal(pair.GetProperty("people").GetInt32(), check.PersonCount);
                Assert.Equal(Get(pair, "pValue"), check.PValue, SciPyTolerance);
                Assert.Equal(Get(pair, "size"), check.ExtraCorrelation, SciPyTolerance);
            }
        }

        static double Get(JsonElement pair, string property) =>
            pair.GetProperty(property) is { ValueKind: JsonValueKind.Number } value ? value.GetDouble() : double.NaN;
    }

    [Theory]
    [InlineData(ItemModel.Rasch, 12)]
    [InlineData(ItemModel.Rasch, 8)]
    [InlineData(ItemModel.TwoParameter, 12)]
    [InlineData(ItemModel.TwoParameter, 8)]
    public void OneThreadAndFourGiveTheSameChecks(ItemModel model, int asked)
    {
        // Leave out other items for each person, so that few of them answered the same ones.
        var responses = new AnswerRows().Add(s_responses, (person, item) => (item * 5 + person) % 12 < asked - person % 3).ToResponses();
        var fit = Fit(responses, model);

        var one = fit.CheckPairs(responses, cancellationToken: Token);
        var four = fit.CheckPairs(responses, maxDegreeOfParallelism: 4, cancellationToken: Token);

        Assert.Equal(one.Select(Describe), four.Select(Describe));
    }

    [Theory]
    [InlineData(ItemModel.Rasch, 1)]
    [InlineData(ItemModel.Rasch, 0)]
    [InlineData(ItemModel.TwoParameter, 1)]
    [InlineData(ItemModel.TwoParameter, 0)]
    public void AnItemThatRepeatsAnotherOrItsOppositeIsFound(ItemModel model, int same)
    {
        // For every third person, the answer to one item follows from that to another.
        var ordinary = s_bank.Simulate(1_500, seed: 24, cancellationToken: Token);
        var rows = new AnswerRows().Add(ordinary, (person, item) => item != 6 || person % 3 != 0);
        for (var person = 0; person < ordinary.People.Count; person += 3)
        {
            var isYes = ordinary.GetAnswers(person).Answers.Span[5];
            rows.Add(ordinary.People[person], ordinary.Items[6], isYes == (same == 1) ? 1 : 0);
        }

        var responses = rows.ToResponses();
        var checks = Fit(responses, model).CheckPairs(responses, cancellationToken: Token);
        var pair = checks["word 6", "word 5"];

        Assert.Equal(("word 5", "word 6", 1_500), (pair.First, pair.Second, pair.PersonCount));
        Assert.Equal(pair, checks.MinBy(check => check.PValue));
        Assert.InRange(pair.PValue, 0, 1e-6);
        Assert.InRange(same == 1 ? pair.ExtraCorrelation : -pair.ExtraCorrelation, 0.2, 0.5);
    }

    [Theory]
    [InlineData(5)]
    [InlineData(9)]
    public void TheSumsMatchASlowSumOverManyAbilities(int items)
    {
        // The first two items are steep, and the first person is surprising on both. Without those two answers, the nodes that
        // matter are far from the ones with all the answers.
        double[] slopes = [30, 25, .. Enumerable.Repeat(2.0, items - 2)];
        double[] difficulties = [-2, -1.8, .. Enumerable.Repeat(0.0, items - 2)];
        string[] rows = ["001111111"[..items], "110101010"[..items], "10.101100"[..items], "110010011"[..items]];
        var sums = PairSums.Create(CheckCases.Weigh(rows, slopes, difficulties), workers: 1, Token);

        for (var first = 0; first < items; first++)
        {
            for (var second = first + 1; second < items; second++)
            {
                var expected = AddUp(rows, slopes, difficulties, first, second);
                for (var row = 0; row < expected.Length; row++)
                {
                    Assert.Equal(expected[row], sums.Get(row, first, second), 1e-8 * Math.Max(1, Math.Abs(expected[row])));
                }
            }
        }
    }

    [Theory]
    [InlineData(-300)]
    [InlineData(-38)]
    [InlineData(-35)]
    [InlineData(-2)]
    [InlineData(0)]
    [InlineData(1e-9)]
    [InlineData(2)]
    [InlineData(35)]
    [InlineData(300)]
    public void AnOddsRatioGivesFourChancesHoweverExtremeItIs(double logRatio)
    {
        const double Tolerance = 1e-12;
        double[] chances = [1e-9, 0.2, 0.5, 0.8, 0.9];
        foreach (var one in chances)
        {
            foreach (var other in chances)
            {
                double[] cells =
                [
                    ItemPairSearch.Join(one, other, logRatio), ItemPairSearch.Join(one, 1 - other, -logRatio),
                    ItemPairSearch.Join(1 - one, other, -logRatio), ItemPairSearch.Join(1 - one, 1 - other, logRatio),
                ];

                Assert.All(cells, cell => Assert.InRange(cell, 0, 1));
                Assert.Equal(1, cells.Sum(), Tolerance);
                Assert.Equal(one, cells[0] + cells[1], Tolerance);
                Assert.Equal(other, cells[0] + cells[2], Tolerance);
                if (Math.Abs(logRatio) <= 2)
                {
                    Assert.Equal(Math.Exp(logRatio), cells[0] * cells[3] / (cells[1] * cells[2]), 1e-6);
                }
            }
        }
    }

    [Theory]
    [InlineData(ItemModel.Rasch, 9, 1e-7)]
    [InlineData(ItemModel.TwoParameter, 9, 1e-7)]
    [InlineData(ItemModel.Rasch, 20, 0.01)]
    [InlineData(ItemModel.TwoParameter, 20, 0.01)]
    public void TheGroupThatSetsTheScaleDoesNotMatter(ItemModel model, int items, double tolerance)
    {
        // The first group answered only the first two items. With 20 items, the check draws answers for the second group.
        const int People = 1_500;
        const int FirstGroup = 900;
        var bank = ItemBank.FromDifficulty(Enumerable.Range(0, items).Select(i => $"item {i}"), Enumerable.Repeat(1.5, items),
            new double[items]);
        var all = bank.Simulate(People, seed: 28, cancellationToken: Token);
        var groups = all.People.Index().ToDictionary(person => person.Item, person => person.Index < FirstGroup ? "a" : "b");
        var responses = new AnswerRows().Add(all, (person, item) => person >= FirstGroup || item < 2).ToResponses();
        var turned = new AnswerRows().Add(all, (person, _) => person == FirstGroup)
            .Add(all, (person, item) => person > FirstGroup || person < FirstGroup && item < 2).ToResponses();

        var expected = Check(responses);
        var actual = Check(turned);

        Assert.Equal(expected.TestedCount, actual.TestedCount);
        Assert.All(expected, pair =>
        {
            var other = actual[pair.First, pair.Second];
            Assert.Equal(pair.PValue, other.PValue, tolerance);
            Assert.Equal(pair.ExtraCorrelation, other.ExtraCorrelation, 1e-6);
        });

        ItemPairChecks Check(ItemResponses answers) => ItemResponseModel.Fit(answers, model, groups, cancellationToken: Token)
            .GetFitOrThrow().CheckPairs(answers, groups, cancellationToken: Token);
    }

    [Theory]
    [InlineData(ItemModel.Rasch)]
    [InlineData(ItemModel.TwoParameter)]
    public void DrawnAnswersTakeUpAsMuchAsEveryPattern(ItemModel model)
    {
        const int Items = 10;
        var data = ItemFitTests.MakeBank(Items).Simulate(2_000, seed: 26, cancellationToken: Token);
        var fit = Fit(data, model);
        var answers = FittedAnswers.Create(fit, data, groups: null, workers: 1, Token);

        var listed = JointInformation.CreatePairShares(answers, model == ItemModel.Rasch, workers: 1, Token, mostListed: Items)!;
        var drawn = JointInformation.CreatePairShares(answers, model == ItemModel.Rasch, workers: 1, Token, mostListed: Items - 1)!;

        // An error of 0.05 in the share moves a p-value of 0.05 by about 0.005.
        var differences = Find(listed).Zip(Find(drawn), (one, other) => one - other).ToArray();
        Assert.All(differences, difference => Assert.InRange(difference, -0.05, 0.05));
        Assert.InRange(Math.Sqrt(differences.Average(difference => difference * difference)), 0, 0.01);

        static IEnumerable<double> Find(PairShares shares) =>
            Enumerable.Range(0, Items - 1).SelectMany(first => shares.Find(first, (_, _) => 0, _ => true));
    }

    [Fact]
    public void AProcessorWithoutVectorInstructionsGetsTheSameSums()
    {
        const int Nodes = 40;
        var lanes = Vector<double>.Count;
        var random = new Philox(5);
        var (values, owns) = (Draw(), Draw());
        for (var lane = 0; lane < lanes; lane++)
        {
            var (expected, actual) = (new Vector<double>[PairKernel.NodeSums], new Vector<double>[PairKernel.NodeSums]);
            PairKernel.AddNodes(values, owns, lane, expected);
            PairKernel.AddNodesOneByOne(values, owns, lane, actual);
            for (var other = 0; other < lanes; other++)
            {
                Assert.All(expected.Zip(actual), sums => Assert.Equal(sums.First[other], sums.Second[other], 1e-13));
            }
        }

        double[] Draw() => [.. Enumerable.Range(0, Nodes * PairTable.Rows * lanes).Select(_ => random.NextDouble())];
    }

    [Fact]
    public void AnAnswerThatDecidesWhoGetsTheOtherItemLeavesNothingToTest()
    {
        var bank = ItemBank.FromDifficulty(["A", "B", "C"], [1.5, 1.5, 1.5], [1, 0, 0]);
        var all = bank.Simulate(4_000, seed: 1, cancellationToken: Token);
        var responses = new AnswerRows().Add(all, (person, item) => item != 1 || all.GetAnswers(person).Answers.Span[0]).ToResponses();

        var checks = Fit(responses, ItemModel.Rasch).CheckPairs(responses, cancellationToken: Token);

        Assert.Equal((double.NaN, double.NaN), (checks["A", "B"].PValue, checks["A", "B"].ExtraCorrelation));
        Assert.Equal(2, checks.TestedCount);
    }

    [Fact]
    public void ManyAnswersThatSayLittleAboutAbilityGiveNoPValue()
    {
        const int Items = JointInformation.MostItems + 1;
        var weak = MakeBank(0.2).Simulate(1_000, seed: 27, cancellationToken: Token);
        var strong = MakeBank(1).Simulate(1_000, seed: 27, cancellationToken: Token);

        Assert.Equal(0, Fit(weak, ItemModel.Rasch).CheckPairs(weak, cancellationToken: Token).TestedCount);
        Assert.Equal(Items * (Items - 1) / 2, Fit(strong, ItemModel.Rasch).CheckPairs(strong, cancellationToken: Token).TestedCount);

        static ItemBank MakeBank(double discrimination) => ItemBank.FromDifficulty(Enumerable.Range(0, Items).Select(i => $"item {i}"),
            Enumerable.Repeat(discrimination, Items), new double[Items]);
    }

    [Fact]
    public void TheOrderOfTheAnswersDoesNotMatter()
    {
        const double Tolerance = 1e-9;
        var backwards = new AnswerRows();
        for (var person = s_responses.People.Count - 1; person >= 0; person--)
        {
            var (items, answers) = s_responses.GetAnswers(person);
            for (var i = items.Length - 1; i >= 0; i--)
            {
                backwards.Add(s_responses.People[person], s_responses.Items[items.Span[i]], answers.Span[i] ? 1 : 0);
            }
        }

        var fit = Fit(s_responses, ItemModel.TwoParameter);
        var expected = fit.CheckPairs(s_responses, cancellationToken: Token);
        var actual = fit.CheckPairs(backwards.ToResponses(), cancellationToken: Token);

        Assert.All(expected.Zip(actual), pair =>
        {
            Assert.Equal((pair.First.First, pair.First.Second, pair.First.PersonCount),
                (pair.Second.First, pair.Second.Second, pair.Second.PersonCount));
            Assert.Equal(pair.First.PValue, pair.Second.PValue, Tolerance);
            Assert.Equal(pair.First.ExtraCorrelation, pair.Second.ExtraCorrelation, Tolerance);
        });
    }

    [Fact]
    public void ThePairsAreInTheOrderOfTheItems()
    {
        var fit = Fit(s_responses, ItemModel.Rasch);

        var checks = fit.CheckPairs(s_responses, cancellationToken: Token);

        var expected = from first in Enumerable.Range(0, 12)
                       from second in Enumerable.Range(first + 1, 11 - first)
                       select (fit.Items[first].Name, fit.Items[second].Name);
        Assert.Equal(expected, checks.Select(check => (check.First, check.Second)));
        Assert.Equal(checks.Select(Describe), Enumerable.Range(0, checks.Count).Select(place => Describe(checks[place])));
        Assert.Equal(checks.Select(Describe), checks.Select(check => Describe(checks[check.Second, check.First])));
    }

    [Fact]
    public void ASavedFitGivesTheSameChecks()
    {
        var fit = Fit(s_responses, ItemModel.TwoParameter);
        using var file = new MemoryStream();
        fit.Save(file);
        file.Position = 0;

        var checks = ItemFit.Load(file).CheckPairs(s_responses, cancellationToken: Token);

        Assert.Equal(fit.CheckPairs(s_responses, cancellationToken: Token).Select(Describe), checks.Select(Describe));
    }

    [Fact]
    public void APairThatNobodyAnsweredTogetherHasNoPValue()
    {
        // Each person answered one of the last two items, and one person answered both.
        var responses = new AnswerRows().Add(s_responses, (person, item) => item < 10 || item == 10 + person % 2 || person == 0)
            .ToResponses();
        var nobody = new AnswerRows().Add(s_responses, (person, item) => item < 10 || item == 10 + person % 2).ToResponses();

        var one = Fit(responses, ItemModel.TwoParameter).CheckPairs(responses, cancellationToken: Token);
        var none = Fit(nobody, ItemModel.TwoParameter).CheckPairs(nobody, cancellationToken: Token);

        Assert.Equal(("word 10", "word 11", 1, double.NaN, double.NaN), Describe(one["word 10", "word 11"]));
        Assert.Equal(("word 10", "word 11", 0, double.NaN, double.NaN), Describe(none["word 10", "word 11"]));
        Assert.Equal(66, none.Count);
        Assert.InRange(none.TestedCount, 50, 65);
        Assert.Equal(none.TestedCount, none.Count(check => check.PValue is >= 0 and <= 1));
    }

    [Fact]
    public void TwoItemsOfARaschFitLeaveNothingToTest()
    {
        var three = ItemFitTests.MakeBank(3).Simulate(1_000, seed: 25, cancellationToken: Token);
        var two = new AnswerRows().Add(three, (_, item) => item < 2).ToResponses();

        // Two items have three free shares, and a Rasch fit has three values.
        var checks = Fit(two, ItemModel.Rasch).CheckPairs(two, cancellationToken: Token);

        Assert.Equal((double.NaN, double.NaN), (checks[0].PValue, checks[0].ExtraCorrelation));
        Assert.Equal(3, Fit(three, ItemModel.Rasch).CheckPairs(three, cancellationToken: Token).TestedCount);
    }

    [Fact]
    public void OtherAnswersAreRefused()
    {
        var fit = Fit(s_responses, ItemModel.TwoParameter);
        var fewer = new AnswerRows().Add(s_responses, (person, item) => item > 0 || person > 0).ToResponses();

        Assert.Throws<ArgumentException>("responses", () => fit.CheckPairs(fewer, cancellationToken: Token));
        Assert.Throws<ArgumentNullException>("responses", () => fit.CheckPairs(null!, cancellationToken: Token));
        Assert.Throws<ArgumentException>("groups", () => fit.CheckPairs(s_responses, new Dictionary<string, string>(),
            cancellationToken: Token));
        Assert.Throws<ArgumentOutOfRangeException>("maxDegreeOfParallelism",
            () => fit.CheckPairs(s_responses, maxDegreeOfParallelism: 0, cancellationToken: Token));
        Assert.ThrowsAny<OperationCanceledException>(
            () => fit.CheckPairs(s_responses, cancellationToken: new CancellationToken(canceled: true)));
    }

    [Fact]
    public void TheTableShowsTheSmallestPValuesFirst()
    {
        var checks = new ItemPairChecks(
        [
            new ItemPairCheck("a", "b", 90, 0.01, 0.5),
            new ItemPairCheck("a", "c", 1, double.NaN, double.NaN),
            new ItemPairCheck("b", "c", 70, -0.125, 0.001),
        ], ["a", "b", "c"]);
        var frame = checks.ToDataFrame();

        Assert.Equal((3, 2), (checks.Count, checks.TestedCount));
        Assert.Equal("""
            First  Second  People  Extra correlation  P-value
            -----  ------  ------  -----------------  -------
            b      c           70             -0.125    0.001
            a      b           90               0.01      0.5
            a      c            1

            2 pairs have a p-value. If the model is right for all of them, about 0.1 fall below 0.05 by chance.
            A blank means that the answers cannot tell.
            """.ReplaceLineEndings(), checks.ToString().ReplaceLineEndings().TrimEnd());
        Assert.Equal(["a", "a", "b"], frame.Column<string>("first"));
        Assert.Equal(["b", "c", "c"], frame.Column<string>("second"));
        Assert.Equal([90, 1, 70], frame.Column<int>("people"));
        Assert.Equal([0.01, double.NaN, -0.125], frame.Column<double>("extraCorrelation"));
        Assert.Equal([0.5, double.NaN, 0.001], frame.Column<double>("pValue"));
        Assert.Throws<ArgumentOutOfRangeException>(() => checks[3]);
        Assert.Throws<ArgumentException>("first", () => checks["d", "a"]);
        Assert.Throws<ArgumentException>("second", () => checks["a", "d"]);
        Assert.Throws<ArgumentException>("second", () => checks["a", "a"]);
        Assert.Throws<ArgumentNullException>("second", () => checks["a", null!]);
        Assert.DoesNotContain("a      c", TextContentWriter.Render(checks, new ContentOptions { MaxRows = 2 }), StringComparison.Ordinal);
    }

    [Fact]
    public void TheCultureDoesNotChangeTheTextOfAPair()
    {
        var before = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("fr-FR");

            Assert.Equal("1,5", 1.5.ToString("0.#", CultureInfo.CurrentCulture));
            Assert.Equal("a and b: an extra correlation of 0.31, with a p-value of 0.001",
                new ItemPairCheck("a", "b", 90, 0.312, 0.001).ToString());
        }
        finally
        {
            CultureInfo.CurrentCulture = before;
        }
    }

    [Theory]
    [InlineData(2)]
    [InlineData(5)]
    [InlineData(40)]
    public void EachPairHasAPlaceOfItsOwn(int items)
    {
        var places = from first in Enumerable.Range(0, items)
                     from second in Enumerable.Range(first + 1, items - first - 1)
                     select ItemPairChecks.GetPlace(first, second, items);

        Assert.Equal(Enumerable.Range(0, ItemPairChecks.CountPairs(items)), places);
    }

    /// <summary>Works out the rows of <see cref="PairKernel"/> from their definitions, at 18,001 abilities.</summary>
    private static double[] AddUp(string[] rows, double[] slopes, double[] difficulties, int first, int second)
    {
        var sums = new double[PairKernel.FirstOwn];
        foreach (var row in rows.Where(row => row[first] != '.' && row[second] != '.'))
        {
            // The chance of each combination given the other answers, and how it moves with five values.
            var chances = new double[4];
            double[][] moves = [new double[5], new double[5], new double[5], new double[5]];
            var (all, firstSpread, secondSpread) = (0.0, 0.0, 0.0);
            for (var step = -9_000; step <= 9_000; step++)
            {
                var ability = step / 1_000.0;
                var weight = Math.Exp(-ability * ability / 2);
                for (var item = 0; item < slopes.Length; item++)
                {
                    weight *= item == first || item == second || row[item] == '.' ? 1 : GetChance(item, row[item] == '1', ability);
                }

                var (one, other) = (GetSpread(first, ability), GetSpread(second, ability));
                (all, firstSpread, secondSpread) = (all + weight, firstSpread + weight * one, secondSpread + weight * other);
                for (var cell = 0; cell < 4; cell++)
                {
                    var (isYes, isOtherYes) = (cell < 2, cell % 2 == 0);
                    var (sign, otherSign) = (isYes ? 1 : -1, isOtherYes ? 1 : -1);
                    var (chance, otherChance) = (GetChance(first, isYes, ability), GetChance(second, isOtherYes, ability));
                    chances[cell] += weight * chance * otherChance;
                    moves[cell][0] += weight * sign * otherSign * one * other;
                    moves[cell][1] += weight * sign * one * otherChance;
                    moves[cell][2] += weight * sign * one * otherChance * ability;
                    moves[cell][3] += weight * otherSign * other * chance;
                    moves[cell][4] += weight * otherSign * other * chance * ability;
                }
            }

            var given = (row[first] == '1' ? 0 : 2) + (row[second] == '1' ? 0 : 1);
            var place = 0;
            for (var i = 0; i < 5; i++)
            {
                for (var j = i; j < 5; j++)
                {
                    sums[place++] += Enumerable.Range(0, 4).Sum(cell => moves[cell][i] * moves[cell][j] / chances[cell]) / all;
                }
            }

            sums[PairKernel.Score] += moves[given][0] / chances[given];
            for (var cell = 0; cell < 4; cell++)
            {
                sums[PairKernel.Cells + cell] += chances[cell] / all;
            }

            sums[PairKernel.Excess] += (given is 0 or 3 ? 1 : -1) / chances[given] / chances.Sum(chance => 1 / chance);
            sums[PairKernel.FirstSpread] += firstSpread / all;
            sums[PairKernel.SecondSpread] += secondSpread / all;
        }

        return sums;

        double GetChance(int item, bool isYes, double ability) =>
            1 / (1 + Math.Exp((isYes ? -1 : 1) * slopes[item] * (ability - difficulties[item])));

        double GetSpread(int item, double ability) => GetChance(item, true, ability) * GetChance(item, false, ability);
    }

    private static ItemFit Fit(ItemResponses responses, ItemModel model) =>
        ItemResponseModel.Fit(responses, model, cancellationToken: Token).GetFitOrThrow();

    private static (string, string, int, double, double) Describe(ItemPairCheck check) =>
        (check.First, check.Second, check.PersonCount, check.ExtraCorrelation, check.PValue);
}
