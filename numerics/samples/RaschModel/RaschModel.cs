#!/usr/bin/env -S dotnet --
#:project ../../src/Axiotypic.Statistics.Regression/Axiotypic.Statistics.Regression.csproj
// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

// How hard is each word, and how many words does each child know?
//
// In the Rasch model, the log odds of a yes are the ability of the child minus the difficulty of the word. That is a
// logistic model with one coefficient for each word and an intercept that varies between children.

using System.Diagnostics;
using Axiotypic.Content;
using Axiotypic.DataFrames;
using Axiotypic.Numerics.RandomNumbers;
using Axiotypic.Statistics.Distributions;
using Axiotypic.Statistics.Modeling;
using Axiotypic.Statistics.Regression;
using static Axiotypic.Statistics.Modeling.Formulas.SeriesFormula;

using var page = new ConsoleContentWriter(Console.Out);
if (args is ["times"])
{
    WriteTimes();
    return;
}

// Each of 1,000 children was asked for four words. The first digit is the answer for "cup", and 1 is a yes.
string[] four = ["cup", "boat", "bridge", "umbrella"];
(string Answers, int Children)[] patterns = [
    ("0000", 138), ("0001", 19), ("0010", 16), ("0011", 7), ("0100", 52), ("0101", 15), ("0110", 28), ("0111", 16),
    ("1000", 141), ("1001", 28), ("1010", 47), ("1011", 29), ("1100", 149), ("1101", 58), ("1110", 127), ("1111", 130)];
string[] children = [.. patterns.SelectMany(pattern => Enumerable.Repeat(pattern.Answers, pattern.Children))];

// The table has one row for each answer. Leave out the row if a child was not asked for a word. An ordered set keeps the
// words in this order. Other sets sort them, and then coefficient i would not belong to four[i].
var says = Series.Create([.. children.SelectMany(answers => answers.Select(answer => answer - '0'))], name: "says");
var word = Series.Create([.. children.SelectMany(_ => four)], name: "word", categories: CategorySet.CreateOrdered<string>(four));
var child = Groups("child", children.Length, [.. Enumerable.Range(0, children.Length * four.Length).Select(row => row / four.Length)]);
var rasch = Bernoulli(says).On(Categorical(word, Coding.Indicators()) + Varying(Intercept, child));

// The likelihood averages over the ability of each child. With four answers for each, one point is too few.
var rough = GeneralizedLinearMixedModel.Fit(rasch, MixedModelMethod.Laplace).GetFitOrThrow();
var fit = GeneralizedLinearMixedModel.Fit(rasch, MixedModelMethod.AdaptiveQuadrature, quadratureOrder: 25).GetFitOrThrow();
var spread = Spread(fit, 0);
page.WriteHeading(1, "The spread of ability");
page.WriteTable<(string Method, MixedModelFit Fit)>([("Laplace", rough), ("Quadrature", fit)],
    new("Method", row => row.Method),
    new("Points", row => row.Fit.QuadratureOrder),
    new("SD of ability", row => Spread(row.Fit, 0)) { Format = "F5" },
    new("Log likelihood", row => row.Fit.LogLikelihood) { Format = "F6" });

// A coefficient is the log odds of a yes from an average child, so the difficulty is minus the coefficient.
page.WriteHeading(1, "How hard is each word?");
page.WriteTable(four.Select((name, i) => (Name: name, Difficulty: -fit.Coefficients[i], Error: Math.Sqrt(fit.Covariance[i, i]),
        Yes: children.Count(answers => answers[i] == '1'))),
    new("Word", row => row.Name),
    new("Yes", row => row.Yes),
    new("Difficulty", row => row.Difficulty) { Format = "F5" },
    new("Std. error", row => row.Error) { Format = "F5" },
    new("In SDs of ability", row => row.Difficulty / spread) { Format = "F5" });

// Every child with the same number of yes answers gets the same ability, whichever words they were.
page.WriteHeading(1, "How able is each child?");
page.WriteTable(Enumerable.Range(0, four.Length + 1).Select(yes =>
    {
        var first = Array.FindIndex(children, answers => answers.Count(answer => answer == '1') == yes);
        return (Yes: yes, Children: children.Count(answers => answers.Count(answer => answer == '1') == yes), Ability: fit.Varying[0].Modes[first, 0]);
    }),
    new("Yes answers", row => row.Yes),
    new("Children", row => row.Children),
    new("Ability", row => row.Ability) { Format = "F3" },
    new("In SDs of ability", row => row.Ability / spread) { Format = "F3" });

// Next, ask why some children know more words and why some words are harder. These answers are simulated from known
// values. Age is in years from 6, and length is in letters from 6.
string[] words = [
    "sun", "cup", "leaf", "boat", "snow", "table", "river", "bread", "plant", "garden", "window", "pocket", "bridge",
    "blanket", "kitchen", "morning", "picture", "umbrella", "mountain", "elephant", "sandwich", "breakfast", "butterfly",
    "newspaper"];
const int Pupils = 400;
const int Schools = 20;
const double AgeEffect = 0.8;
const double LengthEffect = -0.5;
double[] spreads = [1, 0.5, 0.5]; // Between children of one age and school, between schools, and between words of one length.
var random = new Philox(1445);
double[] schoolEffects = [.. Enumerable.Range(0, Schools).Select(_ => spreads[1] * Normal(random))];
double[] wordEffects = [.. words.Select(_ => spreads[2] * Normal(random))];
var ages = new double[Pupils];
var answered = new int[Pupils * words.Length];
for (var i = 0; i < Pupils; i++)
{
    ages[i] = (4 * random.NextDouble()) - 2;
    var ability = (AgeEffect * ages[i]) + schoolEffects[i % Schools] + (spreads[0] * Normal(random));
    for (var j = 0; j < words.Length; j++)
    {
        answered[(i * words.Length) + j] = Answer(random, ability + (LengthEffect * (words[j].Length - 6)) + wordEffects[j]);
    }
}

int[] pupilRows = [.. Enumerable.Range(0, answered.Length).Select(row => row / words.Length)];
int[] wordRows = [.. Enumerable.Range(0, answered.Length).Select(row => row % words.Length)];
var knows = Series.Create(answered, name: "knows");
var pupil = Groups("pupil", Pupils, pupilRows);
var item = Groups("word", words.Length, wordRows);
var school = Groups("school", Schools, [.. pupilRows.Select(i => i % Schools)]);
var age = Series.Create([.. pupilRows.Select(i => ages[i])], name: "age");
var length = Series.Create([.. wordRows.Select(j => words[j].Length - 6.0)], name: "length");
var together = GeneralizedLinearMixedModel.Fit(Bernoulli(knows).On(
    Intercept + age + length + Varying(Intercept, pupil) + Varying(Intercept, school) + Varying(Intercept, item))).GetFitOrThrow();

// For comparison, estimate an ability for each child first and then fit a line to those abilities.
var alone = GeneralizedLinearMixedModel.Fit(Bernoulli(knows).On(Categorical(item, Coding.Indicators()) + Varying(Intercept, pupil)),
    MixedModelMethod.AdaptiveQuadrature).GetFitOrThrow();
var ownAge = Series.Create(ages, name: "age");
var scores = Series.Create([.. Enumerable.Range(0, Pupils).Select(i => alone.Varying[0].Modes[i, 0])], name: "score");
var line = GeneralizedLinearModel.FitGaussian(Gaussian(scores).On(Intercept + ownAge)).GetFitOrThrow().GetCoefficientTest(1);

page.WriteHeading(1, "What do age and length explain?");
page.WriteTable<(string Name, double Truth, double Estimate, double Error)>([
        ("Age, one model", AgeEffect, together.Coefficients[1], Math.Sqrt(together.Covariance[1, 1])),
        ("Length, one model", LengthEffect, together.Coefficients[2], Math.Sqrt(together.Covariance[2, 2])),
        ("Age, from scores", AgeEffect, line.Estimate, line.StandardError)],
    new("Effect", row => row.Name),
    new("True value", row => row.Truth) { Format = "F2" },
    new("Estimate", row => row.Estimate) { Format = "F3" },
    new("Std. error", row => row.Error) { Format = "F3" });
page.WriteHeading(1, "What is left between children, schools and words?");
string[] groups = ["Children", "Schools", "Words"];
page.WriteTable(groups.Select((name, i) => (Name: name, Truth: spreads[i], Estimate: Spread(together, i))),
    new("Between", row => row.Name),
    new("True SD", row => row.Truth) { Format = "F2" },
    new("Estimate", row => row.Estimate) { Format = "F3" });

// Time the fit of 1,000 children. The README gives the results.
void WriteTimes()
{
    int[] sizes = [20, 50, 100];
    page.WriteTable(sizes.Select(count =>
        {
            const int People = 1000;
            var random = new Philox(1445);
            int[] rows = [.. Enumerable.Range(0, People * count)];
            double[] abilities = [.. Enumerable.Range(0, People).Select(_ => 1.5 * Normal(random))];
            var says = Series.Create([.. rows.Select(row => Answer(random, abilities[row / count] + 2 - (4.0 * (row % count) / (count - 1))))], name: "says");
            var words = Groups("word", count, [.. rows.Select(row => row % count)]);
            var spec = Bernoulli(says).On(Categorical(words, Coding.Indicators()) + Varying(Intercept, Groups("child", People, [.. rows.Select(row => row / count)])));
            var watch = Stopwatch.StartNew();
            var fit = GeneralizedLinearMixedModel.Fit(spec, MixedModelMethod.AdaptiveQuadrature, quadratureOrder: 25).GetFitOrThrow();
            return (Words: count, Seconds: watch.Elapsed.TotalSeconds, Spread: Spread(fit, 0));
        }),
        new("Words", row => row.Words),
        new("Seconds", row => row.Seconds) { Format = "F1" },
        new("SD of ability", row => row.Spread) { Format = "F3" });
}

static Series<int> Groups(string name, int count, int[] rows) =>
    Series.Create(rows, name: name, categories: new CategorySet<int>([.. Enumerable.Range(0, count)]));

static double Spread(MixedModelFit fit, int block) => Math.Sqrt(fit.Varying[block].Covariance[0, 0]);

static double Normal(Philox random) => NormalDistribution.Standard.Sample(random);

static int Answer(Philox random, double logOdds) => random.NextDouble() < 1 / (1 + Math.Exp(-logOdds)) ? 1 : 0;
