// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.DataFrames;

namespace Axiotypic.Statistics.ItemResponse;

public sealed class ItemFitTests
{
    private const int People = 1_461;
    private const int Items = 40;

    private static readonly ItemBank s_bank = MakeBank(Items);
    private static readonly ItemResponses s_ordinary = s_bank.Simulate(People, seed: 3);

    // The places of the people, with the highest score first. The true ability settles ties.
    private static readonly int[] s_highest =
    [
        .. Enumerable.Range(0, People).OrderByDescending(person => s_ordinary.GetAnswers(person).Answers.ToArray().Count(yes => yes))
            .ThenByDescending(person => s_ordinary.TrueAbilities![person]),
    ];

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public void ItemsThatTheAnswersCannotPlaceAreSetAside()
    {
        var ablest = Enumerable.Range(0, People).OrderByDescending(person => s_ordinary.TrueAbilities![person]).Take(3).ToHashSet();
        var highest = s_highest.Take(12).ToHashSet();
        var rows = new AnswerRows().Add(s_ordinary);
        for (var person = 0; person < People; person++)
        {
            rows.Add(s_ordinary.People[person], "one yes", person == 700 ? 1 : 0);
            rows.Add(s_ordinary.People[person], "three ablest", ablest.Contains(person) ? 1 : 0);
            rows.Add(s_ordinary.People[person], "12 highest", highest.Contains(person) ? 1 : 0);
        }

        for (var person = 0; person < 100; person++)
        {
            rows.Add($"other {person}", "answered alone", person % 2);
        }

        var without = Fit(s_ordinary, ItemModel.TwoParameter);
        var fit = Fit(rows.ToResponses(), ItemModel.TwoParameter);

        Assert.Equal(
            [
                ("one yes", UnresolvedReason.TooFewAnswers, People, 1),
                ("three ablest", UnresolvedReason.TooFewAnswers, People, 3),
                ("12 highest", UnresolvedReason.UnlimitedDiscrimination, People, 12),
                ("answered alone", UnresolvedReason.FlatLikelihood, 100, 50),
            ],
            fit.Unresolved.Select(item => (item.Name, item.Reason, item.AnswerCount, item.YesCount)));
        Assert.Equal(s_ordinary.Items, fit.Bank.Items.Select(item => item.Name));
        Assert.Equal(People, fit.PersonCount);
        AssertSame(without, fit);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void AnItemWithoutAPositiveDiscriminationIsSetAside(bool isReversed)
    {
        // The most able people say no to the first item. The second has the same share of yes answers in every part of the
        // order.
        var rows = new AnswerRows().Add(s_ordinary);
        for (var place = 0; place < People; place++)
        {
            rows.Add(s_ordinary.People[s_highest[place]], "new", isReversed ? (place * 7 % People < place ? 1 : 0) : place / 2 % 2);
        }

        var fit = Fit(rows.ToResponses(), ItemModel.TwoParameter);
        if (isReversed)
        {
            var item = Assert.Single(fit.Unresolved);
            Assert.Equal(("new", UnresolvedReason.NoPositiveDiscrimination), (item.Name, item.Reason));
            Assert.Equal("new: a yes is not more likely from people with more ability", item.ToString());
            AssertSame(Fit(s_ordinary, ItemModel.TwoParameter), fit);
        }
        else
        {
            // Chance gives such an item a small discrimination of either sign.
            Assert.True(fit.Unresolved.Count == 1 || fit.Items[^1].Discrimination < 3 * fit.Items[^1].DiscriminationError);
        }
    }

    [Theory]
    [InlineData(3)]
    [InlineData(18)]
    [InlineData(43)]
    [InlineData(96)]
    public void AnUpwardCurveIsNotFlat(ulong seed)
    {
        // The first rounds leave these fits where the likelihood curves upward in some direction. An earlier version took that
        // for a flat likelihood and set aside three of the items.
        var bank = ItemBank.FromDifficulty(["a", "b", "c", "d", "e"], [0.3, 0.4, 0.5, 0.4, 0.3], [-1, -0.5, 0, 0.5, 1]);

        var fit = Fit(bank.Simulate(people: 1_000, seed, cancellationToken: Token), ItemModel.TwoParameter);

        Assert.Empty(fit.Unresolved);
        Assert.Equal(5, fit.Items.Count);
    }

    [Fact]
    public void TwoItemsThatTheSamePeopleAnswerAloneAreSetAside()
    {
        // Two items have four patterns of answers, which cannot settle four values.
        var rows = new AnswerRows().Add(s_ordinary);
        for (var person = 0; person < 200; person++)
        {
            rows.Add($"other {person}", "a", person % 2).Add($"other {person}", "b", person % 5 < 3 ? person % 2 : 1 - person % 2);
        }

        var fit = Fit(rows.ToResponses(), ItemModel.TwoParameter);

        Assert.Equal(["a", "b"], fit.Unresolved.Select(item => item.Name));
        Assert.All(fit.Unresolved, item => Assert.Equal(UnresolvedReason.FlatLikelihood, item.Reason));
        AssertSame(Fit(s_ordinary, ItemModel.TwoParameter), fit);
    }

    [Fact]
    public void ARaschFitPlacesAnItemThatNoPersonLinks()
    {
        // The shared discrimination settles the value. The fit says that it rests on the assumption of one population.
        var rows = new AnswerRows().Add(s_ordinary);
        for (var person = 0; person < 100; person++)
        {
            rows.Add($"other {person}", "answered alone", person % 2);
        }

        var fit = Fit(rows.ToResponses(), ItemModel.Rasch);

        Assert.Empty(fit.Unresolved);
        Assert.Equal((1, 2), (Fit(s_ordinary, ItemModel.Rasch).LinkedSetCount, fit.LinkedSetCount));
        Assert.Equal(People + 100, fit.PersonCount);
        Assert.Equal(0, fit.Items[^1].Difficulty, 1e-9);
        Assert.Contains("No person links the 2 sets of items.", fit.ToString(), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(ItemModel.Rasch)]
    [InlineData(ItemModel.TwoParameter)]
    public void ReversedAnswersReverseTheDifficulties(ItemModel model)
    {
        var rows = new AnswerRows();
        for (var person = 0; person < People; person++)
        {
            var (items, answers) = s_ordinary.GetAnswers(person);
            for (var i = 0; i < items.Length; i++)
            {
                rows.Add(s_ordinary.People[person], s_ordinary.Items[items.Span[i]], answers.Span[i] ? 0 : 1);
            }
        }

        var fit = Fit(s_ordinary, model);
        var reversed = Fit(rows.ToResponses(), model);

        Assert.Equal(fit.LogLikelihood, reversed.LogLikelihood, 1e-7);
        Assert.All(fit.Items, (item, i) =>
        {
            Assert.Equal(item.Discrimination, reversed.Items[i].Discrimination, 1e-6);
            Assert.Equal(-item.Difficulty, reversed.Items[i].Difficulty, 1e-6);
            Assert.Equal(item.DifficultyError, reversed.Items[i].DifficultyError, 1e-6);
        });
    }

    [Theory]
    [InlineData(ItemModel.Rasch)]
    [InlineData(ItemModel.TwoParameter)]
    public void OneThreadAndFourGiveTheSameResult(ItemModel model)
    {
        // A third of the answers are missing, so that people answer different items.
        var responses = new AnswerRows().Add(s_ordinary, (person, item) => (person * 31 + item * 17) % 3 != 0).ToResponses();

        var one = ItemResponseModel.Fit(responses, model, cancellationToken: Token).GetFitOrThrow();
        var four = ItemResponseModel.Fit(responses, model, maxDegreeOfParallelism: 4, Token).GetFitOrThrow();

        Assert.Equal(one.LogLikelihood, four.LogLikelihood);
        Assert.Equal(one.Items.Select(GetValues), four.Items.Select(GetValues));
    }

    [Fact]
    public void ACanceledFitThrowsWithTheCallersToken()
    {
        using var canceled = new CancellationTokenSource();
        canceled.Cancel();
        var before = Assert.Throws<OperationCanceledException>(
            () => ItemResponseModel.Fit(s_ordinary, ItemModel.Rasch, cancellationToken: canceled.Token));
        Assert.Equal(canceled.Token, before.CancellationToken);
    }

    [Theory]
    [Trait("Tier", "Slow")]
    [InlineData(1)]
    [InlineData(4)]
    public void AFitThatIsRunningCanBeCanceled(int threads)
    {
        // The whole fit takes far longer than the wait.
        var responses = MakeBank(400).Simulate(3_000, seed: 5, maxDegreeOfParallelism: 4, Token);
        var token = Canceler.CancelAfter(milliseconds: 100);

        var thrown = Assert.ThrowsAny<OperationCanceledException>(
            () => ItemResponseModel.Fit(responses, ItemModel.TwoParameter, threads, token));

        Assert.Equal(token, thrown.CancellationToken);
    }

    [Fact]
    [Trait("Tier", "Slow")]
    public void ALongTestGetsMoreNodes()
    {
        var responses = MakeBank(680).Simulate(1_000, seed: 6, maxDegreeOfParallelism: 4, Token);

        var fit = ItemResponseModel.Fit(responses, ItemModel.TwoParameter, maxDegreeOfParallelism: 4, Token).GetFitOrThrow();
        var many = ItemResponseModel.FitWith(ItemFitSettings.Default with { Half = 480, AddsNodes = false }, responses,
            ItemModel.TwoParameter, groups: null, AbilityShape.Normal, maxDegreeOfParallelism: 4, Token).GetFitOrThrow();
        var few = ItemResponseModel.FitWith(ItemFitSettings.Default with { AddsNodes = false }, responses,
            ItemModel.TwoParameter, groups: null, AbilityShape.Normal, maxDegreeOfParallelism: 4, Token);

        Assert.Equal(961, many.NodeCount);
        Assert.InRange(fit.NodeCount, 62, 960);
        Assert.All(fit.Items, (item, i) =>
        {
            Assert.Equal(many.Items[i].Discrimination, item.Discrimination, 0.001);
            Assert.Equal(many.Items[i].Difficulty, item.Difficulty, 0.001);
        });

        // Without more nodes the values are wrong, so the comparison above means something.
        Assert.True(few is not ItemFitResult.Fitted fitted ||
            fitted.Fit.Items.Zip(many.Items).Max(pair => Math.Abs(pair.First.Discrimination - pair.Second.Discrimination)) > 0.01);
    }

    [Fact]
    public void AnswersWithoutASharedAbilityGiveNoRaschFit()
    {
        // The number of people with each pattern. People who say yes to one item are less likely to say yes to the other.
        var answers = AnswerRows.Read([.. Enumerable.Repeat("00", 20), .. Enumerable.Repeat("01", 30),
            .. Enumerable.Repeat("10", 30), .. Enumerable.Repeat("11", 20)]).ToResponses();

        var failure = Assert.IsType<ItemFitResult.Failure>(ItemResponseModel.Fit(answers, ItemModel.Rasch, cancellationToken: Token));

        Assert.Equal((ItemFitError.NoSharedAbility, ItemModel.Rasch), (failure.Error, failure.Model));
        Assert.Empty(failure.Unresolved);
        var thrown = Assert.Throws<InvalidOperationException>(failure.GetFitOrThrow);
        Assert.Equal("There is no fit. People who say yes to one item are no more likely to say yes to another.", thrown.Message);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void ARaschFitNeedsAnswersThatSettleTheDiscrimination(bool isPerfectOrder)
    {
        var rows = new AnswerRows();
        for (var person = 0; person < (isPerfectOrder ? 90 : 480); person++)
        {
            if (isPerfectOrder)
            {
                // Everyone who says yes to an item says yes to every easier one.
                for (var item = 0; item < 8; item++)
                {
                    rows.Add($"person {person}", $"item {item}", person % 9 > item ? 1 : 0);
                }
            }
            else
            {
                rows.Add($"person {person}", $"item {person % 8}", person / 8 % 3 == 0 ? 1 : 0);
            }
        }

        var failure = Assert.IsType<ItemFitResult.Failure>(
            ItemResponseModel.Fit(rows.ToResponses(), ItemModel.Rasch, cancellationToken: Token));

        Assert.Equal(ItemFitError.FlatLikelihood, failure.Error);
        Assert.Throws<InvalidOperationException>(failure.GetFitOrThrow);
    }

    [Fact]
    public void AFitWithTooFewItemsSaysWhichItSetAside()
    {
        var answers = AnswerRows.Read([.. Enumerable.Repeat("0000", 40), .. Enumerable.Repeat("1100", 40), "1110", "1111"]);

        var failure = Assert.IsType<ItemFitResult.Failure>(
            ItemResponseModel.Fit(answers.ToResponses(), ItemModel.TwoParameter, cancellationToken: Token));

        Assert.Equal(ItemFitError.TooFewItems, failure.Error);
        Assert.Equal(["item 2", "item 3"], failure.Unresolved.Select(item => item.Name));
        var thrown = Assert.Throws<InvalidOperationException>(failure.GetFitOrThrow);
        Assert.Equal("There is no fit. The fit set aside 2 of the items, and fewer than 3 are left. The first is item 2: " +
            "2 of 82 people said yes.", thrown.Message);
    }

    [Fact]
    public void TheTableHoldsEveryItemAndWhatWasSetAside()
    {
        int[] people = [138, 19, 16, 7, 52, 15, 28, 16, 141, 28, 47, 29, 149, 58, 127, 130];
        var fit = Fit(AnswerRows.Read(people.SelectMany((count, pattern) => Enumerable.Repeat($"{pattern:b4}{pattern / 15}", count)))
            .Add("person 0", "rare", 1).ToResponses(), ItemModel.Rasch);

        Assert.StartsWith("""
            Item    Discrimination      Error  Difficulty      Error  Answers
            """.ReplaceLineEndings(), fit.ToString().ReplaceLineEndings(), StringComparison.Ordinal);
        Assert.Contains("Items set aside: 1.", fit.ToString(), StringComparison.Ordinal);
        Assert.Contains("rare: 1 of 1 people said yes.", fit.ToString(), StringComparison.Ordinal);
        var frame = fit.ToDataFrame();
        Assert.Equal(["item", "discrimination", "discriminationError", "difficulty", "difficultyError", "answers", "yes"],
            frame.Select(column => column.Name));
        Assert.Equal(fit.Items.Select(item => item.DifficultyError), frame.Column<double>("difficultyError"));
        Assert.Equal(fit.Items.Select(item => item.YesCount), frame.Column<int>("yes"));
    }

    [Fact]
    public void AnIntervalNeedsALevelBetweenZeroAndOne()
    {
        var item = Fit(s_ordinary, ItemModel.TwoParameter).Items[0];

        var (lower, upper) = item.GetDifficultyInterval();
        var (wideLower, wideUpper) = item.GetDiscriminationInterval(level: 0.99);

        Assert.Equal(1.959964 * item.DifficultyError, item.Difficulty - lower, 1e-6);
        Assert.Equal(1.959964 * item.DifficultyError, upper - item.Difficulty, 1e-6);
        Assert.Equal(2 * 2.575829 * item.DiscriminationError, wideUpper - wideLower, 1e-6);
        foreach (var level in (double[])[0, 1, double.NaN])
        {
            Assert.Throws<ArgumentOutOfRangeException>("level", () => item.GetDifficultyInterval(level));
        }
    }

    [Fact]
    public void ABadArgumentIsRefused()
    {
        Assert.Throws<ArgumentNullException>("responses", () => ItemResponseModel.Fit(null!, ItemModel.Rasch, cancellationToken: Token));
        Assert.Throws<ArgumentOutOfRangeException>("model", () => ItemResponseModel.Fit(s_ordinary, (ItemModel)2, cancellationToken: Token));
        Assert.Throws<ArgumentOutOfRangeException>("maxDegreeOfParallelism",
            () => ItemResponseModel.Fit(s_ordinary, ItemModel.Rasch, maxDegreeOfParallelism: 0, Token));
    }

    /// <summary>Makes a bank whose difficulties go from −2 to 2, with discriminations from 0.7 to 2.5.</summary>
    internal static ItemBank MakeBank(int items) => ItemBank.FromDifficulty(
        Enumerable.Range(0, items).Select(i => $"word {i}"),
        Enumerable.Range(0, items).Select(i => 0.7 + 1.8 * (i * 7 % 19) / 18),
        Enumerable.Range(0, items).Select(i => -2 + 4.0 * i / (items - 1)));

    private static ItemFit Fit(ItemResponses responses, ItemModel model) =>
        ItemResponseModel.Fit(responses, model, maxDegreeOfParallelism: 4, Token).GetFitOrThrow();

    private static (double, double, double, double) GetValues(FittedItem item) =>
        (item.Discrimination, item.Difficulty, item.DiscriminationError, item.DifficultyError);

    private static void AssertSame(ItemFit expected, ItemFit actual)
    {
        const double Tolerance = 1e-6;
        Assert.Equal(expected.Items.Count, actual.Items.Count);
        Assert.Equal(expected.LogLikelihood, actual.LogLikelihood, Tolerance);
        Assert.All(expected.Items, (item, i) =>
        {
            Assert.Equal(item.Name, actual.Items[i].Name);
            Assert.Equal(item.Discrimination, actual.Items[i].Discrimination, Tolerance);
            Assert.Equal(item.Difficulty, actual.Items[i].Difficulty, Tolerance);
            Assert.Equal(item.DiscriminationError, actual.Items[i].DiscriminationError, Tolerance);
            Assert.Equal(item.DifficultyError, actual.Items[i].DifficultyError, Tolerance);
        });
    }
}
