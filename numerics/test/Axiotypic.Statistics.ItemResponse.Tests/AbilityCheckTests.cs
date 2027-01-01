// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Text.Json;
using Axiotypic.Content;
using Axiotypic.DataFrames;
using Axiotypic.Numerics;
using Axiotypic.Statistics.Distributions;

namespace Axiotypic.Statistics.ItemResponse;

public sealed class AbilityCheckTests
{
    private const double SciPyTolerance = 1e-7;

    // The library finds the variances from 16,384 draws, which gives them a standard error of about 1.1%.
    private const double VarianceTolerance = 0.05;
    private const double GapTolerance = 1e-5;

    private static readonly JsonElement s_ability = ReferenceFile.Load("ability.json");

    private static readonly ItemBank s_bank = ItemFitTests.MakeBank(12);
    private static readonly AbilityPrior s_mixture = AbilityPrior.Mixture([0.3, 0.7], [1.3, -0.56], [0.45, 0.45]);
    private static readonly ItemResponses s_mixed = s_bank.WithPrior(s_mixture).Simulate(1_500, seed: 4);

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Theory]
    [InlineData("four items", ItemModel.Rasch)]
    [InlineData("four items", ItemModel.TwoParameter)]
    [InlineData("answers missing", ItemModel.Rasch)]
    [InlineData("answers missing", ItemModel.TwoParameter)]
    [InlineData("groups", ItemModel.Rasch)]
    [InlineData("groups", ItemModel.TwoParameter)]
    public void TheEvidenceMatchesSciPy(string name, ItemModel model)
    {
        var expected = CheckCases.Find(s_ability.GetProperty("cases"), name, model).GetProperty("checks").EnumerateArray().ToArray();
        var (responses, groups) = CheckCases.Read(name);
        var fit = CheckCases.Fit(name, model);

        var evidence = AbilityShapeTest.Run(FittedAnswers.Create(fit, responses, groups, workers: 1, Token), model == ItemModel.Rasch,
            workers: 1, Token);
        var checks = fit.CheckAbility(responses, groups, cancellationToken: Token);

        Assert.Equal(expected.Length, checks.TestedCount);
        Assert.Equal(fit.Groups.Select(group => group.Name), checks.Where(check => check.Group is not null).Select(check => check.Group));
        Assert.All(expected, (values, i) =>
        {
            var derivatives = ReferenceFile.Doubles(values.GetProperty("derivatives")).ToArray();
            var variances = ReferenceFile.Doubles(values.GetProperty("variances")).ToArray();
            var (first, cross, second) = evidence[i].Variance;

            Assert.Equal(derivatives[0], evidence[i].First, SciPyTolerance);
            Assert.Equal(derivatives[1], evidence[i].Second, SciPyTolerance);
            Assert.Equal(variances[0], first, VarianceTolerance * variances[0]);
            Assert.Equal(variances[1], cross, VarianceTolerance * Math.Sqrt(variances[0] * variances[2]));
            Assert.Equal(variances[2], second, VarianceTolerance * variances[2]);

            // An error of 5% in the variances moves no p-value by more than this.
            Assert.Equal(values.GetProperty("pValue").GetDouble(), checks[i].PValue, 0.02);
            Assert.Equal(values.GetProperty("people").GetInt32(), checks[i].PersonCount);
        });
    }

    [Theory]
    [InlineData(ItemModel.Rasch, "item")]
    [InlineData(ItemModel.Rasch, "question 5")]
    [InlineData(ItemModel.TwoParameter, "item")]
    [InlineData(ItemModel.TwoParameter, "question 5")]
    public void ASmallGroupBesideALargeOneGetsTheRightVariances(ItemModel model, string prefix)
    {
        // The names of the items choose the draws, so a second set of names gives other draws.
        var expected = s_ability.GetProperty("sizes").EnumerateArray()
            .Single(size => size.GetProperty("model").GetString() == (model == ItemModel.Rasch ? "rasch" : "twoParameter"));
        var slopes = ReferenceFile.Doubles(expected.GetProperty("discrimination")).ToArray();
        var places = ReferenceFile.Doubles(expected.GetProperty("difficulty")).ToArray();
        var groups = expected.GetProperty("groups").EnumerateArray()
            .Select((group, i) => new AbilityGroup($"group {i}", group.GetProperty("people").GetInt32(),
                group.GetProperty("mean").GetDouble(), group.GetProperty("deviation").GetDouble())).ToArray();
        var responses = ItemBank.FromDifficulty(slopes.Select((_, i) => $"{prefix} {i}"), slopes, places)
            .Simulate(groups.Sum(group => group.PersonCount), seed: 42, cancellationToken: Token);

        // The variances depend on the values of the fit and on who answered what, and not on the answers.
        var answers = CheckCases.Weigh(responses, model, slopes, places, groups,
            [.. groups.SelectMany((group, i) => Enumerable.Repeat(i, group.PersonCount))]);
        var evidence = AbilityShapeTest.Run(answers, model == ItemModel.Rasch, workers: 1, Token);

        Assert.All(expected.GetProperty("groups").EnumerateArray().Zip(evidence), pair =>
        {
            var variances = ReferenceFile.Doubles(pair.First.GetProperty("variances")).ToArray();
            var (first, cross, second) = pair.Second.Variance;

            Assert.Equal(variances[0], first, VarianceTolerance * variances[0]);
            Assert.Equal(variances[1], cross, VarianceTolerance * Math.Sqrt(variances[0] * variances[2]));
            Assert.Equal(variances[2], second, VarianceTolerance * variances[2]);
        });
    }

    [Theory]
    [InlineData(ItemModel.Rasch)]
    [InlineData(ItemModel.TwoParameter)]
    public void TheSizeMatchesSciPy(ItemModel model)
    {
        var expected = s_ability.GetProperty("shapes").EnumerateArray()
            .Single(shape => shape.GetProperty("model").GetString() == (model == ItemModel.Rasch ? "rasch" : "twoParameter"));
        var (responses, _) = CheckCases.Read("shape");

        var check = Assert.Single(Fit(responses, model).CheckAbility(responses, cancellationToken: Token));

        // These abilities are exponential, so almost nobody is far below the mean.
        Assert.InRange(check.PValue, 0, 1e-6);
        Assert.Equal(expected.GetProperty("gap").GetDouble(), check.Gap, GapTolerance);
        Assert.All(ReferenceFile.Doubles(expected.GetProperty("shares")),
            (share, i) => Assert.Equal(share, check.Levels[i].EstimatedShare, GapTolerance));

        // The shares of a normal curve below -1.5, and from there to -0.5, from a table.
        Assert.Equal([0.0668072, 0.2417303, 0.3829249, 0.2417303, 0.0668072],
            check.Levels.Select(level => level.AssumedShare), (one, other) => Math.Abs(one - other) < 1e-7);
        Assert.Equal((double.NegativeInfinity, -1.5), (check.Levels[0].Lower, check.Levels[0].Upper));
        Assert.Equal((1.5, double.PositiveInfinity), (check.Levels[4].Lower, check.Levels[4].Upper));
    }

    [Theory]
    [InlineData(ItemModel.Rasch)]
    [InlineData(ItemModel.TwoParameter)]
    public void OneThreadAndFourGiveTheSameChecks(ItemModel model)
    {
        // Leave out other items for each person, so that few of them answered the same ones.
        var responses = new AnswerRows().Add(s_mixed, (person, item) => (item * 5 + person) % 12 < 10 - person % 3).ToResponses();
        var fit = Fit(responses, model);

        var one = fit.CheckAbility(responses, cancellationToken: Token);
        var four = fit.CheckAbility(responses, maxDegreeOfParallelism: 4, cancellationToken: Token);

        Assert.Equal(one.Select(Describe), four.Select(Describe));
    }

    [Fact]
    public void TwoPopulationsAreFound()
    {
        // The largest distance between the cumulative curve of the two populations and a normal one. The trial that chose this size
        // allowed an error of 25%.
        var (mean, deviation) = (s_mixture.Mean, s_mixture.StandardDeviation);
        var gap = Enumerable.Range(-400, 801).Select(step => mean + deviation * step / 100.0).Max(ability => Math.Abs(
            0.3 * Below((ability - 1.3) / 0.45) + 0.7 * Below((ability + 0.56) / 0.45) - Below((ability - mean) / deviation)));

        var check = Fit(s_mixed, ItemModel.TwoParameter).CheckAbility(s_mixed, cancellationToken: Token)[0];

        // More people are far above the mean than under the normal curve, and fewer are far below it.
        Assert.InRange(check.PValue, 0, 1e-6);
        Assert.Equal(gap, check.Gap, 0.25 * gap);
        Assert.True(check.Levels[0].EstimatedShare < check.Levels[0].AssumedShare - 0.02);
        Assert.True(check.Levels[4].EstimatedShare > check.Levels[4].AssumedShare + 0.02);
        Assert.Equal(1, check.Levels.Sum(level => level.EstimatedShare), 1e-12);

        static double Below(double z) => NormalDistribution.Standard.CumulativeProbability(z);
    }

    [Fact]
    public void EachGroupHasItsOwnCheck()
    {
        // The older children come from two populations, and the younger ones from one.
        var younger = s_bank.WithPrior(AbilityPrior.Normal(-0.5, 0.8)).Simulate(1_500, seed: 5, cancellationToken: Token);
        var rows = new AnswerRows();
        var groups = new Dictionary<string, string>();
        foreach (var (name, source) in new[] { ("older", s_mixed), ("younger", younger) })
        {
            for (var person = 0; person < source.People.Count; person++)
            {
                var (items, answers) = source.GetAnswers(person);
                groups.Add($"{name} {person}", name);
                for (var i = 0; i < items.Length; i++)
                {
                    rows.Add($"{name} {person}", source.Items[items.Span[i]], answers.Span[i] ? 1 : 0);
                }
            }
        }

        var responses = rows.ToResponses();
        var fit = ItemResponseModel.Fit(responses, ItemModel.TwoParameter, groups, cancellationToken: Token).GetFitOrThrow();
        var checks = fit.CheckAbility(responses, groups, cancellationToken: Token);

        Assert.Equal(["older", "younger"], checks.Select(check => check.Group));
        Assert.InRange(checks["older"].PValue, 0, 1e-6);
        Assert.InRange(checks["younger"].PValue, 0.01, 1);

        // The size of a group is that of a fit to its people alone.
        var alone = Fit(s_mixed, ItemModel.TwoParameter).CheckAbility(s_mixed, cancellationToken: Token)[0];
        Assert.Equal(alone.Gap, checks["older"].Gap, 1e-9);
        Assert.Equal(alone.Levels[4].EstimatedShare, checks["older"].Levels[4].EstimatedShare, 1e-9);
    }

    [Fact]
    public void TheGroupThatComesFirstDoesNotMatter()
    {
        // The first group sets the scale of ability during the check, and the others move beside it.
        var (responses, groups) = CheckCases.Read("groups");
        var people = responses.People.Count;
        var backwards = new AnswerRows();
        for (var person = people - 1; person >= 0; person--)
        {
            var (items, answers) = responses.GetAnswers(person);
            for (var i = 0; i < items.Length; i++)
            {
                backwards.Add(responses.People[person], responses.Items[items.Span[i]], answers.Span[i] ? 1 : 0);
            }
        }

        var turned = backwards.ToResponses();
        var one = Check(responses);
        var other = Check(turned);

        Assert.NotEqual(one[0].Group, other[0].Group);
        Assert.All(one, check =>
        {
            Assert.Equal(check.PValue, other[check.Group!].PValue, 1e-6);
            Assert.True(check.Gap.Equals(other[check.Group!].Gap) || Math.Abs(check.Gap - other[check.Group!].Gap) < 1e-6);
        });

        AbilityChecks Check(ItemResponses answers) =>
            ItemResponseModel.Fit(answers, ItemModel.TwoParameter, groups!, cancellationToken: Token).GetFitOrThrow()
                .CheckAbility(answers, groups, cancellationToken: Token);
    }

    [Fact]
    public void AShortTestCanHaveAPValueWithoutASize()
    {
        var (responses, _) = CheckCases.Read("four items");

        var checks = Fit(responses, ItemModel.TwoParameter).CheckAbility(responses, cancellationToken: Token);
        var check = Assert.Single(checks);

        Assert.InRange(check.PValue, 0, 1);
        Assert.Equal(double.NaN, check.Gap);
        Assert.All(check.Levels, level => Assert.Equal(double.NaN, level.EstimatedShare));
        Assert.Equal("below -1.5: 0.07 of the people under the normal curve, and the answers cannot tell", check.Levels[0].ToString());
        Assert.Contains("The answers do not settle another shape, so there is no gap.", checks.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public void TwoItemsGiveNoPValue()
    {
        // Two items have three numbers that answers can settle, and a Rasch fit uses them all.
        var responses = new AnswerRows().Add(s_mixed, (_, item) => item is 4 or 7).ToResponses();

        var checks = Fit(responses, ItemModel.Rasch).CheckAbility(responses, cancellationToken: Token);

        Assert.Equal((double.NaN, double.NaN, 0), (checks[0].PValue, checks[0].Gap, checks.TestedCount));
    }

    [Fact]
    public void AFitWithAnEstimatedShapeHasNothingToCheck()
    {
        var fit = ItemResponseModel.Fit(s_mixed, ItemModel.TwoParameter, AbilityShape.Estimated, cancellationToken: Token).GetFitOrThrow();

        var error = Assert.Throws<InvalidOperationException>(() => fit.CheckAbility(s_mixed, cancellationToken: Token));

        Assert.StartsWith("This fit estimated the shape of ability", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void OtherAnswersAreRefused()
    {
        var fit = Fit(s_mixed, ItemModel.TwoParameter);
        var fewer = new AnswerRows().Add(s_mixed, (person, item) => item > 0 || person > 0).ToResponses();
        var (grouped, groups) = CheckCases.Read("groups");
        var groupFit = ItemResponseModel.Fit(grouped, ItemModel.Rasch, groups!, cancellationToken: Token).GetFitOrThrow();

        Assert.Throws<ArgumentException>("responses", () => fit.CheckAbility(fewer, cancellationToken: Token));
        Assert.Throws<ArgumentNullException>("responses", () => fit.CheckAbility(null!, cancellationToken: Token));
        Assert.Throws<ArgumentException>("groups", () => groupFit.CheckAbility(grouped, cancellationToken: Token));
        Assert.Throws<ArgumentOutOfRangeException>("maxDegreeOfParallelism",
            () => fit.CheckAbility(s_mixed, maxDegreeOfParallelism: 0, cancellationToken: Token));
        Assert.ThrowsAny<OperationCanceledException>(
            () => fit.CheckAbility(s_mixed, cancellationToken: new CancellationToken(canceled: true)));
    }

    [Fact]
    public void ASavedFitGivesTheSameChecks()
    {
        var fit = Fit(s_mixed, ItemModel.TwoParameter);
        using var file = new MemoryStream();
        fit.Save(file);
        file.Position = 0;

        var checks = ItemFit.Load(file).CheckAbility(s_mixed, cancellationToken: Token);

        Assert.Equal(fit.CheckAbility(s_mixed, cancellationToken: Token).Select(Describe), checks.Select(Describe));
    }

    [Fact]
    public void TheTableOfGroupsShowsTheSmallestPValuesFirst()
    {
        var checks = new AbilityChecks(
        [
            new AbilityCheck("a", 90, 0.01, 0.5, []),
            new AbilityCheck("b", 80, double.NaN, double.NaN, []),
            new AbilityCheck("c", 70, 0.125, 0.001, []),
        ]);
        var frame = checks.ToDataFrame();

        Assert.Equal((3, 2), (checks.Count, checks.TestedCount));
        Assert.Equal("""
            Group  People    Gap  P-value
            -----  ------  -----  -------
            c          70  0.125    0.001
            a          90   0.01      0.5
            b          80

            2 groups have a p-value. If the model is right for all of them, about 0.1 fall below 0.05 by chance.
            A blank means that the answers cannot tell.
            """.ReplaceLineEndings(), checks.ToString().ReplaceLineEndings().TrimEnd());
        Assert.Equal(["a", "b", "c"], frame.Column<string>("group"));
        Assert.Equal([90, 80, 70], frame.Column<int>("people"));
        Assert.Equal([0.01, double.NaN, 0.125], frame.Column<double>("gap"));
        Assert.Equal([0.5, double.NaN, 0.001], frame.Column<double>("pValue"));
        Assert.Equal("c: a gap of 0.125, with a p-value of 0.001", checks["c"].ToString());
        Assert.Throws<ArgumentOutOfRangeException>(() => checks[3]);
        Assert.Throws<ArgumentException>("group", () => checks["d"]);
        Assert.DoesNotContain("b  ", TextContentWriter.Render(checks, new ContentOptions { MaxRows = 2 }), StringComparison.Ordinal);
    }

    [Fact]
    public void AFitWithoutGroupsShowsTheRangesOfAbility()
    {
        var checks = new AbilityChecks(
        [
            new AbilityCheck(null, 70, 0.125, 0.001,
            [
                new AbilityCheckLevel(double.NegativeInfinity, -1.5, 0.25, 0.13),
                new AbilityCheckLevel(-1.5, double.PositiveInfinity, 0.75, 0.87),
            ]),
        ]);

        Assert.Equal("""
            Ability     Assumed share  Estimated share
            ----------  -------------  ---------------
            below -1.5           0.25             0.13
            above -1.5           0.75             0.87

            70 people. The gap is 0.125. The p-value is 0.001.
            """.ReplaceLineEndings(), checks.ToString().ReplaceLineEndings().TrimEnd());
        Assert.Equal("everyone: a gap of 0.125, with a p-value of 0.001", checks[0].ToString());
        Assert.Equal("below -1.5: 0.25 of the people under the normal curve, and 0.13 from the answers", checks[0].Levels[0].ToString());
        Assert.Equal([""], checks.ToDataFrame().Column<string>("group"));
    }

    private static ItemFit Fit(ItemResponses responses, ItemModel model) =>
        ItemResponseModel.Fit(responses, model, cancellationToken: Token).GetFitOrThrow();

    private static (string?, int, double, double, string) Describe(AbilityCheck check) =>
        (check.Group, check.PersonCount, check.Gap, check.PValue,
            string.Join("; ", check.Levels.Select(level => FormattableString.Invariant($"{level.EstimatedShare:R}"))));
}
