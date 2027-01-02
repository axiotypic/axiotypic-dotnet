// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Globalization;
using Axiotypic.Content;
using Axiotypic.DataFrames;

namespace Axiotypic.Statistics.ItemResponse;

public sealed class ItemBankTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private static readonly string[] s_items = ["ball", "dog", "milk"];
    private static readonly double[] s_discrimination = [0.7, 1.3, 2.9];
    private static readonly double[] s_difficulty = [-1.7, 0.3, 2.1];

    private static readonly ItemBank s_bank = ItemBank.FromDifficulty(s_items, s_discrimination, s_difficulty);

    [Fact]
    public void ABankKeepsItsItemsInOrder()
    {
        Assert.Equal(s_items, s_bank.Items.Select(item => item.Name));
        Assert.Equal(s_discrimination, s_bank.Items.Select(item => item.Discrimination));
        Assert.Equal(s_difficulty, s_bank.Items.Select(item => item.Difficulty));
        Assert.Same(AbilityPrior.StandardNormal, s_bank.Prior);
    }

    [Fact]
    public void ABankCopiesItsValues()
    {
        double[] difficulty = [.. s_difficulty];
        var bank = ItemBank.FromDifficulty(s_items, s_discrimination, difficulty);

        difficulty[0] = 100;

        Assert.Equal(-1.7, bank.Items[0].Difficulty);
        Assert.False(bank.Items is BankItem[]);
    }

    [Fact]
    public void ABankWithInterceptsAndBackKeepsItsValues()
    {
        var bank = ItemBank.FromIntercept(s_items, s_bank.Items.Select(item => item.Discrimination),
            s_bank.Items.Select(item => item.Intercept));

        CompareWithBank(bank);
        Assert.Equal(0.7 * 1.7, s_bank.Items[0].Intercept, 1e-15); // An easy item has a positive intercept.
    }

    [Fact]
    public void ABankInTheNormalMetricAndBackKeepsItsValues()
    {
        var bank = ItemBank.FromNormalMetric(s_items, s_bank.Items.Select(item => item.NormalMetricDiscrimination),
            s_bank.Items.Select(item => item.Difficulty));

        CompareWithBank(bank);
        Assert.Equal(1.702, ItemBank.FromNormalMetric(["ball"], [1], [0]).Items[0].Discrimination);
    }

    [Fact]
    public void ARaschListAndBackKeepsItsValues()
    {
        const double Mean = 0.4;
        const double Deviation = 1.3;
        var bank = ItemBank.FromRasch(s_items, s_difficulty, Mean, Deviation);

        for (var i = 0; i < s_items.Length; i++)
        {
            CompareRelative(Deviation, bank.Items[i].Discrimination);
            CompareRelative(s_difficulty[i], bank.Items[i].Difficulty * bank.Items[i].Discrimination + Mean);

            // The chance of a yes on the scale of the list is the same as on the scale of the bank.
            var ability = 0.9;
            Assert.Equal(1 / (1 + Math.Exp(-(Mean + Deviation * ability - s_difficulty[i]))),
                bank.Items[i].Probability(ability), 1e-15);
        }
    }

    [Fact]
    public void ABankAtItsLimitsKeepsItsValuesInEachForm()
    {
        double[] slopes = [0.001, 0.003, 0.07, 0.7, 1.1, 1.702, 3, 49, 99.9, 100];
        foreach (var slope in slopes)
        {
            foreach (var place in (double[])[-1_000, 1_000])
            {
                var item = ItemBank.FromDifficulty(["a"], [slope], [place]).Items[0];

                var intercept = ItemBank.FromIntercept(["a"], [item.Discrimination], [item.Intercept]).Items[0];
                var normal = ItemBank.FromNormalMetric(["a"], [item.NormalMetricDiscrimination], [place]).Items[0];
                var rasch = ItemBank.FromRasch(["a"], [place * slope + 0.1], abilityMean: 0.1, slope).Items[0];

                Assert.Equal(place, intercept.Difficulty, 1e-9);
                Assert.Equal(1, normal.Discrimination / slope, 1e-15);
                Assert.Equal(place, rasch.Difficulty, 1e-9);
                Assert.All((BankItem[])[intercept, normal, rasch], other => Assert.True(
                    other.Discrimination is >= 0.001 and <= 100 && Math.Abs(other.Difficulty) <= 1_000));
            }
        }

        Assert.Throws<ArgumentOutOfRangeException>("intercept", () => ItemBank.FromIntercept(["a"], [1], [1_000.000001]));
        Assert.Throws<ArgumentOutOfRangeException>("difficulty", () => ItemBank.FromDifficulty(["a"], [1], [1_000.0000000001]));
    }

    [Fact]
    public void ThePlansRaschDifficultyMatches()
    {
        var bank = ItemBank.FromRasch(["first"], [-1.18762725], abilityMean: 0, abilityStandardDeviation: 1.34455639);

        Assert.Equal(-0.88328557, bank.Items[0].Difficulty, 1e-7);
    }

    [Fact]
    public void AnItemGivesItsChanceAndItsInformation()
    {
        var item = s_bank.Items[1];
        var chance = 1 / (1 + Math.Exp(-1.3 * (1 - 0.3)));

        Assert.Equal(chance, item.Probability(1), 1e-15);
        Assert.Equal(1.3 * 1.3 * chance * (1 - chance), item.Information(1), 1e-15);
        Assert.Equal(0.5, item.Probability(0.3));
        Assert.Equal(1.3 * 1.3 / 4, item.Information(0.3), 1e-15);
        Assert.Equal(0, item.Information(1e300));
        Assert.Equal(s_bank.Items.Sum(other => other.Information(1)), s_bank.Information(1), 1e-15);

        // Far below the item, the chance is too small for its reciprocal to be a double.
        var easy = ItemBank.FromDifficulty(["a"], [1], [0]).Items[0];
        Assert.Equal(1, easy.Probability(-710) / Math.Exp(-710), 1e-12);
        Assert.Equal((0, 1), (easy.Probability(-1e300), easy.Probability(1e300)));

        // Far above the item, the chance of a no is far smaller than the rounding of the chance of a yes.
        Assert.Equal(1.3 * 1.3 * Math.Exp(-1.3 * 60), item.Information(60.3), 1e-45);
    }

    [Fact]
    public void ASteepItemCanGiveInformationWhenItsOddsRoundToZero()
    {
        // In units of the smallest positive double, 100² exp(1074 log(2) − 746) is about 2101.51.
        var item = ItemBank.FromDifficulty(["steep"], [100], [0]).Items[0];
        Assert.Equal(2102 * double.Epsilon, item.Information(7.46));
        Assert.Equal(item.Information(7.46), item.Information(-7.46));
    }

    [Fact]
    public void AnotherPriorLeavesTheFirstBankAlone()
    {
        var prior = AbilityPrior.Normal(1, 0.5);

        var bank = s_bank.WithPrior(prior);

        Assert.Same(prior, bank.Prior);
        Assert.Same(AbilityPrior.StandardNormal, s_bank.Prior);
        Assert.Equal(s_bank.Items, bank.Items);
        Assert.True(bank.ScorePerson(["dog"], [1]).Value > s_bank.ScorePerson(["dog"], [1]).Value);
    }

    [Fact]
    public void AScoreOfATableMatchesTheScoreOfEachPerson()
    {
        // The rows of the two people are mixed, and the items appear in another order than in the bank.
        var responses = ItemResponses.Create(Series.Create(["Zoe", "Adam", "Zoe", "Adam", "Adam"]),
            Series.Create(["milk", "dog", "ball", "milk", "ball"]), Series.Create([0, 1, 1, 1, 1]));

        foreach (var method in Enum.GetValues<ScoreMethod>())
        {
            var scores = s_bank.Score(responses, method, Token);
            var zoe = s_bank.ScorePerson(["ball", "milk"], [1, 0], method);
            var adam = s_bank.ScorePerson(["ball", "dog", "milk"], [1, 1, 1], method);

            Assert.Equal(["Zoe", "Adam"], scores.People);
            Assert.Equal(method, scores.Method);
            Assert.Equal(2, scores.Count);
            Assert.Equal(zoe.Value, scores["Zoe"].Value, 1e-11);
            Assert.Equal(zoe.StandardError, scores["Zoe"].StandardError, 1e-11);
            Assert.Equal(adam.Value, scores[1].Value, 1e-11);
            Assert.Equal((2, 3), (scores[0].AnswerCount, scores["Adam"].AnswerCount));
        }
    }

    [Fact]
    public void ScoresCanBeReadAsATable()
    {
        var scores = s_bank.Score(ItemResponses.Create(Series.Create(["Zoe", "Zoe", "Adam"]),
            Series.Create(["dog", "ball", "dog"]), Series.Create([1, 0, 1])), ScoreMethod.MaximumLikelihood, Token);

        var frame = scores.ToDataFrame();

        Assert.Equal(["person", "score", "standardError", "answers"], frame.Select(column => column.Name));
        Assert.Equal(["Zoe", "Adam"], frame.Column<string>("person"));
        Assert.Equal([scores[0].Value, double.NaN], frame.Column<double>("score"));
        Assert.Equal([scores[0].StandardError, double.NaN], frame.Column<double>("standardError"));
        Assert.Equal([2, 1], frame.Column<int>("answers"));
    }

    [Fact]
    public void ScoresShowAsATable()
    {
        var scores = s_bank.Score(ItemResponses.Create(Series.Create(["Zoe", "Zoe", "Adam"]),
            Series.Create(["dog", "ball", "dog"]), Series.Create([1, 0, 1])), ScoreMethod.MaximumLikelihood, Token);

        var text = scores.ToString();

        Assert.Contains("Zoe", text, StringComparison.Ordinal);
        Assert.DoesNotContain("NaN", text, StringComparison.Ordinal);
        Assert.Contains("Score: maximum likelihood. The error treats the item values as exact.", text,
            StringComparison.Ordinal);
        Assert.Contains("A blank score means that every answer was the same", text, StringComparison.Ordinal);
    }

    [Fact]
    public void ALongTableLeavesOutTheMiddle()
    {
        var bank = ItemBank.FromDifficulty(Enumerable.Range(1, 50).Select(i => $"item {i}"),
            Enumerable.Repeat(1.0, 50), Enumerable.Repeat(0.0, 50));
        var options = new ContentOptions { MaxRows = 5 };

        var items = Assert.IsType<TableBlock>(Assert.Single(bank.ToContent(options).Blocks));
        var scores = Assert.IsType<TableBlock>(Assert.Single(
            bank.Score(bank.Simulate(people: 9, seed: 1, cancellationToken: Token), cancellationToken: Token)
                .ToContent(options).Blocks));

        Assert.Equal((5, new OmittedRows(3, 45)), (items.Rows.Length, items.OmittedRows));
        Assert.Equal((5, new OmittedRows(3, 4)), (scores.Rows.Length, scores.OmittedRows));
        Assert.Contains("item 50", TextContentWriter.Render(bank, options), StringComparison.Ordinal);
        Assert.Contains("item 25", TextContentWriter.Render(bank, new ContentOptions { MaxRows = null }),
            StringComparison.Ordinal);
    }

    [Fact]
    public void TextDoesNotDependOnTheCulture()
    {
        var before = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("de-DE");

            Assert.Equal("ball: discrimination 0.7, difficulty -1.7", s_bank.Items[0].ToString());
            Assert.Contains("The prior is a normal curve with a mean of 0.5 and a standard deviation of 1.5.",
                s_bank.WithPrior(AbilityPrior.Normal(0.5, 1.5)).ToString(), StringComparison.Ordinal);
            Assert.Matches(@"^-?\d\.\d\d with an error of \d\.\d\d$", s_bank.ScorePerson(["dog"], [1]).ToString());
        }
        finally
        {
            CultureInfo.CurrentCulture = before;
        }
    }

    [Fact]
    public void AnIntervalIsSymmetricAroundTheScore()
    {
        var score = s_bank.ScorePerson(["dog"], [1]);

        var (lower, upper) = score.GetInterval(0.95);

        Assert.Equal(score.Value - 1.959963984540054 * score.StandardError, lower, 1e-14);
        Assert.Equal(score.Value + 1.959963984540054 * score.StandardError, upper, 1e-14);
        foreach (var level in (double[])[0, 1, -0.1, 1.1, double.NaN])
        {
            Assert.Throws<ArgumentOutOfRangeException>("level", () => score.GetInterval(level));
        }
    }

    [Fact]
    public void ABankRejectsItemsThatDoNotFitTogether()
    {
        Assert.Throws<ArgumentException>("items", () => ItemBank.FromDifficulty([], [], []));
        Assert.Throws<ArgumentException>("items", () => ItemBank.FromRasch([], [], 0, 1));
        Assert.Throws<ArgumentException>("items", () => ItemBank.FromDifficulty(["a", "a"], [1, 1], [0, 0]));
        Assert.Throws<ArgumentException>("items", () => ItemBank.FromDifficulty(["a", ""], [1, 1], [0, 0]));
        Assert.Throws<ArgumentException>("items", () => ItemBank.FromDifficulty(["a", null!], [1, 1], [0, 0]));
        Assert.Throws<ArgumentException>("discrimination", () => ItemBank.FromDifficulty(["a"], [1, 1], [0]));
        Assert.Throws<ArgumentException>("difficulty", () => ItemBank.FromDifficulty(["a"], [1], []));
        Assert.Throws<ArgumentException>("slope", () => ItemBank.FromIntercept(["a"], [], [0]));
        Assert.Throws<ArgumentException>("intercept", () => ItemBank.FromIntercept(["a"], [1], []));
        Assert.Throws<ArgumentException>("discrimination", () => ItemBank.FromNormalMetric(["a"], [], [0]));
        Assert.Throws<ArgumentException>("difficulty", () => ItemBank.FromNormalMetric(["a"], [1], []));
        Assert.Throws<ArgumentException>("difficulty", () => ItemBank.FromRasch(["a"], [], 0, 1));
    }

    [Fact]
    public void ABankRejectsNull()
    {
        Assert.Throws<ArgumentNullException>("items", () => ItemBank.FromDifficulty(null!, [1], [0]));
        Assert.Throws<ArgumentNullException>("discrimination", () => ItemBank.FromDifficulty(["a"], null!, [0]));
        Assert.Throws<ArgumentNullException>("difficulty", () => ItemBank.FromDifficulty(["a"], [1], null!));
        Assert.Throws<ArgumentNullException>("slope", () => ItemBank.FromIntercept(["a"], null!, [0]));
        Assert.Throws<ArgumentNullException>("intercept", () => ItemBank.FromIntercept(["a"], [1], null!));
        Assert.Throws<ArgumentNullException>("items", () => ItemBank.FromRasch(null!, [0], 0, 1));
        Assert.Throws<ArgumentNullException>("difficulty", () => ItemBank.FromRasch(["a"], null!, 0, 1));
        Assert.Throws<ArgumentNullException>("prior", () => s_bank.WithPrior(null!));
        Assert.Throws<ArgumentNullException>("responses", () => s_bank.Score(null!, cancellationToken: Token));
        Assert.Throws<ArgumentNullException>("items", () => s_bank.ScorePerson(null!, []));
        Assert.Throws<ArgumentNullException>("answers", () => s_bank.ScorePerson([], null!));
        Assert.Throws<ArgumentNullException>("options", () => s_bank.ToContent(null!));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(0.000999)]
    [InlineData(100.001)]
    [InlineData(double.NaN)]
    [InlineData(double.PositiveInfinity)]
    public void ABankRejectsADiscriminationOutsideItsLimits(double value)
    {
        Assert.Throws<ArgumentOutOfRangeException>("discrimination", () => ItemBank.FromDifficulty(["a"], [value], [0]));
        Assert.Throws<ArgumentOutOfRangeException>("slope", () => ItemBank.FromIntercept(["a"], [value], [0]));
        Assert.Throws<ArgumentOutOfRangeException>("discrimination",
            () => ItemBank.FromNormalMetric(["a"], [value / 1.702], [0]));
        Assert.Throws<ArgumentOutOfRangeException>("abilityStandardDeviation", () => ItemBank.FromRasch(["a"], [0], 0, value));
    }

    [Fact]
    public void ANegativeDiscriminationNamesTheLikelyMistake()
    {
        var error = Assert.Throws<ArgumentOutOfRangeException>("discrimination",
            () => ItemBank.FromDifficulty(["ball", "dog"], [1, -1.2], [0, 0]));

        Assert.StartsWith("The discrimination of dog is negative. Its answers may be coded the wrong way round.", error.Message,
            StringComparison.Ordinal);
        Assert.Equal(-1.2, error.ActualValue);
    }

    [Theory]
    [InlineData(-1_000.001)]
    [InlineData(1_000.001)]
    [InlineData(double.NaN)]
    [InlineData(double.NegativeInfinity)]
    public void ABankRejectsADifficultyOutsideItsLimits(double value)
    {
        Assert.Throws<ArgumentOutOfRangeException>("difficulty", () => ItemBank.FromDifficulty(["a"], [1], [value]));
        Assert.Throws<ArgumentOutOfRangeException>("intercept", () => ItemBank.FromIntercept(["a"], [0.5], [value / 2]));
        Assert.Throws<ArgumentOutOfRangeException>("difficulty", () => ItemBank.FromNormalMetric(["a"], [1], [value]));
        Assert.Throws<ArgumentOutOfRangeException>("difficulty", () => ItemBank.FromRasch(["a"], [value * 2], 0, 2));
    }

    [Theory]
    [InlineData(double.NaN)]
    [InlineData(double.PositiveInfinity)]
    public void AnAbilityMustBeFinite(double value)
    {
        Assert.Throws<ArgumentOutOfRangeException>("abilityMean", () => ItemBank.FromRasch(["a"], [0], value, 1));
        Assert.Throws<ArgumentOutOfRangeException>("ability", () => s_bank.Information(value));
        Assert.Throws<ArgumentOutOfRangeException>("ability", () => s_bank.Items[0].Information(value));
        Assert.Throws<ArgumentOutOfRangeException>("ability", () => s_bank.Items[0].Probability(value));
    }

    [Fact]
    public void AScoreRejectsAnswersThatDoNotFitTheBank()
    {
        var unknown = ItemResponses.Create(Series.Create(["Zoe"]), Series.Create(["cat"]), Series.Create([1]));

        var error = Assert.Throws<ArgumentException>("responses", () => s_bank.Score(unknown, cancellationToken: Token));

        Assert.StartsWith("The item cat is not in the bank.", error.Message, StringComparison.Ordinal);
        Assert.Throws<ArgumentException>("items", () => s_bank.ScorePerson(["cat"], [1]));
        Assert.Throws<ArgumentException>("items", () => s_bank.ScorePerson(["Dog"], [1]));
        Assert.Throws<ArgumentException>("items", () => s_bank.ScorePerson([null!], [1]));
        Assert.Throws<ArgumentException>("items", () => s_bank.ScorePerson(["dog", "dog"], [1, 1]));
        Assert.Throws<ArgumentException>("answers", () => s_bank.ScorePerson(["dog"], [2]));
        Assert.Throws<ArgumentException>("answers", () => s_bank.ScorePerson(["dog"], [1, 0]));
        Assert.Throws<ArgumentOutOfRangeException>("method", () => s_bank.ScorePerson(["dog"], [1], (ScoreMethod)4));
        Assert.Throws<ArgumentOutOfRangeException>("method", () => s_bank.Score(unknown, (ScoreMethod)(-1), Token));
    }

    [Fact]
    public void AScoreCannotBeReadForSomeoneElse()
    {
        var scores = s_bank.Score(s_bank.Simulate(people: 2, seed: 1, cancellationToken: Token), cancellationToken: Token);

        Assert.Throws<ArgumentException>("person", () => scores["person 3"]);
        Assert.Throws<ArgumentNullException>("person", () => scores[null!]);
        Assert.Throws<ArgumentOutOfRangeException>("index", () => scores[2]);
        Assert.Throws<ArgumentOutOfRangeException>("index", () => scores[-1]);
        Assert.Throws<ArgumentNullException>("options", () => scores.ToContent(null!));
    }

    private static void CompareWithBank(ItemBank bank)
    {
        for (var i = 0; i < s_items.Length; i++)
        {
            Assert.Equal(s_items[i], bank.Items[i].Name);
            CompareRelative(s_discrimination[i], bank.Items[i].Discrimination);
            CompareRelative(s_difficulty[i], bank.Items[i].Difficulty);
        }
    }

    private static void CompareRelative(double expected, double actual) =>
        Assert.Equal(expected, actual, 1e-12 * Math.Abs(expected));
}
