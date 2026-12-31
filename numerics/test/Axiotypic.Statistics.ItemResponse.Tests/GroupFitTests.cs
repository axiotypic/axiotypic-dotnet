// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.DataFrames;

namespace Axiotypic.Statistics.ItemResponse;

public sealed class GroupFitTests
{
    private const int Items = 12;

    private static readonly ItemBank s_bank = ItemFitTests.MakeBank(Items);

    // The younger group gets the first eight items, and the older group the last eight.
    private static readonly GroupedAnswers s_two = GroupedAnswers.Simulate(s_bank, seed: 40,
        [("younger", 400, -0.7, 0.7), ("older", 400, 0.7, 0.7)], (group, _, item) => group == 0 ? item < 8 : item >= 4);

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Theory]
    [InlineData(ItemModel.Rasch)]
    [InlineData(ItemModel.TwoParameter)]
    public void OneGroupGivesTheFitWithoutGroups(ItemModel model)
    {
        const double Tolerance = 1e-8;
        var responses = s_bank.Simulate(500, seed: 41, cancellationToken: Token);

        var without = ItemResponseModel.Fit(responses, model, cancellationToken: Token).GetFitOrThrow();
        var with = Fit(responses, model, responses.People.ToDictionary(person => person, _ => "everyone"));

        Assert.Empty(without.Groups);
        var group = Assert.Single(with.Groups);
        Assert.Equal(("everyone", 500, 0.0, 1.0), (group.Name, group.PersonCount, group.Mean, group.StandardDeviation));
        Assert.True(with.HasErrors);
        Assert.Equal(without.LogLikelihood, with.LogLikelihood, Tolerance);
        Assert.All(without.Items, (item, i) =>
        {
            Assert.Equal(item.Discrimination, with.Items[i].Discrimination, Tolerance);
            Assert.Equal(item.Difficulty, with.Items[i].Difficulty, Tolerance);
            Assert.Equal(item.DiscriminationError, with.Items[i].DiscriminationError, Tolerance);
            Assert.Equal(item.DifficultyError, with.Items[i].DifficultyError, Tolerance);
        });
        Assert.Same(AbilityPrior.StandardNormal, with.Bank.Prior);
    }

    [Theory]
    [InlineData(ItemModel.Rasch)]
    [InlineData(ItemModel.TwoParameter)]
    public void EveryoneTogetherHasAMeanOfZeroAndADeviationOfOne(ItemModel model)
    {
        // The groups differ in size and spread, and the oldest is linked to the youngest only through the one between them.
        var answers = GroupedAnswers.Simulate(s_bank, seed: 42,
            [("4 years", 200, -1, 0.5), ("5 years", 500, 0, 0.8), ("6 years", 300, 1, 1)],
            (group, _, item) => item >= 3 * group && item < 3 * group + 6);

        var fit = Fit(answers, model);

        Assert.Equal(["4 years", "5 years", "6 years"], fit.Groups.Select(group => group.Name));
        Assert.Equal([200, 500, 300], fit.Groups.Select(group => group.PersonCount));
        Assert.Equal(0, fit.Groups.Sum(group => 0.001 * group.PersonCount * group.Mean), 1e-12);
        Assert.Equal(1, fit.Groups.Sum(group => 0.001 * group.PersonCount *
            (group.Mean * group.Mean + group.StandardDeviation * group.StandardDeviation)), 1e-12);
        Assert.True(fit.Groups[0].Mean < fit.Groups[1].Mean && fit.Groups[1].Mean < fit.Groups[2].Mean);

        // The bank scores everyone with the mix of the three curves.
        Assert.Equal([0.2, 0.5, 0.3], fit.Bank.Prior.Weights.ToArray(), new ToleranceComparer(1e-15));
        Assert.Equal(fit.Groups.Select(group => group.Mean), fit.Bank.Prior.Means.ToArray());
        Assert.Equal(fit.Groups.Select(group => group.StandardDeviation), fit.Bank.Prior.Deviations.ToArray());
    }

    [Theory]
    [InlineData(ItemModel.Rasch)]
    [InlineData(ItemModel.TwoParameter)]
    public void TheOrderOfTheGroupsDoesNotMatter(ItemModel model)
    {
        // The first of the largest groups stays where it is during a step, so this also changes the steps.
        const double Tolerance = 1e-7;
        var rows = new AnswerRows().Add(s_two.Responses, (person, _) => person >= 400).Add(s_two.Responses, (person, _) => person < 400);

        var fit = Fit(s_two, model);
        var reordered = Fit(rows.ToResponses(), model, s_two.Groups);

        Assert.Equal(["older", "younger"], reordered.Groups.Select(group => group.Name));
        Assert.Equal(fit.LogLikelihood, reordered.LogLikelihood, Tolerance);
        Assert.Equal(fit.Groups[0].Mean, reordered.Groups[1].Mean, Tolerance);
        Assert.Equal(fit.Groups[0].StandardDeviation, reordered.Groups[1].StandardDeviation, Tolerance);
        Assert.All(fit.Items, item =>
        {
            var same = reordered.Items.Single(other => other.Name == item.Name);
            Assert.Equal(item.Discrimination, same.Discrimination, Tolerance);
            Assert.Equal(item.Difficulty, same.Difficulty, Tolerance);
        });
    }

    [Theory]
    [InlineData(ItemModel.Rasch)]
    [InlineData(ItemModel.TwoParameter)]
    public void OneThreadAndFourGiveTheSameResult(ItemModel model)
    {
        var one = Fit(s_two, model);
        var four = ItemResponseModel.Fit(s_two.Responses, model, s_two.Groups, maxDegreeOfParallelism: 4, Token).GetFitOrThrow();

        Assert.Equal(one.LogLikelihood, four.LogLikelihood);
        Assert.Equal(one.Items.Select(item => (item.Discrimination, item.Difficulty)),
            four.Items.Select(item => (item.Discrimination, item.Difficulty)));
        Assert.Equal(one.Groups.Select(group => (group.Mean, group.StandardDeviation)),
            four.Groups.Select(group => (group.Mean, group.StandardDeviation)));
    }

    [Fact]
    public void TurningTheScaleAroundKeepsTheLikelihood()
    {
        int[] groups = [.. Enumerable.Range(0, 800).Select(person => person / 400)];
        var data = FitData.Create(s_two.Responses, [.. Enumerable.Range(0, Items)], groups, groupCount: 2, Token);
        var curves = new NormalCurves([-0.6, 0.8], [0.7, 0.9], fixedCurve: 0);
        double[] intercepts = [.. Enumerable.Range(0, Items).Select(item => 1.5 - 0.3 * item)];

        var likelihood = new MarginalLikelihood(data, 60, curves.Range, 1);
        var value = likelihood.Evaluate(new ItemValues([.. Enumerable.Repeat(1.2, Items)], intercepts), curves, Token);
        var sets = data.LinkItems();
        var (turned, items) = curves.Turn(data, new ItemValues([.. Enumerable.Repeat(1.2, Items)], intercepts), sets,
            [.. Enumerable.Repeat(true, Items)]);
        var reversed = likelihood.Evaluate(items, turned, Token);

        Assert.All(items.Slopes, slope => Assert.True(slope < 0));
        Assert.Equal(value, reversed, 1e-9);
    }

    [Fact]
    public void ItemsThatNobodyLinksAreSetAsideIfOneGroupAnsweredThem()
    {
        // Each of the ten items has 60 people of its own, who are all in one group.
        var rows = new AnswerRows().Add(s_two.Responses);
        var groups = new Dictionary<string, string>(s_two.Groups);
        for (var person = 0; person < 600; person++)
        {
            rows.Add($"new {person}", $"alone {person % 10}", person / 10 % 2);
            groups.Add($"new {person}", person % 2 == 0 ? "younger" : "older");
        }

        var without = Fit(s_two, ItemModel.TwoParameter);
        var fit = Fit(rows.ToResponses(), ItemModel.TwoParameter, groups);

        Assert.Equal(10, fit.Unresolved.Count);
        Assert.All(fit.Unresolved, item => Assert.Equal(UnresolvedReason.FlatLikelihood, item.Reason));
        Assert.Equal(without.LogLikelihood, fit.LogLikelihood, 1e-7);
        Assert.Equal(without.Items.Select(item => item.Difficulty), fit.Items.Select(item => item.Difficulty), new ToleranceComparer(1e-6));
    }

    [Fact]
    public void TwoGroupsSettleAnItemThatNobodyLinks()
    {
        // The other items place both groups. So the share of yes answers in each group settles the two values of this item,
        // and the item fits both shares exactly.
        const int People = 100;
        (string Group, int Yes)[] shares = [("younger", 30), ("older", 70)];
        var rows = new AnswerRows().Add(s_two.Responses);
        var groups = new Dictionary<string, string>(s_two.Groups);
        foreach (var (group, yes) in shares)
        {
            for (var person = 0; person < People; person++)
            {
                rows.Add($"new {group} {person}", "alone", person < yes ? 1 : 0);
                groups.Add($"new {group} {person}", group);
            }
        }

        var without = Fit(s_two, ItemModel.TwoParameter);
        var fit = Fit(rows.ToResponses(), ItemModel.TwoParameter, groups);

        Assert.Empty(fit.Unresolved);
        Assert.Equal(2, fit.LinkedSetCount);
        Assert.Equal("alone", fit.Items[^1].Name);
        var gain = shares.Sum(share => share.Yes * Math.Log(share.Yes / (double)People) + (People - share.Yes) * Math.Log(1 - share.Yes / (double)People));
        Assert.Equal(without.LogLikelihood + gain, fit.LogLikelihood, 1e-7);
        Assert.Equal(without.Items.Select(item => item.Difficulty), fit.Items.Take(Items).Select(item => item.Difficulty), new ToleranceComparer(1e-6));
    }

    [Theory]
    [InlineData(ItemModel.Rasch)]
    [InlineData(ItemModel.TwoParameter)]
    public void AGroupThatSharesNoItemIsNamed(ItemModel model)
    {
        // The first two groups share items 3 to 5. The third group is on its own.
        var answers = GroupedAnswers.Simulate(s_bank, seed: 43, [("a", 200, -1, 0.5), ("b", 200, 0, 0.8), ("c", 300, 1, 1)],
            (group, _, item) => group == 2 ? item >= 8 : item >= 2 * group && item < 2 * group + 6);

        var failure = Fail(answers, model);

        Assert.Equal((ItemFitError.UnlinkedGroup, "c"), (failure.Error, failure.Group));
        Assert.Empty(failure.Unresolved);
        var thrown = Assert.Throws<InvalidOperationException>(failure.GetFitOrThrow);
        Assert.Equal("There is no fit. The group c shares no item with the others.", thrown.Message);
    }

    [Theory]
    [InlineData(4, false)]
    [InlineData(5, true)]
    public void AGroupWhoseOnlySharedItemIsSetAsideIsNamed(int yesCount, bool isLinked)
    {
        // Every item but the shared one belongs to one group.
        var answers = GroupedAnswers.Simulate(s_bank, seed: 44, [("younger", 300, -0.7, 0.7), ("older", 200, 0.7, 0.7)],
            (group, _, item) => item % 2 == group);
        var rows = new AnswerRows().Add(answers.Responses);
        for (var person = 0; person < 500; person++)
        {
            rows.Add(answers.Responses.People[person], "shared", person % 100 == 0 && person / 100 < yesCount ? 1 : 0);
        }

        var result = ItemResponseModel.Fit(rows.ToResponses(), ItemModel.Rasch, answers.Groups, cancellationToken: Token);

        if (isLinked)
        {
            Assert.Empty(result.GetFitOrThrow().Unresolved);
            return;
        }

        var failure = Assert.IsType<ItemFitResult.Failure>(result);
        Assert.Equal((ItemFitError.UnlinkedGroup, "older"), (failure.Error, failure.Group));
        Assert.Equal(["shared"], failure.Unresolved.Select(item => item.Name));
        Assert.Equal("There is no fit. The group older shares no item with the others, after the fit set aside 1 of the items.",
            Assert.Throws<InvalidOperationException>(failure.GetFitOrThrow).Message);
    }

    [Fact]
    public void AGroupWithoutAnswersToTheOtherItemsIsNamed()
    {
        // The only item of the third group has no yes answers, so nobody of that group is left in the fit.
        var rows = new AnswerRows().Add(s_two.Responses);
        var groups = new Dictionary<string, string>(s_two.Groups);
        for (var person = 0; person < 50; person++)
        {
            rows.Add($"new {person}", "hard", 0);
            groups.Add($"new {person}", "newest");
        }

        var failure = Assert.IsType<ItemFitResult.Failure>(
            ItemResponseModel.Fit(rows.ToResponses(), ItemModel.TwoParameter, groups, cancellationToken: Token));

        Assert.Equal((ItemFitError.UnlinkedGroup, "newest"), (failure.Error, failure.Group));
    }

    [Theory]
    [InlineData(ItemModel.Rasch, 100)]
    [InlineData(ItemModel.TwoParameter, 100)]
    [InlineData(ItemModel.Rasch, 1)]
    [InlineData(ItemModel.TwoParameter, 1)]
    public void AGroupWhoseCurveTheAnswersDoNotSettleIsNamed(ItemModel model, int people)
    {
        // If everyone in a group says yes to everything, its mean has no limit. One person does not show a spread.
        var rows = new AnswerRows().Add(s_two.Responses);
        var groups = new Dictionary<string, string>(s_two.Groups);
        for (var person = 0; person < people; person++)
        {
            groups.Add($"new {person}", "newest");
            for (var item = 0; item < Items; item++)
            {
                rows.Add($"new {person}", s_bank.Items[item].Name, people > 1 || item % 2 == 0 ? 1 : 0);
            }
        }

        var failure = Assert.IsType<ItemFitResult.Failure>(
            ItemResponseModel.Fit(rows.ToResponses(), model, groups, cancellationToken: Token));

        Assert.Equal((ItemFitError.UnresolvedGroup, "newest"), (failure.Error, failure.Group));
        Assert.Equal("There is no fit. The answers do not settle the mean or the spread of ability in the group newest.",
            Assert.Throws<InvalidOperationException>(failure.GetFitOrThrow).Message);
    }

    [Theory]
    [InlineData(ItemModel.Rasch, true)]
    [InlineData(ItemModel.Rasch, false)]
    [InlineData(ItemModel.TwoParameter, true)]
    [InlineData(ItemModel.TwoParameter, false)]
    public void AGroupWithOneItemIsNamedWhereverItComes(ItemModel model, bool comesFirst)
    {
        // Both groups have 300 people. One share of yes answers cannot settle a mean and a standard deviation.
        var all = s_bank.Simulate(300, seed: 40, cancellationToken: Token);
        var rows = new AnswerRows();
        if (!comesFirst)
        {
            rows.Add(all);
        }

        for (var person = 0; person < 300; person++)
        {
            rows.Add($"new {person}", s_bank.Items[5].Name, person % 2);
        }

        if (comesFirst)
        {
            rows.Add(all);
        }

        var responses = rows.ToResponses();
        var groups = responses.People.ToDictionary(person => person, person => person.StartsWith("new", StringComparison.Ordinal) ? "one" : "all");
        var failure = Fail(new GroupedAnswers(responses, groups), model);

        Assert.Equal((ItemFitError.UnresolvedGroup, "one"), (failure.Error, failure.Group));
    }

    [Theory]
    [InlineData(ItemModel.Rasch, 100)]
    [InlineData(ItemModel.TwoParameter, 100)]
    [InlineData(ItemModel.Rasch, 1_000)]
    [InlineData(ItemModel.TwoParameter, 1_000)]
    public void AGroupThatSaysYesToEverythingIsNamedWhereverItComes(ItemModel model, int people)
    {
        // The other two groups have 400 people each.
        var rows = new AnswerRows();
        var groups = new Dictionary<string, string>(s_two.Groups);
        for (var person = 0; person < people; person++)
        {
            groups.Add($"new {person}", "newest");
            for (var item = 0; item < Items; item++)
            {
                rows.Add($"new {person}", s_bank.Items[item].Name, 1);
            }
        }

        var first = Fail(new GroupedAnswers(rows.Add(s_two.Responses).ToResponses(), groups), model);

        Assert.Equal((ItemFitError.UnresolvedGroup, "newest"), (first.Error, first.Group));
    }

    [Theory]
    [InlineData(ItemModel.Rasch)]
    [InlineData(ItemModel.TwoParameter)]
    public void AnUnlinkedGroupIsNamedEvenIfItIsTheLargest(ItemModel model)
    {
        var answers = GroupedAnswers.Simulate(s_bank, seed: 45, [("a", 60, -1, 0.5), ("b", 60, 0, 0.8), ("c", 300, 1, 1)],
            (group, _, item) => group == 2 ? item >= 6 : item < 6);

        var failure = Fail(answers, model);

        Assert.Equal((ItemFitError.UnlinkedGroup, "c"), (failure.Error, failure.Group));
    }

    [Theory]
    [InlineData(ItemModel.Rasch)]
    [InlineData(ItemModel.TwoParameter)]
    public void NoGroupIsNamedIfEachHasALink(ItemModel model)
    {
        var answers = GroupedAnswers.Simulate(s_bank, seed: 46, [("a", 60, -1, 0.5), ("b", 70, 0, 0.8), ("c", 80, 1, 1), ("d", 90, 1, 1)],
            (group, _, item) => group < 2 ? item < 6 : item >= 6);

        var failure = Fail(answers, model);

        Assert.Equal((ItemFitError.UnlinkedGroup, null), (failure.Error, failure.Group));
        Assert.Equal("There is no fit. The groups form separate sets, and no item links one set to another.",
            Assert.Throws<InvalidOperationException>(failure.GetFitOrThrow).Message);
    }

    [Theory]
    [InlineData(ItemModel.Rasch, 1)]
    [InlineData(ItemModel.TwoParameter, 2)]
    public void AGroupThatLosesItsLinkIsNamedEvenIfTooFewItemsAreLeft(ItemModel model, int ownItems)
    {
        // The shared item has four yes answers, so the fit sets it aside. The second group then has no answer left.
        var rows = new AnswerRows();
        var groups = new Dictionary<string, string>();
        for (var person = 0; person < 30; person++)
        {
            var isFirst = person < 20;
            groups.Add($"person {person}", isFirst ? "a" : "b");
            rows.Add($"person {person}", "shared", person % 8 == 0 ? 1 : 0);
            for (var item = 0; isFirst && item < ownItems; item++)
            {
                rows.Add($"person {person}", $"own {item}", (person + item) % 2);
            }
        }

        var failure = Fail(new GroupedAnswers(rows.ToResponses(), groups), model);

        Assert.Equal((ItemFitError.UnlinkedGroup, "b"), (failure.Error, failure.Group));
        Assert.Equal("shared", Assert.Single(failure.Unresolved).Name);
    }

    [Fact]
    public void PartsOfTheScaleWithOneGroupInCommonTurnSeparately()
    {
        // Nobody links the two halves of the items. The ages 4 and 5 answered the first half, and 5 and 6 the second. Only the
        // first half is the wrong way round, so it must turn around the mean of the 5-year-olds, and take the others along.
        var answers = GroupedAnswers.Simulate(s_bank, seed: 47, [("4", 300, -0.8, 0.6), ("5", 400, 0, 0.8), ("6", 300, 0.8, 0.7)],
            (group, person, item) => item < 6 ? group == 0 || (group == 1 && person < 200) : group == 2 || (group == 1 && person >= 200));
        int[] groups = [.. answers.Responses.People.Select(person => answers.Groups[person][0] - '4')];
        var data = FitData.Create(answers.Responses, [.. Enumerable.Range(0, Items)], groups, groupCount: 3, Token);
        var curves = new NormalCurves([-0.9, 0.2, 1.1], [0.6, 0.8, 0.7], fixedCurve: 2);
        var items = new ItemValues([.. Enumerable.Range(0, Items).Select(item => item < 6 ? -1.2 : 1.4)],
            [.. Enumerable.Range(0, Items).Select(item => 1.5 - 0.3 * item)]);

        var sets = data.LinkItems();
        curves.LinkDirections(data, sets);
        var (turnedCurves, turned) = curves.Turn(data, items, sets, [.. Enumerable.Range(0, Items).Select(item => item < 6)]);

        Assert.Equal(2, sets.Count);
        Assert.All(turned.Slopes, slope => Assert.True(slope > 0));
        var means = ((NormalCurves)turnedCurves).Means.ToArray();
        Assert.Equal((0.2 + 0.9) / (1.1 - 0.2), (means[0] - means[1]) / (means[2] - means[1]), 1e-12);
        Assert.Equal(Evaluate(items, curves), Evaluate(turned, turnedCurves), 1e-8);

        double Evaluate(ItemValues values, AbilityCurves at) => new MarginalLikelihood(data, 60, at.Range, 1).Evaluate(values, at, Token);
    }

    [Fact]
    public void PartsOfTheScaleWithTwoGroupsInCommonTurnTogether()
    {
        // Two groups answered both halves of the items, and nobody links these.
        var answers = GroupedAnswers.Simulate(s_bank, seed: 48, [("a", 100, 0, 1), ("b", 100, 0, 1)],
            (_, person, item) => item < 6 == person < 50);
        int[] groups = [.. answers.Responses.People.Select(person => answers.Groups[person] == "a" ? 0 : 1)];
        var data = FitData.Create(answers.Responses, [.. Enumerable.Range(0, Items)], groups, groupCount: 2, Token);
        var sets = data.LinkItems();

        Assert.Equal(2, sets.Count);
        NormalCurves.Create(data).LinkDirections(data, sets);
        Assert.Equal(1, sets.Count);
    }

    [Theory]
    [InlineData(4)]
    [InlineData(32)]
    public void ItemsThatOneGroupAnsweredChooseTheirOwnDirection(ulong seed)
    {
        // Three of the six items point the other way. Which three the fit keeps must not depend on the items of other people.
        var bank = ItemBank.FromDifficulty(["a", "b", "c", "d", "e", "f"], [1, 1.5, 2, 1, 1.5, 2], [-0.5, 0, 0.5, -0.5, 0, 0.5]);
        var simulated = bank.Simulate(people: 300, seed, cancellationToken: Token);
        var rows = new AnswerRows();
        var groups = new Dictionary<string, string>(s_two.Groups);
        for (var person = 0; person < simulated.People.Count; person++)
        {
            groups.Add($"other {person}", "younger");
            var (items, answers) = simulated.GetAnswers(person);
            for (var i = 0; i < items.Length; i++)
            {
                rows.Add($"other {person}", simulated.Items[items.Span[i]], answers.Span[i] == items.Span[i] < 3 ? 0 : 1);
            }
        }

        var alone = ItemResponseModel.Fit(rows.ToResponses(), ItemModel.TwoParameter, cancellationToken: Token).GetFitOrThrow();
        var both = Fit(rows.Add(s_two.Responses).ToResponses(), ItemModel.TwoParameter, groups);

        Assert.Equal(["a", "b", "c"], alone.Items.Select(item => item.Name));
        Assert.Equal([.. alone.Items.Select(item => item.Name), .. s_bank.Items.Select(item => item.Name)],
            both.Items.Select(item => item.Name));

        // The items keep their values if ability is measured in the units of the younger group.
        var younger = both.Groups.Single(group => group.Name == "younger");
        Assert.All(alone.Items, (item, i) =>
        {
            Assert.Equal(item.Discrimination, both.Items[i].Discrimination * younger.StandardDeviation, 1e-6);
            Assert.Equal(item.Difficulty, (both.Items[i].Difficulty - younger.Mean) / younger.StandardDeviation, 1e-6);
        });
    }

    [Fact]
    public void AFitWithGroupsSaysThatItHasNoErrors()
    {
        var fit = Fit(s_two, ItemModel.TwoParameter);
        var text = fit.ToString().ReplaceLineEndings("\n");
        var item = fit.Items[0];

        Assert.False(fit.HasErrors);
        Assert.True(double.IsNaN(item.DiscriminationError) && double.IsNaN(item.DifficultyError));
        Assert.Equal((double.NaN, double.NaN), item.GetDiscriminationInterval());
        Assert.Equal((double.NaN, double.NaN), item.GetDifficultyInterval());
        Assert.Equal($"{item.Name}: discrimination {item.Discrimination:F2}, difficulty {item.Difficulty:F2}", item.ToString());
        Assert.All(fit.ToDataFrame().Column<double>("difficultyError"), error => Assert.True(double.IsNaN(error)));
        Assert.StartsWith("Item     Discrimination  Difficulty  Answers\n", text, StringComparison.Ordinal);
        Assert.Contains("A fit with groups gives no standard errors.", text, StringComparison.Ordinal);
        Assert.Contains("Group    People  Mean ability  Standard deviation\n", text, StringComparison.Ordinal);
        Assert.StartsWith("younger: 400 people, with a mean of -0.", fit.Groups[0].ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public void EveryPersonNeedsAGroup()
    {
        var groups = new Dictionary<string, string>(s_two.Groups) { ["not asked"] = "nobody" };

        // A person without answers does not matter, and neither does their group.
        Assert.Equal(["younger", "older"], Fit(s_two.Responses, ItemModel.Rasch, groups).Groups.Select(group => group.Name));

        groups["older 3"] = "";
        Assert.StartsWith("The name of the group of the person older 3 is missing or empty.",
            Assert.Throws<ArgumentException>("groups", () => Fit(s_two.Responses, ItemModel.Rasch, groups)).Message,
            StringComparison.Ordinal);
        groups.Remove("older 3");
        Assert.StartsWith("The person older 3 has no group.",
            Assert.Throws<ArgumentException>("groups", () => Fit(s_two.Responses, ItemModel.Rasch, groups)).Message,
            StringComparison.Ordinal);
        Assert.Throws<ArgumentNullException>("groups", () => Fit(s_two.Responses, ItemModel.Rasch, null!));
    }

    private static ItemFit Fit(GroupedAnswers answers, ItemModel model) => Fit(answers.Responses, model, answers.Groups);

    private static ItemFit Fit(ItemResponses responses, ItemModel model, IReadOnlyDictionary<string, string> groups) =>
        ItemResponseModel.Fit(responses, model, groups, cancellationToken: Token).GetFitOrThrow();

    private static ItemFitResult.Failure Fail(GroupedAnswers answers, ItemModel model) => Assert.IsType<ItemFitResult.Failure>(
        ItemResponseModel.Fit(answers.Responses, model, answers.Groups, cancellationToken: Token));

    private sealed class ToleranceComparer(double tolerance) : IEqualityComparer<double>
    {
        public bool Equals(double x, double y) => Math.Abs(x - y) <= tolerance;

        public int GetHashCode(double value) => 0;
    }
}
