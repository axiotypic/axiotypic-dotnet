// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Statistics.ItemResponse;

public sealed class ShapeFitTests
{
    private static readonly ItemBank s_bank = ItemFitTests.MakeBank(12);

    // Most people are a little below the average, and a few are far above it.
    private static readonly ItemResponses s_skewed = s_bank.WithPrior(AbilityPrior.Bent(new BentNormal(-2, 3)))
        .Simulate(1_500, seed: 70, cancellationToken: TestContext.Current.CancellationToken);

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public void TheNormalShapeIsTheDefault()
    {
        var plain = ItemResponseModel.Fit(s_skewed, ItemModel.TwoParameter, cancellationToken: Token).GetFitOrThrow();
        var normal = Fit(s_skewed, ItemModel.TwoParameter, AbilityShape.Normal);

        Assert.Equal((AbilityShape.Normal, AbilityShape.Normal), (plain.Shape, normal.Shape));
        Assert.True(normal.HasErrors);
        Assert.Equal(plain.LogLikelihood, normal.LogLikelihood);
        Assert.Equal(plain.Items.Select(item => item.ToString()), normal.Items.Select(item => item.ToString()));
    }

    [Theory]
    [InlineData(ItemModel.Rasch)]
    [InlineData(ItemModel.TwoParameter)]
    public void TheShapeRaisesTheLikelihoodAndGoesIntoTheBank(ItemModel model)
    {
        var normal = Fit(s_skewed, model, AbilityShape.Normal);
        var fit = Fit(s_skewed, model);
        var prior = fit.Bank.Prior;

        // Twice the gain follows a chi-square distribution with two degrees of freedom if ability is normal.
        Assert.True(fit.LogLikelihood > normal.LogLikelihood + 10);
        Assert.Equal(AbilityShape.Estimated, fit.Shape);
        Assert.Equal(0, prior.Mean, 1e-12);
        Assert.Equal(1, prior.StandardDeviation, 1e-12);
        Assert.InRange(prior.Bend!.Tilt, -4, -0.5);
        Assert.InRange(prior.Bend.Split, 1.5, 5);
        Assert.Empty(fit.Groups);
    }

    [Theory]
    [InlineData(ItemModel.Rasch)]
    [InlineData(ItemModel.TwoParameter)]
    public void OneThreadAndFourGiveTheSameResult(ItemModel model)
    {
        var one = Fit(s_skewed, model);
        var four = ItemResponseModel.Fit(s_skewed, model, AbilityShape.Estimated, maxDegreeOfParallelism: 4, Token).GetFitOrThrow();

        Assert.Equal(one.LogLikelihood, four.LogLikelihood);
        Assert.Equal((one.Bank.Prior.Bend!.Tilt, one.Bank.Prior.Bend.Split), (four.Bank.Prior.Bend!.Tilt, four.Bank.Prior.Bend.Split));
        Assert.Equal(one.Items.Select(item => (item.Discrimination, item.Difficulty)),
            four.Items.Select(item => (item.Discrimination, item.Difficulty)));
    }

    [Theory]
    [InlineData(ItemModel.Rasch)]
    [InlineData(ItemModel.TwoParameter)]
    public void OppositeAnswersGiveTheOppositeShape(ItemModel model)
    {
        const double Tolerance = 1e-6;
        var rows = new AnswerRows();
        for (var person = 0; person < s_skewed.People.Count; person++)
        {
            var (items, answers) = s_skewed.GetAnswers(person);
            for (var i = 0; i < items.Length; i++)
            {
                rows.Add(s_skewed.People[person], s_skewed.Items[items.Span[i]], answers.Span[i] ? 0 : 1);
            }
        }

        var fit = Fit(s_skewed, model);
        var opposite = Fit(rows.ToResponses(), model);

        Assert.Equal(fit.LogLikelihood, opposite.LogLikelihood, Tolerance);
        Assert.Equal(fit.Bank.Prior.Bend!.Tilt, -opposite.Bank.Prior.Bend!.Tilt, Tolerance);
        Assert.Equal(fit.Bank.Prior.Bend.Split, opposite.Bank.Prior.Bend.Split, Tolerance);
        Assert.All(fit.Items.Zip(opposite.Items), pair =>
        {
            Assert.Equal(pair.First.Discrimination, pair.Second.Discrimination, Tolerance);
            Assert.Equal(pair.First.Difficulty, -pair.Second.Difficulty, Tolerance);
        });
    }

    [Theory]
    [InlineData(ItemModel.Rasch)]
    [InlineData(ItemModel.TwoParameter)]
    public void FourItemsDoNotSettleTheShape(ItemModel model)
    {
        // The table of the plan: the number of people with each pattern of answers, from 0000 to 1111.
        int[] people = [138, 19, 16, 7, 52, 15, 28, 16, 141, 28, 47, 29, 149, 58, 127, 130];
        var answers = AnswerRows.Read(people.SelectMany((count, pattern) => Enumerable.Repeat($"{pattern:b4}", count)));

        var failure = Assert.IsType<ItemFitResult.Failure>(
            ItemResponseModel.Fit(answers.ToResponses(), model, AbilityShape.Estimated, cancellationToken: Token));

        Assert.Equal((ItemFitError.UnresolvedShape, null), (failure.Error, failure.Group));
        Assert.Empty(failure.Unresolved);
        Assert.Equal(
            "There is no fit. The answers do not settle the shape of ability. Use a normal curve, or ask more items.",
            Assert.Throws<InvalidOperationException>(failure.GetFitOrThrow).Message);
    }

    [Fact]
    public void TheLimitCountsPeopleOfKnownAbility()
    {
        const int Rows = 24;
        var fit = Fit(s_skewed, ItemModel.TwoParameter);
        var data = FitData.Create(s_skewed, [.. Enumerable.Range(0, 12)], TestContext.Current.CancellationToken);
        var shape = fit.Bank.Prior.Bend!;
        var curves = new BentCurve(shape);
        double[] slopes = [.. fit.Items.Select(item => item.Discrimination / shape.Deviation)];
        var values = new ItemValues(slopes,
            [.. fit.Items.Select((item, i) => -item.Discrimination * item.Difficulty - shape.Mean * slopes[i])]);
        var likelihood = new MarginalLikelihood(data, 60, curves.Range, 1);
        likelihood.Evaluate(values, curves, Token);
        likelihood.CountAnswers(Token);
        var information = ObservedInformation.Create(data, likelihood, values, curves,
            ItemUpdate.AddAll(data, likelihood, values, 1, Token), curves.AddAll(data, likelihood), isShared: false, 1, Token);

        var count = curves.CountPeopleBehind(information.Factor(0)!, Rows);

        // Take the items out of the matrix one row at a time. What is left says how much the answers hold about the shape.
        var matrix = information.Matrix.ToArray();
        const int Size = Rows + 2;
        for (var pivot = 0; pivot < Rows; pivot++)
        {
            for (var row = pivot + 1; row < Size; row++)
            {
                var factor = matrix[row * Size + pivot] / matrix[pivot * Size + pivot];
                for (var column = pivot; column < Size; column++)
                {
                    matrix[row * Size + column] -= factor * matrix[pivot * Size + column];
                }
            }
        }

        var (first, cross, second) = shape.Information;
        var least = Enumerable.Range(0, 100_000).Min(step =>
        {
            var (y, x) = Math.SinCos(Math.PI * step / 100_000);
            var answers = x * x * matrix[Rows * Size + Rows] + 2 * x * y * matrix[Rows * Size + Rows + 1] +
                y * y * matrix[(Rows + 1) * Size + Rows + 1];
            return answers / (x * x * first + 2 * x * y * cross + y * y * second);
        });
        Assert.Equal(1, count / least, 1e-6);
        Assert.InRange(count, 5, 1_500);
    }

    [Fact]
    public void ItemsWithoutAPlaceAreSetAsideFirst()
    {
        var rows = new AnswerRows().Add(s_skewed);
        for (var person = 0; person < 1_500; person++)
        {
            rows.Add(s_skewed.People[person], "rare", person < 3 ? 1 : 0);
        }

        var fit = Fit(rows.ToResponses(), ItemModel.TwoParameter);
        var without = Fit(s_skewed, ItemModel.TwoParameter);

        Assert.Equal(("rare", UnresolvedReason.TooFewAnswers), (fit.Unresolved[0].Name, fit.Unresolved[0].Reason));
        Assert.Equal(without.LogLikelihood, fit.LogLikelihood, 1e-9);
        Assert.Equal(without.Items.Select(item => item.ToString()), fit.Items.Select(item => item.ToString()));
    }

    [Fact]
    public void AnItemThatOnlyTheShapeCanPlaceIsKept()
    {
        // Under a normal curve the best discrimination of this item has no limit. Under the right curve it does.
        var ordinary = ItemFitTests.MakeBank(12);
        var bank = ItemBank.FromDifficulty(ordinary.Items.Select(item => item.Name),
            ordinary.Items.Select((item, i) => i == 10 ? 4 : item.Discrimination), ordinary.Items.Select(item => item.Difficulty));
        var responses = bank.WithPrior(AbilityPrior.Bent(new BentNormal(-1.5, 3))).Simulate(1_500, seed: 5, cancellationToken: Token);

        var normal = Fit(responses, ItemModel.TwoParameter, AbilityShape.Normal);
        var fit = Fit(responses, ItemModel.TwoParameter);

        Assert.Equal(("word 10", UnresolvedReason.UnlimitedDiscrimination),
            (Assert.Single(normal.Unresolved).Name, normal.Unresolved[0].Reason));
        Assert.Empty(fit.Unresolved);
        Assert.InRange(fit.Items[10].Discrimination, 3, 5);
    }

    [Fact]
    [Trait("Tier", "Slow")]
    public void AnItemThatTheShapeCannotPlaceIsSetAside()
    {
        // Under a normal curve the discrimination of the last item is large. Under the right curve it has no limit, and the
        // other items still settle the shape.
        var responses = AddSteepItem(s_skewed);
        var normal = Fit(responses, ItemModel.TwoParameter, AbilityShape.Normal);
        var fit = Fit(responses, ItemModel.TwoParameter);
        var without = Fit(s_skewed, ItemModel.TwoParameter);

        Assert.Empty(normal.Unresolved);
        Assert.Equal(("steep", UnresolvedReason.UnlimitedDiscrimination), (Assert.Single(fit.Unresolved).Name, fit.Unresolved[0].Reason));
        Assert.Equal(without.LogLikelihood, fit.LogLikelihood, 1e-7);
        Assert.All(without.Items.Zip(fit.Items), pair =>
        {
            Assert.Equal(pair.First.Discrimination, pair.Second.Discrimination, 1e-6);
            Assert.Equal(pair.First.Difficulty, pair.Second.Difficulty, 1e-6);
        });
    }

    [Fact]
    public void AnUnsettledShapeDoesNotBlameAnItem()
    {
        // With 500 people the last item has no limit under the estimated shape, but the other items do not settle that shape.
        var skewed = s_bank.WithPrior(AbilityPrior.Bent(new BentNormal(-2, 3))).Simulate(500, seed: 71, cancellationToken: Token);
        var responses = AddSteepItem(skewed);

        var failure = Assert.IsType<ItemFitResult.Failure>(
            ItemResponseModel.Fit(responses, ItemModel.TwoParameter, AbilityShape.Estimated, cancellationToken: Token));

        Assert.Equal(ItemFitError.UnresolvedShape, failure.Error);
        Assert.Empty(failure.Unresolved);
        Assert.Empty(Fit(responses, ItemModel.TwoParameter, AbilityShape.Normal).Unresolved);
    }

    [Fact]
    public void AFitWithAnEstimatedShapeSaysThatItHasNoErrors()
    {
        var fit = Fit(s_skewed, ItemModel.TwoParameter);
        var text = fit.ToString();

        Assert.False(fit.HasErrors);
        Assert.All(fit.Items, item => Assert.True(double.IsNaN(item.DiscriminationError) && double.IsNaN(item.DifficultyError)));
        Assert.Contains("The fit estimated the shape of ability. It gives no standard errors.", text, StringComparison.Ordinal);
    }

    [Fact]
    public void AnUnknownShapeIsAnError()
    {
        Assert.Throws<ArgumentOutOfRangeException>("shape", () => Fit(s_skewed, ItemModel.Rasch, (AbilityShape)2));
        Assert.Throws<ArgumentNullException>("responses", () => Fit(null!, ItemModel.Rasch));
        Assert.Throws<ArgumentOutOfRangeException>("model", () => Fit(s_skewed, (ItemModel)9));
    }

    /// <summary>Adds an item to which everyone above the average says yes, and nobody else.</summary>
    private static ItemResponses AddSteepItem(ItemResponses responses)
    {
        var rows = new AnswerRows().Add(responses);
        for (var person = 0; person < responses.People.Count; person++)
        {
            rows.Add(responses.People[person], "steep", responses.TrueAbilities![person] > 0 ? 1 : 0);
        }

        return rows.ToResponses();
    }

    private static ItemFit Fit(ItemResponses responses, ItemModel model, AbilityShape shape = AbilityShape.Estimated) =>
        ItemResponseModel.Fit(responses, model, shape, cancellationToken: Token).GetFitOrThrow();
}
