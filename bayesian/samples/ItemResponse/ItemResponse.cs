#!/usr/bin/env -S dotnet --
#:project ../../src/Axiotypic.Statistics.Bayesian/Axiotypic.Statistics.Bayesian.csproj
// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

// How hard is each word, how well does it separate children who know many words from children who know few, and does
// the model fit?
//
// The log odds of a yes are the discrimination of the word times the gap between the ability of the child and the
// difficulty of the word. The answers are simulated from known values.

using System.Numerics.Tensors;
using Axiotypic.Content;
using Axiotypic.DataFrames;
using Axiotypic.Numerics.RandomNumbers;
using Axiotypic.Statistics.Bayesian;
using Axiotypic.Statistics.Distributions;
using Axiotypic.Statistics.Modeling;

const int Children = 400;
string[] words = [
    "sun", "cup", "leaf", "boat", "snow", "table", "river", "ship", "garden", "pocket", "bridge", "kitchen", "umbrella",
    "mountain", "butterfly"];
var boat = Array.IndexOf(words, "boat");
var ship = Array.IndexOf(words, "ship");

// Difficulties are evenly spaced from -1.5 to 1.5. "ship" has the same true values as "boat".
var random = new Philox(1446);
double[] trueDifficulty = [.. words.Select((_, j) => -1.5 + (3.0 * j / (words.Length - 1)))];
double[] trueSlope = [.. words.Select(_ => 1.2 * Math.Exp(0.3 * NormalDistribution.Standard.Sample(random)))];
(trueDifficulty[ship], trueSlope[ship]) = (trueDifficulty[boat], trueSlope[boat]);

// Each child was asked for about 70% of the words. A word that was not asked has no row.
var trueAbility = new double[Children];
List<int> childRows = [];
List<int> wordRows = [];
List<int> answers = [];
for (var i = 0; i < Children; i++)
{
    trueAbility[i] = NormalDistribution.Standard.Sample(random);
    var boatAnswer = -1;
    for (var j = 0; j < words.Length; j++)
    {
        var asked = random.NextDouble() < 0.7;
        var yes = random.NextDouble() < Chance(trueSlope[j] * (trueAbility[i] - trueDifficulty[j])) ? 1 : 0;
        var copies = random.NextDouble() < 0.6;
        if (!asked)
        {
            continue;
        }

        // Break the model on purpose. After "boat", 60% of the children repeat that answer for "ship".
        if (j == ship && boatAnswer >= 0 && copies)
        {
            yes = boatAnswer;
        }

        boatAnswer = j == boat ? yes : boatAnswer;
        childRows.Add(i);
        wordRows.Add(j);
        answers.Add(yes);
    }
}

int[] child = [.. childRows];
int[] word = [.. wordRows];
int[] says = [.. answers];
var children = GroupIndex.Create(Series.Create(child, name: "child"), levels: [.. Enumerable.Range(0, Children)]);
var items = GroupIndex.Create(Series.Create([.. word.Select(j => words[j])], name: "word"), levels: words);

// The prior of ability sets the zero and the unit of the scale. The prior of discrimination allows only positive values,
// so the scale cannot turn around.
var model = new Model();
var ability = model.ParameterBy("ability", new Normal(0, 1), children);
var discrimination = model.ParameterBy("discrimination", new LogNormal(0, 0.5), items);
var difficulty = model.ParameterBy("difficulty", new Normal(0, 2), items);
var chance = Functions.Logistic(discrimination[items] * (ability[children] - difficulty[items]));
model.Observe("says", new Binomial(chance), Response.Bernoulli(says));
var fit = model.Sample(new NutsOptions(1446));

using var page = new ConsoleContentWriter(Console.Out);
page.WriteLine($"Answers: {says.Length}");
page.WriteLine($"Every check passed: {fit.CheckSampling().Passed}");
page.WriteHeading(1, "How well does each word separate children?");
WriteEstimates("discrimination", trueSlope);
page.WriteHeading(1, "How hard is each word?");
WriteEstimates("difficulty", trueDifficulty);
page.WriteHeading(1, "How able are the first five children?");
page.WriteTable(Enumerable.Range(0, 5).Select(i => (Child: i + 1, Asked: child.Count(c => c == i), Yes: says.Where((_, r) => child[r] == i).Sum(),
        Truth: trueAbility[i], Summary: fit["ability"].Summary(i))),
    new("Child", row => row.Child),
    new("Asked", row => row.Asked),
    new("Yes", row => row.Yes),
    new("True value", row => row.Truth) { Format = "F2" },
    new("Mean", row => row.Summary.Mean) { Format = "F2" },
    new("SD", row => row.Summary.StandardDeviation) { Format = "F2" });

// How well does the model predict all the answers of a child it has not seen? The first score still uses the ability
// that was fitted to those answers. The second averages over the abilities that a new child could have.
page.WriteHeading(1, "How well does the model predict a new child?");
page.WriteTable<(string Method, PredictiveScore Score)>([
        ("Fitted ability", model.LogLikelihood(fit, "says").ByGroup(child).Loo()),
        ("Average over ability", AverageOverAbility().Loo())],
    new("Method", row => row.Method),
    new("Log score", row => row.Score.Elpd) { Format = "F1" },
    new("Std. error", row => row.Score.StandardError) { Format = "F1" },
    new("Children", row => row.Score.Pointwise.Count),
    new("Warnings", row => row.Score.WarningCount));
page.WriteLine($"Log score of the true values: {LogProbabilities(trueSlope, trueDifficulty).Sum():F1}");

// Two words can be more alike than ability explains. Compare the log odds ratio of each pair with the values that the
// model simulates.
var rowOf = new int[Children * words.Length];
Array.Fill(rowOf, -1);
for (var r = 0; r < says.Length; r++)
{
    rowOf[(child[r] * words.Length) + word[r]] = r;
}

var check = model.CheckPredictions(fit, "says", seed: 1447);
var pairs = (from first in Enumerable.Range(0, words.Length)
             from second in Enumerable.Range(first + 1, words.Length - first - 1)
             let result = check.Statistic(values => LogOddsRatio(values, first, second))
             orderby result.AtLeastObserved, result.Observed descending
             select (Pair: $"{words[first]}, {words[second]}", result.Observed, Simulated: result.Replicated.Quantile(0.5), result.AtLeastObserved)).ToArray();
page.WriteHeading(1, "Which pairs are too alike?");
page.WriteLine($"Pairs: {pairs.Length}");
page.WriteLine($"Pairs with a share below 0.01: {pairs.Count(pair => pair.AtLeastObserved < 0.01)}");
page.WriteTable(pairs.Take(4),
    new("Pair", pair => pair.Pair),
    new("Log odds ratio", pair => pair.Observed) { Format = "F2" },
    new("Simulated median", pair => pair.Simulated) { Format = "F2" },
    new("Share at least as large", pair => pair.AtLeastObserved) { Format = "F4" });

void WriteEstimates(string name, double[] truth) =>
    page.WriteTable(words.Select((label, j) => (Label: label, Truth: truth[j], Summary: fit[name].Summary(j))),
        new("Word", row => row.Label),
        new("True value", row => row.Truth) { Format = "F2" },
        new("Mean", row => row.Summary.Mean) { Format = "F2" },
        new("SD", row => row.Summary.StandardDeviation) { Format = "F2" });

PointwiseLogLikelihood AverageOverAbility()
{
    double[][] slopes = [.. words.Select((_, j) => fit["discrimination"].Draws(j))];
    double[][] difficulties = [.. words.Select((_, j) => fit["difficulty"].Draws(j))];
    var draws = fit.Chains * fit.Draws;
    var scores = new double[draws * Children];
    Parallel.For(0, draws, d =>
        LogProbabilities([.. slopes.Select(x => x[d])], [.. difficulties.Select(x => x[d])]).CopyTo(scores, d * Children));
    return PointwiseLogLikelihood.FromValues(fit, "says", LikelihoodKind.Probability,
        new ReadOnlyTensorSpan<double>(scores, [fit.Chains, fit.Draws, Children]), [.. says.Select(x => (double)x)],
        trials: [.. says.Select(_ => 1)], groups: child);
}

// The log probability of all the answers of each child. Multiply the probabilities at each ability on a grid, then
// average the products with the weights of the normal prior.
double[] LogProbabilities(double[] slopes, double[] difficulties)
{
    double[] grid = [.. Enumerable.Range(-20, 41).Select(i => i / 4.0)];
    var total = Math.Log(grid.Sum(z => Math.Exp(-0.5 * z * z)));
    double[][] logOdds = [.. words.Select((_, j) => grid.Select(z => slopes[j] * (z - difficulties[j])).ToArray())];
    double[][] no = [.. logOdds.Select(row => row.Select(x => -Math.Log(1 + Math.Exp(x))).ToArray())];
    double[][] yes = [.. logOdds.Select(row => row.Select(x => -Math.Log(1 + Math.Exp(-x))).ToArray())];
    double[][] sums = [.. Enumerable.Range(0, Children).Select(_ => grid.Select(z => (-0.5 * z * z) - total).ToArray())];
    for (var r = 0; r < says.Length; r++)
    {
        TensorPrimitives.Add(sums[child[r]], says[r] == 1 ? yes[word[r]] : no[word[r]], sums[child[r]]);
    }

    // Subtract the largest term first, so that the exponentials do not all round to zero.
    return [.. sums.Select(sum =>
    {
        var largest = sum.Max();
        return largest + Math.Log(sum.Sum(x => Math.Exp(x - largest)));
    })];
}

// Count the children who gave each pair of answers. Adding a half to each count keeps the logarithm finite.
double LogOddsRatio(ReadOnlySpan<double> values, int first, int second)
{
    var (both, onlyFirst, onlySecond, neither) = (0.5, 0.5, 0.5, 0.5);
    for (var i = 0; i < Children; i++)
    {
        var a = rowOf[(i * words.Length) + first];
        var b = rowOf[(i * words.Length) + second];
        if (a < 0 || b < 0)
        {
            continue;
        }

        switch (values[a] == 1, values[b] == 1)
        {
            case (true, true): both++; break;
            case (true, false): onlyFirst++; break;
            case (false, true): onlySecond++; break;
            default: neither++; break;
        }
    }

    return Math.Log(both * neither / (onlyFirst * onlySecond));
}

static double Chance(double logOdds) => 1 / (1 + Math.Exp(-logOdds));
