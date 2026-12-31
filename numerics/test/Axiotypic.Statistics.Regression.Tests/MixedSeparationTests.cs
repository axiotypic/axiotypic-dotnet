// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.DataFrames;
using Axiotypic.Statistics.Modeling;

namespace Axiotypic.Statistics.Regression;

/// <summary>Mixed models of yes or no answers in which the group deviations match every answer.</summary>
public sealed class MixedSeparationTests
{
    // Ten people answer four questions each. Four people get all of them right, and six get none right.
    private static readonly int[] s_people = [4, 4, 4, 4, 0, 0, 0, 0, 0, 0];

    [Fact]
    public void TheLikelihoodRisesWithoutEndIfThePeopleSeparateTheAnswers()
    {
        // The estimate depends on the approximation, by more than a factor of four.
        double[] deviations = [.. ((int[])[1, 7, 25, 51]).Select(nodes =>
        {
            var fit = Fit(Answers(s_people, 4), nodes);
            Assert.True(fit.IsSeparated);
            Assert.False(fit.IsSingular);
            return Math.Sqrt(fit.Varying[0].Covariance[0, 0]);
        })];
        Assert.InRange(deviations.Max() / deviations.Min(), 4, double.PositiveInfinity);

        // For an infinite deviation, a person gets all right or none right. The best chance of the first is then 4 in 10.
        // The normal distribution has 0.4 of its area below -0.2533471031357997.
        var limit = 4 * Math.Log(0.4) + 6 * Math.Log(0.6);
        double[] rising = [.. ((double[])[3, 10, 30, 100, 1000]).Select(scale => LogLikelihood(s_people, 4, -0.2533471031357997 * scale, scale))];
        Assert.Equal(rising.Order(), rising);
        Assert.InRange(rising[^1], double.NegativeInfinity, limit);

        // The share of people near one half falls in proportion to the deviation, and so does the distance to the limit.
        Assert.Equal(10, (limit - rising[^2]) / (limit - rising[^1]), 0.2);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(25)]
    public void PeopleWithBothAnswersLimitTheDeviation(int nodes)
    {
        int[] people = [.. s_people, 2, 1];
        Assert.False(Fit(Answers(people, 4), nodes).IsSeparated);

        // The coefficient that is best for an infinite deviation is no help here.
        double[] values = [.. ((double[])[8, 30, 100, 1000]).Select(scale => LogLikelihood(people, 4, -0.24 * scale, scale))];
        Assert.Equal(values.OrderDescending(), values);
        Assert.InRange(values[0] - values[^1], 5, double.PositiveInfinity);
    }

    [Fact]
    public void ARowWithBothAnswersPreventsSeparation()
    {
        // The rows have the counts of each person, so a count between none and all has both answers.
        var ones = new DesignMatrixBuilder(6).Intercept().Build();
        int[] people = [0, 1, 2, 3, 4, 5];
        Assert.True(Fit(Specify([4, 4, 4, 0, 0, 0], 4)).IsSeparated);
        Assert.False(Fit(Specify([4, 4, 3, 0, 0, 0], 4)).IsSeparated);

        RegressionSpec Specify(int[] successes, int trials) =>
            new RegressionSpec(ones, Response.Binomial(successes, trials), Link.Logit).WithVarying(Group(people, "person"), ones);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void SeveralDeviationsCanSeparateTheAnswers(bool crossed)
    {
        // The answer is yes for a high dose in half of the groups and for a low dose in the others. In the crossed design,
        // each group gives the same answer to every item.
        int[] groups = [.. Enumerable.Range(0, 32).Select(i => i / 4)];
        double[] doses = [.. Enumerable.Range(0, 32).Select(i => (i % 4) - 1.5)];
        int[] answers = [.. Enumerable.Range(0, 32).Select(i => crossed ? groups[i] % 2 : (doses[i] > 0) == (groups[i] % 2 == 0) ? 1 : 0)];
        var line = new DesignMatrixBuilder().Intercept().Continuous("dose", doses).Build();
        var ones = new DesignMatrixBuilder(32).Intercept().Build();
        Assert.True(Fit(Specify()).IsSeparated);

        // No line has a yes, a no and a yes again. In the crossed design, one group now needs the second item to be easier than
        // the third, and another group needs the opposite.
        foreach (var row in crossed ? (int[])[1, 10] : [0])
        {
            answers[row] = 1 - answers[row];
        }

        Assert.False(Fit(Specify()).IsSeparated);

        RegressionSpec Specify()
        {
            var spec = new RegressionSpec(line, Response.Binomial(answers, 1), Link.Logit);
            return crossed
                ? spec.WithVarying(Group(groups, "group"), ones).WithVarying(Group([.. Enumerable.Range(0, 32).Select(i => i % 4)], "item"), ones)
                : spec.WithVarying(Group(groups, "group"), line);
        }
    }

    [Fact]
    public void AnOffsetDoesNotCountAsSeparation()
    {
        // The offset alone gives each person the right answer.
        int[] people = [4, 4, 4, 0, 0, 0];
        var known = Fit(Answers(people, 4, person => person < 3 ? 6 : -6));
        Assert.All(known.FittedValues.ToArray().Zip(known.Residuals.ToArray()), row => Assert.True(Math.Abs(row.Second) < 0.5));
        Assert.False(known.IsSeparated);

        // A small offset leaves the separation as it is.
        Assert.True(Fit(Answers(people, 4, person => 0.1 * person)).IsSeparated);
    }

    [Fact]
    public void OnlyABinomialFitCanBeSeparated()
    {
        foreach (var example in (string[])["reml", "poisson"])
        {
            var fit = MixedFitExamples.All[example]();
            Assert.False(fit.IsSeparated);
            Assert.False(Reload(fit).IsSeparated);
        }
    }

    [Fact]
    public void ALoadedBinomialFitCannotTell()
    {
        var fit = Fit(Answers(s_people, 4));
        Assert.True(fit.IsSeparated);
        var error = Assert.Throws<InvalidOperationException>(() => Reload(fit).IsSeparated);
        Assert.StartsWith("TrainingDataRequired. ", error.Message, StringComparison.Ordinal);
    }

    private static MixedModelFit Reload(MixedModelFit fit)
    {
        using var file = new MemoryStream();
        fit.Save(file);
        file.Position = 0;
        return GeneralizedLinearMixedModel.Load(file);
    }

    private static MixedModelFit Fit(RegressionSpec spec, int nodes = 1) => GeneralizedLinearMixedModel.Fit(spec,
        nodes == 1 ? MixedModelMethod.Laplace : MixedModelMethod.AdaptiveQuadrature, quadratureOrder: nodes).GetFitOrThrow();

    private static GroupIndex<int> Group(int[] codes, string name) =>
        GroupIndex.Create(Series.Create(codes, name: name), codes.Distinct().Order().ToArray());

    /// <summary>One row for each answer. Each person gets the given number of answers right.</summary>
    private static RegressionSpec Answers(int[] right, int questions, Func<int, double>? offset = null)
    {
        int[] people = [.. Enumerable.Range(0, right.Length * questions).Select(i => i / questions)];
        var ones = new DesignMatrixBuilder(people.Length).Intercept().Build();
        var answers = Response.Binomial([.. people.Select((person, i) => i % questions < right[person] ? 1 : 0)], 1);
        return new RegressionSpec(ones, answers, Link.Logit, offset is null ? null : Offset.Fixed([.. people.Select(offset)]))
            .WithVarying(Group(people, "person"), ones);
    }

    /// <summary>Sums the probability of each person's answers over a fine grid of the deviations.</summary>
    private static double LogLikelihood(int[] right, int questions, double intercept, double deviation)
    {
        const double Step = 1e-4;
        var total = 0.0;
        foreach (var person in right.GroupBy(count => count))
        {
            var sum = 0.0;
            for (var i = -80_000; i <= 80_000; i++)
            {
                var u = i * Step;
                var eta = intercept + deviation * u;
                sum += Math.Exp(-u * u / 2) * Math.Pow(1 / (1 + Math.Exp(-eta)), person.Key) * Math.Pow(1 / (1 + Math.Exp(eta)), questions - person.Key);
            }

            total += person.Count() * Math.Log(sum * Step / Math.Sqrt(2 * Math.PI));
        }

        return total;
    }
}
