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

    [Fact]
    public void OneSteepReversedItemDoesNotOutvoteTheOthers()
    {
        // The first three items agree. The fourth points the other way, and its slope is larger than theirs together.
        int[] people = [3, 16, 4, 7, 4, 7, 7, 4, 4, 7, 7, 4, 7, 4, 16, 3];
        var answers = ReadPatterns(people).ToResponses();
        var three = new AnswerRows().Add(answers, (_, item) => item < 3).ToResponses();

        var fit = Fit(answers, ItemModel.TwoParameter);

        var item = Assert.Single(fit.Unresolved);
        Assert.Equal(("item 3", UnresolvedReason.NoPositiveDiscrimination), (item.Name, item.Reason));
        AssertSame(Fit(three, ItemModel.TwoParameter), fit);
    }

    [Theory]
    [InlineData(23)]
    [InlineData(36)]
    public void ManyWeakItemsDoNotOutvoteAFewGoodOnes(ulong seed)
    {
        // Chance gives most of the four weak items a small slope of the wrong sign. If each item had one vote, the fit would
        // turn the scale round and set the good items aside.
        var bank = ItemBank.FromDifficulty(["a", "b", "c", "weak 1", "weak 2", "weak 3", "weak 4"],
            [1.5, 1.5, 1.5, 0.001, 0.001, 0.001, 0.001], [-1, 0, 1, 0, 0, 0, 0]);

        var fit = Fit(bank.Simulate(people: 500, seed, cancellationToken: Token), ItemModel.TwoParameter);

        Assert.Equal(["a", "b", "c"], fit.Items.Where(item => item.Discrimination > 0.5).Select(item => item.Name));
    }

    [Theory]
    [InlineData(4)]
    [InlineData(32)]
    public void EachLinkedSetChoosesItsOwnDirection(ulong seed)
    {
        // Three of the six items point the other way. Which three the fit keeps must not depend on a set that nobody links.
        var bank = ItemBank.FromDifficulty(["a", "b", "c", "d", "e", "f"], [1, 1.5, 2, 1, 1.5, 2], [-0.5, 0, 0.5, -0.5, 0, 0.5]);
        var simulated = bank.Simulate(people: 300, seed, cancellationToken: Token);
        var other = ItemBank.FromDifficulty(["x", "y", "z", "w"], [1, 1.5, 2, 1.5], [-0.5, 0, 0.5, 0])
            .Simulate(people: 500, seed: 1, cancellationToken: Token);
        var rows = new AnswerRows();
        for (var person = 0; person < simulated.People.Count; person++)
        {
            var (items, answers) = simulated.GetAnswers(person);
            for (var i = 0; i < items.Length; i++)
            {
                rows.Add($"other {person}", simulated.Items[items.Span[i]], answers.Span[i] == items.Span[i] < 3 ? 0 : 1);
            }
        }

        var alone = Fit(rows.ToResponses(), ItemModel.TwoParameter);
        var both = Fit(rows.Add(other).ToResponses(), ItemModel.TwoParameter);

        Assert.Equal(3, alone.Items.Count);
        Assert.Equal([.. alone.Items.Select(item => item.Name), "x", "y", "z", "w"], both.Items.Select(item => item.Name));
        Assert.All(alone.Items, (item, i) => Assert.Equal(item.Discrimination, both.Items[i].Discrimination, 1e-6));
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

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    public void ManySetsThatTheAnswersCannotSettleAreSetAside(int size)
    {
        // Ten sets of items, each with people of its own. A set of three is a chain, in which nobody answers both ends. Then
        // the answers settle three shares of yes and two links, but there are six values. Any mix of the ten flat directions
        // is flat too, and an earlier version found that no item had enough of the mix to blame.
        int[] people = [138, 19, 16, 7, 52, 15, 28, 16, 141, 28, 47, 29, 149, 58, 127, 130];
        var rows = ReadPatterns(people);
        var without = Fit(rows.ToResponses(), ItemModel.TwoParameter);
        for (var set = 0; set < 10; set++)
        {
            for (var person = 0; person < 100 * size; person++)
            {
                var yes = person % 2;
                rows.Add($"other {set} {person}", size == 3 && person >= 150 ? $"end {set}" : $"start {set}", yes);
                if (size > 1)
                {
                    rows.Add($"other {set} {person}", $"middle {set}", person % 5 < 3 ? yes : 1 - yes);
                }
            }
        }

        var fit = Fit(rows.ToResponses(), ItemModel.TwoParameter);

        Assert.Equal(10 * size, fit.Unresolved.Count);
        Assert.All(fit.Unresolved, item => Assert.Equal(UnresolvedReason.FlatLikelihood, item.Reason));
        AssertSame(without, fit);
    }

    [Fact]
    public void ItemsInPairsGiveNoFitAndAreNamed()
    {
        var rows = new AnswerRows();
        for (var person = 0; person < 400; person++)
        {
            var pair = person % 2;
            rows.Add($"{person}", $"a{pair}", person / 2 % 2).Add($"{person}", $"b{pair}", person % 5 < 3 ? person / 2 % 2 : 1 - person / 2 % 2);
        }

        var failure = Assert.IsType<ItemFitResult.Failure>(
            ItemResponseModel.Fit(rows.ToResponses(), ItemModel.TwoParameter, cancellationToken: Token));

        Assert.Equal(ItemFitError.TooFewItems, failure.Error);
        Assert.Equal(["a0", "b0", "a1", "b1"], failure.Unresolved.Select(item => item.Name));
    }

    [Fact]
    public void MoreItemsThanTheSquareMatrixCanHoldIsAnError()
    {
        // Each item has five yes answers and five no answers, so the first check keeps all of them.
        const int Many = 23_171;
        var rows = new AnswerRows();
        for (var person = 0; person < Many; person++)
        {
            for (var i = 0; i < 10; i++)
            {
                rows.Add($"{person}", $"{(person + i) % Many}", i % 2);
            }
        }

        var responses = rows.ToResponses();
        var thrown = Assert.Throws<ArgumentException>(
            "responses", () => ItemResponseModel.Fit(responses, ItemModel.TwoParameter, cancellationToken: Token));

        Assert.StartsWith("The fit would have 23171 items. This model can be fitted to at most 23170.", thrown.Message, StringComparison.Ordinal);
        Assert.Equal((46_339, 23_170),
            (ItemResponseModel.GetMostItems(ItemModel.Rasch), ItemResponseModel.GetMostItems(ItemModel.TwoParameter)));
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
        Assert.Contains(
            "No person links the 2 sets of items. The fit assumes that the people who answered each set have the same mean and spread of ability.",
            fit.ToString(), StringComparison.Ordinal);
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
    [InlineData(1)]
    [InlineData(4)]
    public void AFitThatIsRunningCanBeCanceled(int threads)
    {
        var responses = MakeBank(10).Simulate(500, seed: 5, cancellationToken: Token);
        using var source = new CancellationTokenSource();
        var rounds = 0;
        var settings = ItemFitSettings.Default with
        {
            RoundFinished = () =>
            {
                rounds++;
                source.Cancel();
            },
        };

        var thrown = Assert.ThrowsAny<OperationCanceledException>(() => ItemResponseModel.FitWith(settings, responses,
            ItemModel.TwoParameter, groups: null, AbilityShape.Normal, threads, source.Token));

        Assert.Equal(source.Token, thrown.CancellationToken);
        Assert.Equal(1, rounds);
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

    [Fact]
    public void ArrangingTheAnswersCanBeCanceled()
    {
        using var canceled = new CancellationTokenSource();
        canceled.Cancel();

        var thrown = Assert.Throws<OperationCanceledException>(() => FitData.Create(s_ordinary, [0, 1, 2], canceled.Token));

        Assert.Equal(canceled.Token, thrown.CancellationToken);
    }

    /// <summary>Reads the number of people with each pattern of answers to four items, from 0000 to 1111.</summary>
    private static AnswerRows ReadPatterns(int[] people) =>
        AnswerRows.Read(people.SelectMany((count, pattern) => Enumerable.Repeat($"{pattern:b4}", count)));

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
