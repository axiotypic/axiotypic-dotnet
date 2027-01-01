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
        var turned = new AnswerRows();
        foreach (var person in Enumerable.Range(0, answers.Responses.People.Count).Reverse())
        {
            var (items, yes) = answers.Responses.GetAnswers(person);
            for (var i = items.Length - 1; i >= 0; i--)
            {
                turned.Add(answers.Responses.People[person], answers.Responses.Items[items.Span[i]], yes.Span[i] ? 1 : 0);
            }
        }

        string[]? links = hasLinks ? ["word 1", "word 6"] : null;
        var checks = Check(answers, model, links);
        var reversed = Check(answers with { Responses = turned.ToResponses() }, model, links);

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
        // The south gave the opposite answer to item 4, as if someone had coded it the wrong way round.
        var ordinary = Simulate(seed: 103);
        var rows = new AnswerRows();
        for (var person = 0; person < ordinary.Responses.People.Count; person++)
        {
            var (items, yes) = ordinary.Responses.GetAnswers(person);
            var name = ordinary.Responses.People[person];
            for (var i = 0; i < items.Length; i++)
            {
                var isTurned = items.Span[i] == 4 && ordinary.Groups[name] == "south";
                rows.Add(name, ordinary.Responses.Items[items.Span[i]], yes.Span[i] != isTurned ? 1 : 0);
            }
        }

        var responses = rows.ToResponses();
        var fit = ItemResponseModel.Fit(responses, ItemModel.TwoParameter, ordinary.Groups, cancellationToken: Token).GetFitOrThrow();
        foreach (var check in new[] { Check(null), Check(["word 0", "word 2", "word 3", "word 6"]) })
        {
            Assert.InRange(check.PValue, 0, 1e-12);
            Assert.InRange(check.DiscriminationDifference, -5, -1.5);
            Assert.Equal(double.NaN, check.DifficultyDifference);
            Assert.Equal(double.NaN, check.DifficultyDifferenceError);
            Assert.StartsWith("word 4: no difficulty in one of the groups, with a p-value of ", check.ToString(), StringComparison.Ordinal);
        }

        // Two weak links cannot hold the scale of the south in place if it has to fit this item too. Then there is no second fit.
        Assert.Equal(double.NaN, Check(["word 0", "word 2"]).PValue);

        ItemGroupCheck Check(string[]? links) =>
            fit.CheckGroups(responses, ordinary.Groups, links, cancellationToken: Token)["word 4"];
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
        Assert.Equal("word 2: the answers cannot tell whether it is harder for a group", checks["word 2"].ToString());
        Assert.Contains("A blank means that the answers cannot tell.", checks.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public void AnItemThatIsTheOnlyLinkHasNoCheck()
    {
        // The north got items 0 to 4 and the south got items 4 to 7.
        var answers = Simulate(seed: 105, keep: (group, _, item) => group == 0 ? item <= 4 : item >= 4);

        var checks = Check(answers, ItemModel.Rasch);

        Assert.Equal(0, checks.TestedCount);
        Assert.Equal((400, 500), (checks["word 4"].FirstAnswerCount, checks["word 4"].SecondAnswerCount));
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
        Assert.Equal(6, checks.Count);
        Assert.Equal(5, checks.Count(check => check.PValue > 0.001));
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
                "discriminationDifferenceError", "chanceDifference", "pValue"],
            frame.Select(column => column.Name));
        Assert.Equal(both.Select(check => check.PValue), frame.Column<double>("pValue"));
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

    private static ItemGroupChecks Check(GroupedAnswers answers, ItemModel model, string[]? links = null, int threads = 1) =>
        ItemResponseModel.Fit(answers.Responses, model, answers.Groups, cancellationToken: Token).GetFitOrThrow()
            .CheckGroups(answers.Responses, answers.Groups, links, threads, Token);

    private static (string, double, double, double, double, double, double) Describe(ItemGroupCheck check) => (check.Name,
        check.DifficultyDifference, check.DifficultyDifferenceError, check.DiscriminationDifference, check.DiscriminationDifferenceError,
        check.ChanceDifference, check.PValue);
}
