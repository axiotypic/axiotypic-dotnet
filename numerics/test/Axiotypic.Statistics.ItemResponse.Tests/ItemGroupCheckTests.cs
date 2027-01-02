// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Text.Json;
using Axiotypic.Content;
using Axiotypic.DataFrames;
using Axiotypic.Numerics;
using Axiotypic.Statistics.Distributions;

namespace Axiotypic.Statistics.ItemResponse;

public sealed class ItemGroupCheckTests
{
    private const double SciPyTolerance = 1e-7;

    // The library leaves out abilities with a weight below 1e-10 when it adds up the second derivatives.
    private const double ErrorTolerance = 1e-6;
    private const double MirtTolerance = 1e-4;
    private const int Items = 8;

    private static readonly JsonElement s_reference = ReferenceFile.Load("unequal.json");
    private static readonly JsonElement s_mirt = ReferenceFile.Load("differences.json").GetProperty("cases");

    private static readonly (string Name, int People, double Mean, double Deviation)[] s_groups = [("north", 400, -0.4, 0.9), ("south", 500, 0.3, 0.9)];

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    public static TheoryData<int> Cases => [.. Enumerable.Range(0, s_reference.GetProperty("checks").GetArrayLength())];

    [Theory]
    [MemberData(nameof(Cases))]
    public void TheChecksMatchSciPy(int place)
    {
        var expected = s_reference.GetProperty("checks")[place];
        var (responses, groups) = expected.GetProperty("name").GetString() == "groups" ? CheckCases.Read("groups") : ReadFaultyItems();
        var model = expected.GetProperty("model").GetString() == "rasch" ? ItemModel.Rasch : ItemModel.TwoParameter;
        var links = expected.GetProperty("links");
        var fit = ItemResponseModel.Fit(responses, model, groups!, cancellationToken: Token).GetFitOrThrow();

        var checks = fit.CheckGroups(responses, groups!, links.ValueKind == JsonValueKind.Null ? null :
            links.EnumerateArray().Select(item => $"item {item.GetInt32()}"), cancellationToken: Token);

        Assert.Equal(expected.GetProperty("items").GetArrayLength(), checks.TestedCount);
        Assert.All(expected.GetProperty("items").EnumerateArray(), item =>
        {
            var check = checks[$"item {item.GetProperty("item").GetInt32()}"];
            AssertClose("difficulty", check.DifficultyDifference, SciPyTolerance);
            AssertClose("difficultyError", check.DifficultyDifferenceError, ErrorTolerance);
            AssertClose("discrimination", check.DiscriminationDifference, SciPyTolerance);
            AssertClose("discriminationError", check.DiscriminationDifferenceError, ErrorTolerance);
            AssertClose("chance", check.ChanceDifference, SciPyTolerance);
            AssertClose("pValue", check.PValue, SciPyTolerance);

            void AssertClose(string name, double actual, double tolerance) =>
                Assert.Equal(item.GetProperty(name).GetDouble(), actual, tolerance);
        });
    }

    [Theory]
    [InlineData(ItemModel.Rasch, "Rasch")]
    [InlineData(ItemModel.TwoParameter, "two-parameter")]
    public void TheChecksMatchMirt(ItemModel model, string name)
    {
        var (responses, groups) = ReadFaultyItems();
        var expected = ReferenceFile.Find(s_mirt, name);
        var distribution = new ChiSquaredDistribution(model == ItemModel.Rasch ? 1 : 2);

        var checks = Check(new GroupedAnswers(responses, groups), model);

        Assert.Equal(6, checks.TestedCount);
        Assert.All(Enumerable.Range(0, checks.Count), item =>
        {
            var check = checks[$"item {item}"];
            Assert.Equal(expected.GetProperty("difficulty")[item].GetDouble(), check.DifficultyDifference, MirtTolerance);
            Assert.Equal(expected.GetProperty("discrimination")[item].GetDouble(), check.DiscriminationDifference, MirtTolerance);
            Assert.Equal(distribution.UpperProbability(expected.GetProperty("statistic")[item].GetDouble()), check.PValue, MirtTolerance);
        });
    }

    [Theory]
    [InlineData(ItemModel.Rasch, false)]
    [InlineData(ItemModel.Rasch, true)]
    [InlineData(ItemModel.TwoParameter, false)]
    [InlineData(ItemModel.TwoParameter, true)]
    public void OneThreadAndFourGiveTheSameChecks(ItemModel model, bool hasLinks)
    {
        var answers = Simulate(seed: 100);
        string[]? links = hasLinks ? ["word 1", "word 6"] : null;

        Assert.Equal(Check(answers, model, links).Select(Describe), Check(answers, model, links, threads: 4).Select(Describe));
    }

    [Theory]
    [InlineData(ItemModel.Rasch, false)]
    [InlineData(ItemModel.Rasch, true)]
    [InlineData(ItemModel.TwoParameter, false)]
    [InlineData(ItemModel.TwoParameter, true)]
    public void TheOrderOfTheGroupsChangesOnlyTheSigns(ItemModel model, bool hasLinks)
    {
        // The two groups differ in size, so this also changes which curve stays in place during a step of a fit.
        var answers = Simulate(seed: 101, second: [0.5, 0, 0, 0, 0, 0, 0, 0]);
        string[]? links = hasLinks ? ["word 1", "word 6"] : null;
        var checks = Check(answers, model, links);
        var reversed = Check(PutSouthFirst(answers), model, links);

        Assert.Equal(("north", "south"), (checks.FirstGroup, checks.SecondGroup));
        Assert.Equal(("south", "north"), (reversed.FirstGroup, reversed.SecondGroup));
        Assert.All(checks, check =>
        {
            var other = reversed[check.Name];
            Assert.Equal((check.FirstAnswerCount, check.SecondAnswerCount), (other.SecondAnswerCount, other.FirstAnswerCount));
            Assert.Equal(check.DifficultyDifference, -other.DifficultyDifference, 1e-7);
            Assert.Equal(check.DifficultyDifferenceError, other.DifficultyDifferenceError, 1e-7);
            Assert.Equal(check.DiscriminationDifference, -other.DiscriminationDifference, 1e-7);
            Assert.Equal(check.DiscriminationDifferenceError, other.DiscriminationDifferenceError, 1e-7);
            Assert.Equal(check.ChanceDifference, -other.ChanceDifference, 1e-7);
            Assert.Equal(check.PValue, other.PValue, 1e-7);
        });
    }

    [Fact]
    public void NamingTheLinksMovesTheBlameToTheFaultyItems()
    {
        // Five of the eight items are harder for the south. Together they make the south seem less able, so the good items
        // seem easier for it.
        string[] good = ["word 0", "word 3", "word 6"];
        var answers = Simulate(seed: 112, second: [0, 0.8, 0.8, 0, 0.8, 0.8, 0, 0.8], times: 5);

        var all = Check(answers, ItemModel.TwoParameter);
        var linked = Check(answers, ItemModel.TwoParameter, good[..2]);

        Assert.All(good, item => Assert.InRange(all[item].PValue, 0, 1e-6));
        Assert.All(good, item => Assert.InRange(all[item].ChanceDifference, 0.02, 0.2));
        Assert.Equal(["word 1", "word 2", "word 4", "word 5", "word 6", "word 7"], linked.Select(check => check.Name));
        Assert.InRange(linked["word 6"].PValue, 0.05, 1);
        Assert.All(linked.Where(check => check.Name != "word 6"), check =>
        {
            // The standard deviation of everyone is 0.97, so a difference of 0.8 becomes 0.83.
            Assert.InRange(check.PValue, 0, 1e-6);
            Assert.Equal(0.83, check.DifficultyDifference, 4 * check.DifficultyDifferenceError);
            Assert.InRange(check.ChanceDifference, -0.4, -0.05);
        });
    }

    [Fact]
    public void AnItemThatRunsBackwardsInOneGroupHasNoDifferenceInDifficulty()
    {
        var (responses, groups) = TurnItem4InSouth(Simulate(seed: 103));
        var fit = ItemResponseModel.Fit(responses, ItemModel.TwoParameter, groups, cancellationToken: Token).GetFitOrThrow();
        foreach (var check in new[] { Check(null), Check(["word 0", "word 2", "word 3", "word 6"]) })
        {
            Assert.InRange(check.PValue, 0, 1e-12);
            Assert.InRange(check.DiscriminationDifference, -5, -1.5);
            Assert.Equal(double.NaN, check.DifficultyDifference);
            Assert.Equal(double.NaN, check.DifficultyDifferenceError);
            Assert.Equal(ItemGroupBlankReason.NoDifficulty, check.BlankReason);
            Assert.Matches(@"^word 4: no difficulty to compare, because the chance of a yes in one of the groups falls with ability, is almost flat or gives a difficulty more than 1,000 from 0, discrimination lower for south by \d\.\d\d, with a p-value of ", check.ToString());
        }

        // Two weak links cannot hold the scale of the south in place if it has to fit this item too. Then there is no second fit.
        var blank = Check(["word 0", "word 2"]);
        Assert.Equal(double.NaN, blank.PValue);
        Assert.Equal(ItemGroupBlankReason.NoSharedFit, blank.BlankReason);
        Assert.Equal("word 4: no p-value, because the fit with the same values in both groups has no result", blank.ToString());
        Assert.Contains("The difference in difficulty is blank for word 4, because the chance of a yes in one of the groups falls with ability, is almost flat or gives a difficulty more than 1,000 from 0.",
            fit.CheckGroups(responses, groups, cancellationToken: Token).ToString(), StringComparison.Ordinal);

        ItemGroupCheck Check(string[]? links) =>
            fit.CheckGroups(responses, groups, links, cancellationToken: Token)["word 4"];
    }

    [Theory]
    [InlineData(-1.5, 0, false)]
    [InlineData(0.0009, 0, false)]
    [InlineData(0.002, 3, false)]
    [InlineData(0.002, -3, false)]
    [InlineData(0.002, 1, true)]
    [InlineData(1.5, 0, true)]
    public void AnItemHasNoDifficultyForEachCauseThatTheReasonNames(double slope, double intercept, bool hasDifficulty)
    {
        // The chance of a yes falls, is almost flat, or rises with a difficulty of -1,500 or 1,500. The last two are in range.
        Assert.Equal(hasDifficulty, ItemFitter.HasDifficulty(slope, intercept));
    }

    [Theory]
    [InlineData(10, "word 1", "word 6", true)]
    [InlineData(93, "word 0", "word 2", false)]
    public void TheOrderOfTheGroupsDoesNotMatterForAnItemThatRunsBackwards(ulong seed, string link, string otherLink, bool hasPValue)
    {
        // If the two parts of item 4 become one item, the likelihood has more than one peak. A fit from the values of the north can
        // end at another peak than a fit from the values of the south. With seed 10 both fits settle, on different peaks. With seed
        // 93 only one settles, and the other gets to a higher likelihood before it fails. So there is no best fit to compare with.
        var answers = TurnItem4InSouth(Simulate(seed));

        var checks = Check(answers, ItemModel.TwoParameter, [link, otherLink]);
        var reversed = Check(PutSouthFirst(answers), ItemModel.TwoParameter, [link, otherLink]);

        Assert.Equal("south", reversed.FirstGroup);
        Assert.Equal(hasPValue, !double.IsNaN(checks["word 4"].PValue));
        Assert.Equal(hasPValue ? ItemGroupBlankReason.NoDifficulty : ItemGroupBlankReason.NoSharedFit, checks["word 4"].BlankReason);
        Assert.Equal(checks.Select(check => check.BlankReason), checks.Select(check => reversed[check.Name].BlankReason));
        Assert.All(checks, check => Assert.Equal(Math.Log(check.PValue), Math.Log(reversed[check.Name].PValue), 1e-5));
    }

    [Theory]
    [InlineData(ItemModel.Rasch, false)]
    [InlineData(ItemModel.Rasch, true)]
    [InlineData(ItemModel.TwoParameter, false)]
    [InlineData(ItemModel.TwoParameter, true)]
    public void AnItemThatAGroupHardlyAnsweredHasNoCheck(ItemModel model, bool hasLinks)
    {
        // Nobody in the north was asked item 2, and only six people in the south were asked item 5.
        var answers = Simulate(seed: 104, keep: (group, person, item) => item switch
        {
            2 => group == 1,
            5 => group == 0 || person < 6,
            _ => true,
        });

        var checks = Check(answers, model, hasLinks ? ["word 0", "word 3", "word 7"] : null);

        Assert.Equal(hasLinks ? 3 : 6, checks.TestedCount);
        Assert.Equal((0, 500), (checks["word 2"].FirstAnswerCount, checks["word 2"].SecondAnswerCount));
        Assert.Equal((400, 6), (checks["word 5"].FirstAnswerCount, checks["word 5"].SecondAnswerCount));
        string[] names = ["word 2", "word 5"];
        Assert.All(names.Select(name => checks[name]), check => Assert.All(
            [check.DifficultyDifference, check.DifficultyDifferenceError, check.DiscriminationDifference,
                check.DiscriminationDifferenceError, check.ChanceDifference, check.PValue], number => Assert.Equal(double.NaN, number)));
        Assert.All(checks, check =>
            Assert.Equal(names.Contains(check.Name) ? ItemGroupBlankReason.TooFewAnswers : null, check.BlankReason));
        Assert.Equal("word 2: no p-value, because a group gave fewer than five yes or fewer than five no answers", checks["word 2"].ToString());
        Assert.Contains("The p-value is blank for word 5, word 2, because a group gave fewer than five yes or fewer than five no answers.",
            checks.ToString(), StringComparison.Ordinal);
        Assert.Contains("A blank does not show that an item is faulty.", checks.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public void AnItemThatIsTheOnlyLinkHasNoCheck()
    {
        // The north got items 0 to 4 and the south got items 4 to 7.
        var answers = Simulate(seed: 105, keep: (group, _, item) => group == 0 ? item <= 4 : item >= 4);

        var checks = Check(answers, ItemModel.Rasch);

        Assert.Equal(0, checks.TestedCount);
        Assert.Equal((400, 500), (checks["word 4"].FirstAnswerCount, checks["word 4"].SecondAnswerCount));
        Assert.All(checks, check => Assert.Equal(
            check.Name == "word 4" ? ItemGroupBlankReason.OnlyLink : ItemGroupBlankReason.TooFewAnswers, check.BlankReason));
        Assert.Equal("word 4: no p-value, because the groups share no other item", checks["word 4"].ToString());
        var frame = checks.ToDataFrame();
        Assert.Equal(frame.Column<string>("item").Select(item => item == "word 4" ? "OnlyLink" : "TooFewAnswers"),
            frame.Column<string>("blankReason"));

        // A note names five of the seven other items, and the limit on the rows does not change it.
        Assert.Contains("The p-value is blank for word 0, word 1, word 2, word 3, word 5 and 2 more, because a group gave ",
            TextContentWriter.Render(checks, new ContentOptions { MaxRows = 1 }), StringComparison.Ordinal);
    }

    [Fact]
    public void AnItemThatOneGroupAnswersTooSharplyIsLeftOutOfTheOtherChecks()
    {
        // In the south, everyone with a yes to at least five of the other items says yes to item 7, and nobody else does.
        var ordinary = Simulate(seed: 106, keep: (_, _, item) => item < 7);
        var rows = new AnswerRows().Add(ordinary.Responses);
        for (var person = 0; person < ordinary.Responses.People.Count; person++)
        {
            var name = ordinary.Responses.People[person];
            var yes = ordinary.Responses.GetAnswers(person).Answers.ToArray().Count(answer => answer);
            rows.Add(name, "word 7", ordinary.Groups[name] == "south" ? (yes >= 5 ? 1 : 0) : (person + yes) % 9 < 4 ? 1 : 0);
        }

        var answers = ordinary with { Responses = rows.ToResponses() };
        string[] links = ["word 0", "word 3"];
        var checks = Check(answers, ItemModel.TwoParameter, links);

        Assert.Equal(double.NaN, checks["word 7"].PValue);
        Assert.Equal(ItemGroupBlankReason.NoSeparateFit, checks["word 7"].BlankReason);
        Assert.Equal(ItemGroupBlankReason.NoSeparateFit, Check(answers, ItemModel.TwoParameter)["word 7"].BlankReason);
        Assert.Equal("word 7: no p-value, because the fit with values of its own in each group has no result", checks["word 7"].ToString());
        Assert.Equal(6, checks.Count);
        Assert.Equal(5, checks.Count(check => check.PValue > 0.001));
    }

    [Fact]
    public void ALinkThatTheFitCannotPlaceIsReported()
    {
        // If every other item has values of its own in each group, these few people leave the discrimination of item 2 without a limit.
        var answers = GroupedAnswers.Simulate(ItemFitTests.MakeBank(Items), 50, [("north", 65, -0.4, 0.9), ("south", 81, 0.3, 0.9)],
            (_, _, _) => true);
        var without = new AnswerRows().Add(answers.Responses, (_, item) => answers.Responses.Items[item] != "word 2").ToResponses();

        var checks = Check(answers, ItemModel.TwoParameter, ["word 2", "word 3", "word 6"]);
        var expected = Check(answers with { Responses = without }, ItemModel.TwoParameter, ["word 3", "word 6"]);

        var link = Assert.Single(checks.UnresolvedLinks);
        Assert.Equal(("word 2", UnresolvedReason.UnlimitedDiscrimination, 146), (link.Name, link.Reason, link.AnswerCount));
        Assert.Contains("The check could not use the link word 2: the discrimination has no limit.", checks.ToString(), StringComparison.Ordinal);
        Assert.Empty(expected.UnresolvedLinks);
        Assert.Contains(checks, check => check.PValue > 0);
        Assert.All(checks, check => Assert.Equal(expected[check.Name].PValue, check.PValue, 1e-6));
    }

    [Theory]
    [InlineData(ItemModel.Rasch)]
    [InlineData(ItemModel.TwoParameter)]
    public void ALinkThatOnlyOneGroupAnsweredIsReported(ItemModel model)
    {
        // Nobody in the south was asked item 2.
        var answers = Simulate(seed: 113, keep: (group, _, item) => group == 0 || item != 2);

        var checks = Check(answers, model, ["word 0", "word 2", "word 6"]);
        var expected = Check(answers, model, ["word 0", "word 6"]);
        var alone = Check(answers, model, ["word 2"]);

        var link = Assert.Single(checks.UnresolvedLinks);
        Assert.Equal(("word 2", UnresolvedReason.OneGroup, 400), (link.Name, link.Reason, link.AnswerCount));
        Assert.Contains("The check could not use the link word 2: only one group answered it.", checks.ToString(), StringComparison.Ordinal);
        Assert.Empty(expected.UnresolvedLinks);
        Assert.Equal(5, checks.TestedCount);
        Assert.All(checks, check => Assert.Equal(expected[check.Name].PValue, check.PValue, 1e-9));
        Assert.Equal(0, alone.TestedCount);
        Assert.Equal("word 2", Assert.Single(alone.UnresolvedLinks).Name);
        Assert.All(alone, check => Assert.Equal(ItemGroupBlankReason.NoLinkFit, check.BlankReason));
        Assert.Equal("word 0: no p-value, because the links could not be fitted together with the other items", alone["word 0"].ToString());
    }

    [Fact]
    public void AnItemWithTooFewAnswersSaysSoEvenIfTheLinksFail()
    {
        // Nobody in the south was asked item 2, and nobody in the north was asked item 5. Other links cannot help item 5.
        var answers = Simulate(seed: 113, keep: (group, _, item) => item switch
        {
            2 => group == 0,
            5 => group == 1,
            _ => true,
        });

        var checks = Check(answers, ItemModel.Rasch, ["word 2"]);

        Assert.All(checks, check => Assert.Equal(
            check.Name == "word 5" ? ItemGroupBlankReason.TooFewAnswers : ItemGroupBlankReason.NoLinkFit, check.BlankReason));
    }

    [Fact]
    public void TheTextOfACheckHasEveryDifferenceThatThePValueCovers()
    {
        // Item 4 is flatter in the second group and about as hard. mirt gives −0.014 for the difficulty, −0.81 for the discrimination
        // and a statistic of 19.07 with two degrees of freedom. In a Rasch fit only the difficulty can differ.
        var (responses, groups) = ReadFaultyItems();
        var answers = new GroupedAnswers(responses, groups);

        Assert.Equal("item 4: harder for first by 0.01, discrimination lower for second by 0.81, with a p-value of 7.2E-05",
            Check(answers, ItemModel.TwoParameter)["item 4"].ToString());
        Assert.Equal("item 4: harder for first by 0.45, with a p-value of 0.0012", Check(answers, ItemModel.Rasch)["item 4"].ToString());
    }

    [Theory]
    [InlineData(ItemModel.Rasch, 46337)]
    [InlineData(ItemModel.TwoParameter, 23169)]
    public void ACheckCannotHaveMoreItemsThanAFitCanHold(ItemModel model, int most)
    {
        // The factor of the second derivatives is one array with a row and a column for each value. An array has at most
        // 2,147,483,591 elements, so there are at most 46,340 rows. The second group takes two, and Rasch items share one.
        ItemGroupTest.EnsureCanHold(model, most);

        Assert.Throws<ArgumentException>(() => ItemGroupTest.EnsureCanHold(model, most + 1));
    }

    [Fact]
    public void ATableShowsTheSmallestPValuesFirst()
    {
        var answers = Simulate(seed: 107, second: [0, 0, 0, 0, 0, 1, 0, 0]);

        var both = Check(answers, ItemModel.TwoParameter);
        var rasch = Check(answers, ItemModel.Rasch);

        Assert.StartsWith("word 5: harder for south by ", both["word 5"].ToString(), StringComparison.Ordinal);
        var lines = both.ToString().Split('\n');
        Assert.Contains("Discrimination", lines[0], StringComparison.Ordinal);
        Assert.StartsWith("word 5 ", lines[2], StringComparison.Ordinal);
        Assert.Contains("Each difference is south minus north, for people of equal ability.", both.ToString(), StringComparison.Ordinal);
        Assert.DoesNotContain("Discrimination", rasch.ToString(), StringComparison.Ordinal);
        Assert.All(rasch, check => Assert.Equal((0.0, 0.0), (check.DiscriminationDifference, check.DiscriminationDifferenceError)));
        Assert.DoesNotContain("word 3 ", TextContentWriter.Render(both, new ContentOptions { MaxRows = 1 }), StringComparison.Ordinal);

        var frame = both.ToDataFrame();
        Assert.Equal(
            ["item", "firstAnswers", "secondAnswers", "difficultyDifference", "difficultyDifferenceError", "discriminationDifference",
                "discriminationDifferenceError", "chanceDifference", "pValue", "blankReason"],
            frame.Select(column => column.Name));
        Assert.Equal(both.Select(check => check.PValue), frame.Column<double>("pValue"));
        Assert.All(frame.Column<string>("blankReason"), reason => Assert.Equal("", reason));
        Assert.Equal(both.Select(check => check.DifficultyDifferenceError), frame.Column<double>("difficultyDifferenceError"));
    }

    [Fact]
    public void TheCheckNeedsTwoGroups()
    {
        var answers = Simulate(seed: 108);
        var three = answers.Groups.ToDictionary(pair => pair.Key, pair => pair.Key[^1] == '1' ? "east" : pair.Value);
        var plain = ItemResponseModel.Fit(answers.Responses, ItemModel.Rasch, cancellationToken: Token).GetFitOrThrow();
        var split = ItemResponseModel.Fit(answers.Responses, ItemModel.Rasch, three, cancellationToken: Token).GetFitOrThrow();

        Assert.Throws<InvalidOperationException>(() => plain.CheckGroups(answers.Responses, answers.Groups, cancellationToken: Token));
        Assert.Throws<InvalidOperationException>(() => split.CheckGroups(answers.Responses, three, cancellationToken: Token));
    }

    [Fact]
    public void TheCheckRefusesOtherArguments()
    {
        var (responses, groups) = Simulate(seed: 109);
        var fit = ItemResponseModel.Fit(responses, ItemModel.Rasch, groups, cancellationToken: Token).GetFitOrThrow();
        var turned = groups.ToDictionary(pair => pair.Key, pair => pair.Key[^1] == '3' ? "north" : pair.Value);
        var checks = fit.CheckGroups(responses, groups, ["word 1"], cancellationToken: Token);

        Assert.Throws<ArgumentNullException>("responses", () => fit.CheckGroups(null!, groups, cancellationToken: Token));
        Assert.Throws<ArgumentNullException>("groups", () => fit.CheckGroups(responses, null!, cancellationToken: Token));
        Assert.Throws<ArgumentException>("linkingItems", () => fit.CheckGroups(responses, groups, [], cancellationToken: Token));
        Assert.Throws<ArgumentException>("linkingItems", () => fit.CheckGroups(responses, groups, ["word 1", "Item 1"], cancellationToken: Token));
        Assert.Throws<ArgumentException>("linkingItems", () => fit.CheckGroups(responses, groups, [null!], cancellationToken: Token));
        Assert.Throws<ArgumentException>("linkingItems",
            () => fit.CheckGroups(responses, groups, [null!, "Item 1", "word 1"], cancellationToken: Token));
        Assert.Throws<ArgumentException>("responses", () => fit.CheckGroups(responses, turned, cancellationToken: Token));
        Assert.Throws<ArgumentOutOfRangeException>("maxDegreeOfParallelism",
            () => fit.CheckGroups(responses, groups, maxDegreeOfParallelism: 0, cancellationToken: Token));
        Assert.Throws<OperationCanceledException>(() => fit.CheckGroups(responses, groups, cancellationToken: new CancellationToken(true)));
        Assert.Throws<ArgumentException>("item", () => checks["word 1"]);
        Assert.Throws<ArgumentNullException>("item", () => checks[null!]);
        Assert.Throws<ArgumentOutOfRangeException>("index", () => checks[7]);
        Assert.Throws<ArgumentOutOfRangeException>("index", () => checks[-1]);
    }

    private static (ItemResponses Responses, Dictionary<string, string> Groups) ReadFaultyItems() => (
        AnswerRows.Read(s_reference.GetProperty("answers").EnumerateArray().Select(row => row.GetString()!)).ToResponses(),
        s_reference.GetProperty("groups").EnumerateArray().Index()
            .ToDictionary(row => $"person {row.Index}", row => row.Item.GetInt32() == 0 ? "first" : "second"));

    /// <summary>Simulates 400 people in the north and 500 in the south.</summary>
    /// <param name="seed">The seed.</param>
    /// <param name="second">How much harder each item is for the south.</param>
    /// <param name="keep">Decides who gets which item.</param>
    /// <param name="times">How many times as many people to simulate.</param>
    private static GroupedAnswers Simulate(ulong seed, double[]? second = null, Func<int, int, int, bool>? keep = null, int times = 1)
    {
        var bank = ItemFitTests.MakeBank(Items);
        var south = ItemBank.FromDifficulty(bank.Items.Select(item => item.Name), bank.Items.Select(item => item.Discrimination),
            bank.Items.Select((item, place) => item.Difficulty + (second?[place] ?? 0)));
        return GroupedAnswers.Simulate([bank, south], seed, [.. s_groups.Select(group => group with { People = times * group.People })],
            keep ?? ((_, _, _) => true));
    }

    /// <summary>Gives the south the opposite answer to item 4, as if someone had coded it the wrong way round.</summary>
    private static GroupedAnswers TurnItem4InSouth(GroupedAnswers answers) => answers with
    {
        Responses = Rewrite(answers, people => people, (person, item, yes) => yes != (item == 4 && answers.Groups[person] == "south")),
    };

    private static GroupedAnswers PutSouthFirst(GroupedAnswers answers) => answers with
    {
        Responses = Rewrite(answers, people => people.Reverse(), (_, _, yes) => yes),
    };

    private static ItemResponses Rewrite(GroupedAnswers answers, Func<IEnumerable<int>, IEnumerable<int>> order,
        Func<string, int, bool, bool> change)
    {
        var rows = new AnswerRows();
        foreach (var person in order(Enumerable.Range(0, answers.Responses.People.Count)))
        {
            var (items, yes) = answers.Responses.GetAnswers(person);
            var name = answers.Responses.People[person];
            foreach (var i in order(Enumerable.Range(0, items.Length)))
            {
                rows.Add(name, answers.Responses.Items[items.Span[i]], change(name, items.Span[i], yes.Span[i]) ? 1 : 0);
            }
        }

        return rows.ToResponses();
    }

    private static ItemGroupChecks Check(GroupedAnswers answers, ItemModel model, string[]? links = null, int threads = 1)
    {
        var checks = ItemResponseModel.Fit(answers.Responses, model, answers.Groups, cancellationToken: Token).GetFitOrThrow()
            .CheckGroups(answers.Responses, answers.Groups, links, threads, Token);

        // In every test, an item has a reason exactly if one of its two main numbers is missing.
        Assert.All(checks, check => Assert.Equal(
            double.IsNaN(check.PValue) || double.IsNaN(check.DifficultyDifference), check.BlankReason is not null));
        return checks;
    }

    private static (string, double, double, double, double, double, double) Describe(ItemGroupCheck check) => (check.Name,
        check.DifficultyDifference, check.DifficultyDifferenceError, check.DiscriminationDifference, check.DiscriminationDifferenceError,
        check.ChanceDifference, check.PValue);
}
