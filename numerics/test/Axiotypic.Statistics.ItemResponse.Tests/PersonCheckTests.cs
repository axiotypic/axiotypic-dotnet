// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Globalization;
using System.Text.Json;
using Axiotypic.Content;
using Axiotypic.DataFrames;
using Axiotypic.Numerics;

namespace Axiotypic.Statistics.ItemResponse;

public sealed class PersonCheckTests
{
    private const double SciPyTolerance = 1e-7;

    // A share of the p-value. It is the smaller limit for a p-value below 0.1.
    private const double RelativeTolerance = 1e-6;

    // Above this number of different items, a formula takes the place of a count.
    private const int MostCounted = 16;

    private static readonly JsonElement s_people = ReferenceFile.Load("people.json");

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    public static TheoryData<string, string> Cases => new()
    {
        { "rasch", "normal" }, { "rasch", "mixture" }, { "twoParameter", "normal" }, { "twoParameter", "mixture" },
    };

    [Theory]
    [MemberData(nameof(Cases))]
    public void TheChecksMatchSciPy(string model, string prior)
    {
        var (checks, expected) = CheckReference(model, prior);

        Assert.All(expected, (person, i) =>
        {
            Assert.Equal(person.GetProperty("name").GetString(), checks[i].Name);
            Assert.Equal(person.GetProperty("agreement") is { ValueKind: JsonValueKind.Number } size ? size.GetDouble() : double.NaN,
                checks[i].Agreement, SciPyTolerance);
            if (checks[i].AnswerCount > MostCounted)
            {
                var pValue = person.GetProperty("pValue").GetDouble();
                Assert.Equal(pValue, checks[i].PValue, Math.Min(SciPyTolerance, RelativeTolerance * pValue));
            }
        });
    }

    [Theory]
    [MemberData(nameof(Cases))]
    public void TheChecksAreCloseToTheExactChance(string model, string prior)
    {
        // The exact chance comes from every pattern of answers and 8,001 abilities. The library counts the patterns of a short test,
        // at fewer abilities. For a long test it uses a formula. If all the answers are the same, those answers alone have a large
        // chance, and the formula counts about half of it.
        var (checks, expected) = CheckReference(model, prior);

        Assert.Contains(checks, check => check.AnswerCount <= MostCounted);
        Assert.Contains(checks, check => check.AnswerCount > MostCounted);
        Assert.All(expected, (person, i) =>
        {
            var exact = person.GetProperty("exactPValue").GetDouble();
            var (lower, upper) = checks[i].AnswerCount <= MostCounted ? (0.98, 1.02)
                : (double.IsNaN(checks[i].Agreement) ? 0.7 : 0.85, 1.05);
            Assert.InRange(checks[i].PValue / exact, lower, upper);
        });
    }

    [Theory]
    [InlineData("1 1 1 1", "-0.7 -0.7 0.7 0.7")]
    [InlineData("1 1 1 1", "-1 0 0 1")]
    [InlineData("1.3 0.8 1.3 1.3 2.1 1.3 0.8", "0.5 -1.2 0.5 0.5 0.1 -2 -1.2")]
    [InlineData("0.6 1.9 1.2 0.8 1.4 2.2 1 1.7", "-1.6 -1.1 -0.4 0 0.3 0.9 1.4 2")]
    public void TheChanceAtAnAbilityComesFromEveryPattern(string discriminations, string difficulties)
    {
        var (slopes, places) = (ReadNumbers(discriminations), ReadNumbers(difficulties));

        // Work out the definition step by step: the sum of each pattern, and the chance of those that are no larger.
        foreach (var ability in (double[])[-1.3, 0, 0.37, 2])
        {
            var chances = places.Select((place, i) => 1 / (1 + Math.Exp(slopes[i] * (place - ability)))).ToArray();
            var shares = chances.Select((chance, i) => slopes[i] * slopes[i] * chance * (1 - chance)).ToArray();
            var center = places.Zip(shares, (place, share) => place * share).Sum() / shares.Sum();
            var patterns = Enumerable.Range(0, 1 << places.Length).Select(pattern =>
            {
                var (sum, chance) = (0.0, 1.0);
                for (var i = 0; i < places.Length; i++)
                {
                    var isYes = (pattern >> i & 1) == 1;
                    sum += isYes ? slopes[i] * (center - places[i]) : 0;
                    chance *= isYes ? chances[i] : 1 - chances[i];
                }

                return (Sum: sum, Chance: chance);
            }).ToArray();

            Assert.All(patterns, (found, pattern) =>
            {
                var test = MakeTest(slopes, places, [.. places.Select((_, i) => (pattern >> i & 1) == 1)]);
                Assert.True(test.Prepare());
                Assert.Equal(patterns.Where(other => other.Sum <= found.Sum + 1e-9).Sum(other => other.Chance),
                    test.GetPValueAt(ability), 1e-12);
            });
        }
    }

    [Theory]
    [InlineData("-0.7 -0.7 0.7 0.7")]
    [InlineData("-1 0 0 1")]
    [InlineData("-1.3 -0.2 -1.3 -0.2")]
    [InlineData("0.7 0.7 -0.1 0.7")]
    public void IdenticalItemsGiveNoExtraFalseAlarms(string difficulties)
    {
        var places = ReadNumbers(difficulties);

        // Check every pattern, and weigh each by its chance under the model and the prior. Without an allowance for patterns with the
        // same sum, these sets of items flag from 7% to 10% of the people.
        var bank = MakeBank([.. places.Select(_ => 1.0)], places);
        string[] patterns = [.. Enumerable.Range(0, 1 << places.Length).Select(pattern => pattern.ToString("B4", null))];
        var checks = bank.CheckPeople(AnswerRows.Read(patterns).ToResponses(), cancellationToken: Token);

        var (flagged, total) = (0.0, 0.0);
        for (var ability = -8.0; ability < 8; ability += 0.01)
        {
            var weight = Math.Exp(-ability * ability / 2);
            total += weight;
            flagged += weight * patterns.Where((_, i) => checks[i].PValue < 0.05).Sum(pattern => bank.Items
                .Select((item, i) => pattern[i] == '1' ? item.Probability(ability) : 1 - item.Probability(ability))
                .Aggregate(1.0, (product, chance) => product * chance));
        }

        Assert.InRange(flagged / total, 0, 0.055);
    }

    [Theory]
    [InlineData(4)]
    [InlineData(9)]
    [InlineData(25)]
    public void TheOrderOfTheRowsDoesNotMatter(int count)
    {
        // The places balance around 0, so rounding alone could decide the sign of some weights. Turn the rows round, and also move the
        // middle ones. The answers stay with their items.
        double[] places = [.. count == 4 ? [-1, 0, 0, 1] : Enumerable.Range(0, count).Select(i => -2 + 4.0 * i / (count - 1))];
        var bank = MakeBank([.. places.Select(_ => 1.0)], places);
        int[][] orders =
        [
            [.. Enumerable.Range(0, count)], [.. Enumerable.Range(0, count).Reverse()],
            [.. Enumerable.Range(0, count).OrderBy(i => i * 7 % 5)], [.. Enumerable.Range(0, count).OrderBy(i => Math.Abs(i - count / 2))],
        ];

        var results = orders.Select(order =>
        {
            var rows = new AnswerRows();
            foreach (var item in order)
            {
                rows.Add("reversed", $"item {item}", item >= count / 2 ? 1 : 0).Add("usual", $"item {item}", item <= count / 2 ? 1 : 0);
            }

            var checks = bank.CheckPeople(rows.ToResponses(), cancellationToken: Token);
            return (checks["reversed"].PValue, checks["reversed"].Agreement, checks["usual"].PValue, checks["usual"].Agreement);
        }).ToArray();

        Assert.All(results, result => Assert.Equal(results[0], result));
        Assert.InRange(results[0].Item1, 0, 0.05);
    }

    [Theory]
    [InlineData(4)]
    [InlineData(25)]
    public void RoundingOfTheAbilityDoesNotChangeTheChance(int count)
    {
        // At 0 the places balance, so the weight of the middle items is 0. Next to it, rounding alone would give it a sign.
        double[] places = [.. count == 4 ? [-1, 0, 0, 1] : Enumerable.Range(0, count).Select(i => -2 + 4.0 * i / (count - 1))];
        var test = MakeTest([.. places.Select(_ => 1.0)], places, [.. places.Select((_, i) => i >= count / 2)]);
        test.Prepare();

        var chance = test.GetPValueAt(0);
        Assert.All((double[])[1e-16, -1e-16, 1e-15, -1e-15, 1e-13, -1e-13],
            ability => Assert.Equal(chance, test.GetPValueAt(ability), 1e-9 * chance));
    }

    [Theory]
    [InlineData(100, 2.5)]
    [InlineData(100, 2)]
    [InlineData(30, 3)]
    [InlineData(100, 500)]
    public void TwoSteepItemsThatAreReversedHaveAlmostNoChance(double slope, double place)
    {
        // At an ability θ the chance of these answers is at most e^(−a(θ + d)) · e^(−a(d − θ)), which is e^(−2ad) wherever θ is.
        var check = Assert.Single(MakeBank([slope, slope], [-place, place])
            .CheckPeople(AnswerRows.Read(["01"]).ToResponses(), cancellationToken: Token));

        Assert.InRange(check.PValue, 0, Math.Exp(-2 * slope * place) * (1 + 1e-9));
    }

    [Theory]
    [InlineData(1e-3)]
    [InlineData(1e-7)]
    [InlineData(-1e-7)]
    [InlineData(-1e-3)]
    public void TheFormulaStaysBelowItsBoundWhereOneWeightIsAlmostZero(double ability)
    {
        // Every answer is the opposite of what the items ask for. The weight of the middle item is about 0, and its sign depends on
        // the side of 0. So this pattern has the smallest sum or the smallest but one, and its chance is at most that of the others.
        // The bound of Chernoff is a little larger than that. Without it the formula gives many times too much.
        const int Count = 25;
        double[] places = [.. Enumerable.Range(0, Count).Select(i => -2 + 4.0 * i / (Count - 1))];
        bool[] answers = [.. places.Select(place => place >= 0)];
        var test = MakeTest([.. places.Select(_ => 1.0)], places, answers);
        Assert.False(test.Prepare());

        var others = places.Zip(answers).Where(item => item.First != 0)
            .Aggregate(1.0, (product, item) => product / (1 + Math.Exp((item.Second ? 1 : -1) * (item.First - ability))));
        Assert.InRange(test.GetPValueAt(ability), 0, 1.1 * others);
    }

    [Fact]
    public void AnswersThatCannotTellHaveNoPValue()
    {
        // The second and third items have the same difficulty, apart from rounding.
        var bank = ItemBank.FromIntercept(["a", "b", "c"], slope: [1, 0.7, 1.1], intercept: [1, -0.49, -0.77]);
        var checks = bank.CheckPeople(new AnswerRows()
            .Add("one item", "a", 1)
            .Add("one difficulty", "b", 1).Add("one difficulty", "c", 0)
            .Add("two items", "a", 0).Add("two items", "b", 1)
            .Add("all the same", "a", 1).Add("all the same", "b", 1).ToResponses(), cancellationToken: Token);

        Assert.Equal(4, checks.Count);
        Assert.Equal(2, checks.TestedCount);
        Assert.Equal((double.NaN, double.NaN), (checks["one item"].PValue, checks["one item"].Agreement));
        Assert.Equal((double.NaN, double.NaN), (checks["one difficulty"].PValue, checks["one difficulty"].Agreement));
        Assert.InRange(checks["two items"].PValue, 0, 0.5);
        Assert.InRange(checks["two items"].Agreement, double.NegativeInfinity, 0);
        Assert.InRange(checks["all the same"].PValue, 0.05, 1);
        Assert.Equal(double.NaN, checks["all the same"].Agreement);
    }

    [Fact]
    public void TwoItemsGiveTheChanceOfThoseAnswers()
    {
        // With two items, only one pair of answers follows the items less than any other. Its chance at an ability is the p-value
        // there. A narrow prior leaves almost only that ability.
        var bank = ItemBank.FromDifficulty(["easy", "hard"], [1.5, 0.8], [-1, 1]).WithPrior(AbilityPrior.Normal(0.3, 0.01));
        var check = bank.CheckPeople(new AnswerRows().Add("Ann", "easy", 0).Add("Ann", "hard", 1).ToResponses(),
            cancellationToken: Token)["Ann"];

        var chance = (1 - bank.Items[0].Probability(0.3)) * bank.Items[1].Probability(0.3);
        Assert.Equal(chance, check.PValue, 0.001 * chance);
    }

    [Fact]
    public void ThePValueIsAtLeastTheChanceOfTheseAnswers()
    {
        // Under this prior most people are far above or far below the items, and give the same answer to all of them.
        double[] places = [.. Enumerable.Range(0, 18).Select(i => -2 + 4.0 * i / 17)];
        var bank = MakeBank([.. places.Select(_ => 1.3)], places).WithPrior(AbilityPrior.Normal(0, 10));
        var check = Assert.Single(bank.CheckPeople(AnswerRows.Read([new string('1', 18)]).ToResponses(), cancellationToken: Token));

        // Average the chance over the posterior with small equal steps. The chance is the likelihood.
        var (total, average) = (0.0, 0.0);
        for (var ability = -20.0; ability < 100; ability += 0.01)
        {
            var chance = bank.Items.Aggregate(1.0, (product, item) => product * item.Probability(ability));
            var weight = Math.Exp(-ability * ability / 200) * chance;
            total += weight;
            average += weight * chance;
        }

        // The formula alone gives less than half of this.
        Assert.Equal(average / total, check.PValue, 1e-6);
        Assert.InRange(check.PValue, 0.9, 1);
    }

    [Fact]
    public void ThePValueHasNoStepWhereTheSumIsZero()
    {
        // The formula is 0 over 0 at the ability where the sum of the test is 0, so the code takes a limit there.
        double[] places = [-2, -1.9, -1.8, -1.7, -1.6, -1.5, -1.4, -1.3, -1.2, -1.1, -1, -0.9, -0.8, -0.7, -0.6, 0, 1.5, 2.5];
        bool[] answers = [.. places.Select((place, i) => place < 0 && i % 5 != 2)];
        var test = MakeTest([.. places.Select(_ => 1.0)], places, answers);
        Assert.False(test.Prepare());

        var (lower, upper) = (-1.0, 3.0);
        Assert.True(GetSum(lower) * GetSum(upper) < 0);
        while ((lower + upper) / 2 is var middle && middle > lower && middle < upper)
        {
            (lower, upper) = GetSum(middle) * GetSum(upper) < 0 ? (middle, upper) : (lower, middle);
        }

        // Without the limit the p-value would be 0.5 there, which is far from its neighbors.
        const double Step = 0.01;
        var around = (test.GetPValueAt(lower - Step) + test.GetPValueAt(lower + Step)) / 2;
        Assert.Equal(around, test.GetPValueAt(lower), 1e-4);
        Assert.True(Math.Abs(around - 0.5) > 0.01);

        double GetSum(double ability)
        {
            var chances = places.Select(place => 1 / (1 + Math.Exp(place - ability))).ToArray();
            var weights = chances.Select(chance => chance * (1 - chance)).ToArray();
            var center = places.Zip(weights, (place, weight) => place * weight).Sum() / weights.Sum();
            return places.Select((place, i) => (center - place) * ((answers[i] ? 1 : 0) - chances[i])).Sum();
        }
    }

    [Fact]
    public void TheChangeOfDirectionMovesTheChecksTheSameWay()
    {
        // Turn the scale of ability round: a yes becomes a no, and a hard item becomes an easy one.
        double[] slopes = [0.9, 1.4, 1.1, 2, 0.7, 1.6];
        double[] places = [-1.7, -0.6, -0.2, 0.5, 1.1, 1.9];
        var responses = MakeBank(slopes, places).Simulate(200, seed: 3, cancellationToken: Token);
        var rows = responses.ToDataFrame();
        var turned = ItemResponses.Create(rows.Column<string>("person"), rows.Column<string>("item"),
            Series.Create([.. rows.Column<int>("answer").Select(answer => 1 - answer)]));

        var checks = MakeBank(slopes, places).CheckPeople(responses, cancellationToken: Token);
        var others = MakeBank(slopes, [.. places.Select(place => -place)]).CheckPeople(turned, cancellationToken: Token);

        Assert.All(checks.Zip(others), pair =>
        {
            Assert.Equal(pair.First.PValue, pair.Second.PValue, 1e-9);
            Assert.Equal(pair.First.Agreement, pair.Second.Agreement, 1e-7);
        });
    }

    [Fact]
    public void VerySteepAndVeryFarItemsGiveAProbability()
    {
        var bank = ItemBank.FromDifficulty(Enumerable.Range(0, 9).Select(i => $"item {i}"),
            [100, 0.001, 100, 30, 1, 100, 0.5, 2, 50], [-1_000, 1_000, -0.5, 0, 0.001, 0.0011, 3, 12, 1_000]);
        string[] patterns = [.. Enumerable.Range(0, 512).Select(pattern => pattern.ToString("B9", null))];

        var checks = bank.CheckPeople(AnswerRows.Read(patterns).ToResponses(), maxDegreeOfParallelism: 4, Token);

        Assert.Equal(512, checks.TestedCount);
        Assert.All(checks, check =>
        {
            Assert.InRange(check.PValue, 0, 1);
            Assert.False(double.IsInfinity(check.Agreement));
        });
    }

    [Fact]
    public void AnEstimatedShapeIsAPriorToo()
    {
        // A shape without a bend is the normal curve, so the results must agree with it. One with a bend must not.
        var bank = ItemFitTests.MakeBank(12);
        var responses = bank.Simulate(50, seed: 8, cancellationToken: Token);

        var normal = bank.CheckPeople(responses, cancellationToken: Token);
        var flat = bank.WithPrior(AbilityPrior.Bent(new BentNormal(0, 0))).CheckPeople(responses, cancellationToken: Token);
        var bent = bank.WithPrior(AbilityPrior.Bent(new BentNormal(1.5, 1))).CheckPeople(responses, cancellationToken: Token);

        Assert.All(normal.Zip(flat), pair => Assert.Equal(pair.First.PValue, pair.Second.PValue, 1e-4));
        Assert.Contains(normal.Zip(bent), pair => Math.Abs(pair.First.PValue - pair.Second.PValue) > 0.001);
    }

    [Fact]
    public void ThreadsDoNotChangeTheChecks()
    {
        var bank = ItemFitTests.MakeBank(12);
        var responses = bank.Simulate(300, seed: 5, cancellationToken: Token);

        var one = bank.CheckPeople(responses, maxDegreeOfParallelism: 1, Token);
        var four = bank.CheckPeople(responses, maxDegreeOfParallelism: 4, Token);

        Assert.Equal(one.Select(check => (check.Name, check.PValue, check.Agreement)),
            four.Select(check => (check.Name, check.PValue, check.Agreement)));
    }

    [Fact]
    public void TheTableShowsTheSmallestPValuesFirst()
    {
        var bank = ItemBank.FromDifficulty(["easy", "middle", "hard"], [1.5, 1.5, 1.5], [-2, 0, 2]);
        var checks = bank.CheckPeople(new AnswerRows()
            .Add("nothing to test", "easy", 1)
            .Add("usual", "easy", 1).Add("usual", "middle", 1).Add("usual", "hard", 0)
            .Add("reversed", "easy", 0).Add("reversed", "middle", 0).Add("reversed", "hard", 1).ToResponses(),
            cancellationToken: Token);

        var text = checks.ToString();
        Assert.True(text.IndexOf("reversed", StringComparison.Ordinal) < text.IndexOf("usual", StringComparison.Ordinal));
        Assert.True(text.IndexOf("usual", StringComparison.Ordinal) < text.IndexOf("nothing to test", StringComparison.Ordinal));
        Assert.Contains("2 people have a p-value.", text, StringComparison.Ordinal);
        Assert.Contains("A blank means that the answers cannot tell.", text, StringComparison.Ordinal);
        var short1 = TextContentWriter.Render(checks, new ContentOptions { MaxRows = 1 });
        Assert.Contains("reversed", short1, StringComparison.Ordinal);
        Assert.DoesNotContain("usual", short1, StringComparison.Ordinal);

        var frame = checks.ToDataFrame();
        Assert.Equal(["person", "answers", "agreement", "pValue"], frame.Select(column => column.Name));
        Assert.Equal(["nothing to test", "usual", "reversed"], frame.Column<string>("person"));
        Assert.Equal([1, 3, 3], frame.Column<int>("answers"));
        Assert.Equal(checks.Select(check => check.PValue), frame.Column<double>("pValue"));
        Assert.Equal(checks.Select(check => check.Agreement), frame.Column<double>("agreement"));
        Assert.StartsWith("reversed: an agreement of -", checks[2].ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public void WrongArgumentsAreRefused()
    {
        var bank = ItemFitTests.MakeBank(4);
        var responses = bank.Simulate(3, seed: 1, cancellationToken: Token);
        var checks = bank.CheckPeople(responses, cancellationToken: Token);

        Assert.Throws<ArgumentNullException>("responses", () => bank.CheckPeople(null!, cancellationToken: Token));
        Assert.Throws<ArgumentException>("responses", () => bank.CheckPeople(
            new AnswerRows().Add("Ann", "unknown", 1).ToResponses(), cancellationToken: Token));
        Assert.Throws<ArgumentOutOfRangeException>("maxDegreeOfParallelism", () => bank.CheckPeople(responses, 0, Token));
        Assert.Throws<ArgumentException>("person", () => checks["nobody"]);
        Assert.Throws<ArgumentNullException>("person", () => checks[null!]);
        Assert.Throws<ArgumentOutOfRangeException>("index", () => checks[3]);
        Assert.ThrowsAny<OperationCanceledException>(
            () => bank.CheckPeople(responses, cancellationToken: new CancellationToken(canceled: true)));
    }

    private static double[] ReadNumbers(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        return [.. text.Split(' ').Select(number => double.Parse(number, CultureInfo.InvariantCulture))];
    }

    private static ItemBank MakeBank(double[] slopes, double[] places) =>
        ItemBank.FromDifficulty(places.Select((_, i) => $"item {i}"), slopes, places);

    private static PersonPatternTest MakeTest(double[] slopes, double[] places, bool[] answers)
    {
        var test = new PersonPatternTest(places.Length, AbilityPrior.StandardNormal);
        foreach (var (item, answer) in MakeBank(slopes, places).Items.Zip(answers))
        {
            test.Likelihood.Add(item, answer);
        }

        return test;
    }

    private static (PersonChecks Checks, JsonElement[] Expected) CheckReference(string model, string prior)
    {
        var part = s_people.GetProperty("cases").EnumerateArray()
            .Single(part => part.GetProperty("model").GetString() == model && part.GetProperty("prior").GetString() == prior);
        JsonElement[] expected = [.. part.GetProperty("people").EnumerateArray()];
        var rows = new AnswerRows();
        foreach (var person in expected)
        {
            foreach (var (item, answer) in person.GetProperty("answers").GetString()!.Index().Where(entry => entry.Item != '.'))
            {
                rows.Add(person.GetProperty("name").GetString()!, $"item {item}", answer - '0');
            }
        }

        var bank = MakeBank([.. ReferenceFile.Doubles(part.GetProperty("discrimination"))],
            [.. ReferenceFile.Doubles(s_people.GetProperty("difficulty"))]);
        if (prior == "mixture")
        {
            bank = bank.WithPrior(AbilityPrior.Mixture([0.4, 0.6], [-0.9, 0.7], [0.6, 0.8]));
        }

        return (bank.CheckPeople(rows.ToResponses(), cancellationToken: Token), expected);
    }
}
