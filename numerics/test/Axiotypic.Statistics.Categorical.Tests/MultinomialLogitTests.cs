// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Text.Json;
using Axiotypic.Numerics;
using Axiotypic.Statistics.Modeling;
using Axiotypic.Statistics.Modeling.Tables;
using Axiotypic.Statistics.Regression;
using static Axiotypic.Statistics.Categorical.Tests.LogLinearTests;

namespace Axiotypic.Statistics.Categorical.Tests;

public sealed class MultinomialLogitTests
{
    private static readonly JsonElement References = ReferenceFile.Load("multinomial_logit.json");
    private static readonly CategoryFitOptions Symmetric = new() { Coding = CodingOptions.Sum };

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Theory]
    [InlineData("continuous", 9, 11)]
    [InlineData("sparse", 4, 40)]
    [InlineData("largeCounts", 4, 8)]
    [InlineData("missingClassWithoutConstant", 2, 5)]
    [InlineData("rare", 1, 3)]
    [InlineData("nearlyEqualRates", 1, 3)]
    [InlineData("nearlyEqualLargeCounts", 1, 2)]
    [InlineData("rareAmongSix", 5, 3)]
    [InlineData("observedOnlyAtZero", 4, 3)]
    [InlineData("largeMissingClassWithoutConstant", 2, 4)]
    [InlineData("nearlyRepeated", 6, 8)]
    [InlineData("outlier5e3", 2, 5)]
    [InlineData("outlier7e4", 2, 5)]
    [InlineData("outlier1e6", 2, 5)]
    [InlineData("contradiction1e3", 2, 8)]
    [InlineData("contradiction1e16", 2, 8)]
    [InlineData("contradictionOfThree", 4, 6)]
    [InlineData("largeScores", 4, 6)]
    [InlineData("overshoot", 3, 5)]
    [InlineData("rowNearZero", 1, 4)]
    [InlineData("smallFirstRow", 1, 4)]
    [InlineData("wide50", 2, 4)]
    [InlineData("wide153", 2, 4)]
    [InlineData("wide155", 2, 4)]
    [InlineData("wide300", 2, 4)]
    public void TheFitMatchesHundredDigitArithmetic(string name, int parameters, int profiles)
    {
        var expected = ReferenceFile.Find(References.GetProperty("cases"), name);
        var spec = Read(expected);
        var fit = Regular(MultinomialLogit.Fit(spec, Symmetric, Token));
        var classes = spec.Classes.LevelCount;

        Assert.Equal(parameters, fit.ParameterCount);
        Assert.Equal((profiles * (classes - 1)) - fit.ParameterCount, fit.DegreesOfFreedom);
        for (var k = 0; k < classes; k++)
        {
            var coefficients = ReferenceFile.Doubles(expected.GetProperty("coefficients")[k]);
            for (var j = 0; j < coefficients.Length; j++)
            {
                // The coefficient of a wide column is small. Compare what it adds to the logit of the largest entry.
                var size = Enumerable.Range(0, spec.Design.RowCount).Max(row => Math.Abs(spec.Design[row, j]));
                Near(coefficients[j] * size, fit.GetCoefficients(k)[j] * size);
            }
        }

        Near(expected.GetProperty("deviance").GetDouble(), fit.Deviance);
        Near(expected.GetProperty("pearson").GetDouble(), fit.Pearson);
        Near(expected.GetProperty("logLikelihood").GetDouble(), fit.LogLikelihood);
        Assert.InRange(fit.MaximumScaledScoreError, 0, 1e-9);

        var rows = expected.GetProperty("rows").EnumerateArray().Select(row => row.GetInt32()).ToArray();
        for (var i = 0; i < rows.Length; i++)
        {
            var probabilities = ReferenceFile.Doubles(expected.GetProperty("probabilities")[i]);
            AllNear(probabilities, fit.Probabilities.Slice(rows[i] * classes, classes));
            for (var k = 0; k < classes; k++)
                Near(spec.Response.Trials[rows[i]] * probabilities[k], fit.FittedCounts[(rows[i] * classes) + k]);
        }
    }

    [Theory]
    [InlineData("continuous")]
    [InlineData("sparse")]
    [InlineData("missingClassWithoutConstant")]
    public void TheInformationMatchesDifferencesOfTheLikelihood(string name)
    {
        var expected = ReferenceFile.Find(References.GetProperty("cases"), name);
        var spec = Read(expected);
        var fit = Regular(MultinomialLogit.Fit(spec, Symmetric, Token));
        var (classes, width) = (spec.Classes.LevelCount, spec.Design.ColumnCount);
        // The steps converge quadratically, so the estimates are more accurate than the tolerance on a step.
        for (var k = 0; k < classes; k++)
        {
            var coefficients = ReferenceFile.Doubles(expected.GetProperty("coefficients")[k]);
            for (var j = 0; j < width; j++)
                Assert.Equal(coefficients[j], fit.GetCoefficients(k)[j], 1e-12);
        }

        var all = expected.GetProperty("information");
        for (var a = 0; a < classes; a++)
        {
            for (var b = 0; b < classes; b++)
            {
                var block = fit.GetInformation(a, b);
                for (var i = 0; i < width; i++)
                    AllNear(ReferenceFile.Doubles(all[(a * width) + i]).AsSpan(b * width, width), block.AsSpan(i * width, width));
            }
        }
    }

    [Fact]
    public void ARowKeepsItsDigitsForLogitsOfAnySize()
    {
        foreach (var row in References.GetProperty("rows").EnumerateArray())
        {
            var logits = ReferenceFile.Doubles(row.GetProperty("logits"));
            var counts = row.GetProperty("counts").EnumerateArray().Select(count => count.GetInt32()).ToArray();
            var (probabilities, logs, score) = (new double[logits.Length], new double[logits.Length], new double[logits.Length]);
            MultinomialRow.Normalize(logits, probabilities, logs);
            MultinomialRow.Score(counts, probabilities, score);
            AllNear(ReferenceFile.Doubles(row.GetProperty("probabilities")), probabilities);
            AllNear(ReferenceFile.Doubles(row.GetProperty("logs")), logs);
            AllNear(ReferenceFile.Doubles(row.GetProperty("score")), score);
            Near(row.GetProperty("deviance").GetDouble(), MultinomialRow.Deviance(counts, counts.Sum(), probabilities, logs));

            // With a probability this near one, the count less the fitted count would be zero.
            if (counts[0] == 2_000_000_000)
            {
                var expected = ReferenceFile.Doubles(row.GetProperty("score"))[0];
                Assert.Equal(expected, score[0], 1e-8 * expected);
                expected = ReferenceFile.Doubles(row.GetProperty("logs"))[0];
                Assert.Equal(expected, logs[0], -1e-8 * expected);
            }
        }
    }

    // These values come from mpmath with 50 digits.
    [Theory]
    [InlineData(0.1, 0.0046898201956751405)]
    [InlineData(-0.1, 0.0053605156578263018)]
    [InlineData(0.09, 0.0038223037589476674)]
    [InlineData(-0.05, 0.0012932943875505336)]
    [InlineData(0.3, 0.037635735532508945)]
    [InlineData(-0.4, 0.1108256237659907)]
    [InlineData(1e-3, 4.9966691646683321e-7)]
    [InlineData(-1e-8, 5.0000000333333338e-17)]
    [InlineData(2.5, 1.247237031504632)]
    public void TheLossOfARelativeChangeKeepsItsDigits(double change, double expected) =>
        Assert.Equal(expected, MultinomialRow.RelativeLoss(change), 1e-14 * expected);

    [Fact]
    public void TwoClassesGiveLogisticRegression()
    {
        double[] dose = [-1.5, -0.75, 0, 0.25, 1, 2.5];
        int[] successes = [2, 5, 9, 0, 14, 17];
        int[] trials = [12, 15, 20, 0, 21, 19];
        var rows = successes.Zip(trials, (y, n) => new[] { n - y, y }).ToArray();
        var fit = Regular(MultinomialLogit.Fit(CategoricalResponseSpec.Create(Classes(2), Response.Multinomial(rows),
            Line(dose))));

        // The binomial fitter refuses a row with no trials.
        int[] kept = [0, 1, 2, 4, 5];
        T[] Keep<T>(T[] values) => Array.ConvertAll(kept, i => values[i]);
        var grouped = new RegressionSpec(Line(Keep(dose)), Response.Binomial(Keep(successes), Keep(trials)), Link.Logit);
        var logistic = GeneralizedLinearModel.FitBinomial(grouped, Token).GetFitOrThrow();
        AllNear(logistic.Coefficients.AsReadOnlySpan(), fit.GetCoefficients(1).AsReadOnlySpan());
        AllNear([0, 0], fit.GetCoefficients(0).AsReadOnlySpan());
        Near(logistic.Deviance, fit.Deviance);
        Near(logistic.LogLikelihood, fit.LogLikelihood);
        Assert.Equal(logistic.DegreesOfFreedom, fit.DegreesOfFreedom);
        for (var i = 0; i < kept.Length; i++)
            Near(logistic.FittedValues[i], fit.Probabilities[(kept[i] * 2) + 1]);
    }

    [Theory]
    [InlineData("RSO ROA SOA", 10)]
    [InlineData("RSO ROA", 20)]
    [InlineData("RSO SOA", 20)]
    [InlineData("ROA SOA", 12)]
    [InlineData("RSO OA", 30)]
    [InlineData("ROA SO", 22)]
    [InlineData("SOA RO", 22)]
    [InlineData("RO SO OA", 32)]
    [InlineData("RO SO", 42)]
    [InlineData("RO OA", 34)]
    [InlineData("SO OA", 34)]
    [InlineData("RO", 44)]
    [InlineData("SO", 44)]
    [InlineData("OA", 36)]
    [InlineData("O", 46)]
    public void C15TheFifteenModelsMatchLogLinearFitsWithFixedProfiles(string model, int df)
    {
        ArgumentNullException.ThrowIfNull(model);
        TableAxis[] axes = [Axis("R", 2), Axis("S", 2), Axis("O", 3), Axis("A", 6)];
        var table = CountTable.Create(axes, IpfTests.Opinions);
        var terms = model.Split(' ');
        var generators = terms.Select(term => Generator.Of(
            [.. axes.Where(axis => term.Contains(axis.Name, StringComparison.Ordinal))])).ToArray();
        var poisson = Regular(LogLinear.Fit(LogLinearSpec.Create(table, GeneratorSet.Maximal(generators),
            SamplingPlan.FixedBy(axes[0], axes[1], axes[3]))));

        // Take O out of each term. Every pair of the other axes also needs its main effects, which the builder adds here.
        var builder = new DesignMatrixBuilder(24).Intercept();
        var names = terms.Select(term => term.Replace("O", "", StringComparison.Ordinal)).ToArray();
        foreach (var axis in axes.Where(axis => names.Any(name => name.Contains(axis.Name, StringComparison.Ordinal))))
        {
            int[] values = [.. Enumerable.Range(0, 24).Select(row => axis.Name switch
            {
                "R" => row / 12,
                "S" => row / 6 % 2,
                _ => row % 6,
            })];
            builder.Categorical<int>(axis.Name, values, [.. Enumerable.Range(0, axis.LevelCount)]);
        }

        foreach (var name in names.Where(name => name.Length == 2))
            builder.Interaction(name[..1], name[1..]);
        var fit = Regular(MultinomialLogit.Fit(CategoricalResponseSpec.FromTable(table, axes[2], builder.Build())));

        Assert.Equal((df, 48 - df), (fit.DegreesOfFreedom, fit.ParameterCount));
        Assert.Equal(df, poisson.DegreesOfFreedom);
        Near(poisson.Deviance, fit.Deviance);
        Near(poisson.Pearson, fit.Pearson);
        Near(poisson.LogLikelihood, fit.LogLikelihood);
        for (var cell = 0; cell < 72; cell++)
            Near(poisson.FittedCounts[cell], fit.FittedCounts[(((cell / 18 * 6) + (cell % 6)) * 3) + (cell / 6 % 3)]);
    }

    [Fact]
    public void AContinuousPredictorMatchesAPoissonFitWithAConstantForEachProfile()
    {
        double[] x = [-2, -1.25, -0.5, 0.25, 1, 1.75, 3];
        int[][] rows = [[7, 3, 5], [6, 4, 4], [5, 6, 3], [4, 9, 2], [3, 8, 4], [1, 11, 1], [2, 14, 1]];
        var fit = Regular(MultinomialLogit.Fit(CategoricalResponseSpec.Create(Classes(3), Response.Multinomial(rows), Line(x))));

        var builder = new DesignMatrixBuilder(21);
        for (var row = 0; row < 7; row++)
            builder.Continuous<double>($"profile{row}", Cells((i, _) => i == row ? 1 : 0));
        for (var k = 1; k < 3; k++)
        {
            builder.Continuous<double>($"class{k}", Cells((_, j) => j == k ? 1 : 0));
            builder.Continuous<double>($"slope{k}", Cells((i, j) => j == k ? x[i] : 0));
        }

        var counts = Response.Poisson<int>(rows.SelectMany(row => row).ToArray());
        var poisson = GeneralizedLinearModel.FitPoisson(new RegressionSpec(builder.Build(), counts, Link.Log), Token).GetFitOrThrow();
        Near(poisson.Deviance, fit.Deviance);
        AllNear(poisson.FittedValues, fit.FittedCounts);
        for (var k = 1; k < 3; k++)
            AllNear(poisson.Coefficients.AsReadOnlySpan().Slice(5 + (2 * k), 2), fit.GetCoefficients(k).AsReadOnlySpan());

        static double[] Cells(Func<int, int, double> value) =>
            [.. Enumerable.Range(0, 21).Select(cell => value(cell / 3, cell % 3))];
    }

    [Fact]
    public void TheReferenceChangesTheCoefficientsAndNothingElse()
    {
        var spec = Read(ReferenceFile.Find(References.GetProperty("cases"), "continuous"));
        var symmetric = Regular(MultinomialLogit.Fit(spec, Symmetric, Token));
        for (var j = 0; j < 3; j++)
            Assert.Equal(0, Enumerable.Range(0, 4).Sum(k => symmetric.GetCoefficients(k)[j]), 1e-12);

        for (var reference = 0; reference < 4; reference++)
        {
            var coding = CodingOptions.Treatment.With(spec.Classes, Coding.Treatment(reference));
            var fit = Regular(MultinomialLogit.Fit(spec, new CategoryFitOptions { Coding = coding }, Token));
            Assert.Equal(reference, fit.Coding.ReferenceIndex);
            // Every bit is the same, because the solver never sees the reference.
            Assert.Equal(symmetric.Probabilities.ToArray(), fit.Probabilities.ToArray());
            Assert.Equal((symmetric.LogLikelihood, symmetric.Iterations), (fit.LogLikelihood, fit.Iterations));
            for (var k = 0; k < 4; k++)
            {
                for (var j = 0; j < 3; j++)
                    Near(symmetric.GetCoefficients(k)[j] - symmetric.GetCoefficients(reference)[j], fit.GetCoefficients(k)[j]);
            }
        }

        Assert.Equal(0, Regular(MultinomialLogit.Fit(spec)).Coding.ReferenceIndex);
    }

    [Theory]
    [InlineData("continuous")]
    [InlineData("rareAmongSix")]
    public void EveryOrderOfTheClassesGivesTheSameFit(string name)
    {
        var expected = ReferenceFile.Find(References.GetProperty("cases"), name);
        var spec = Read(expected);
        var classes = spec.Classes.LevelCount;
        foreach (var order in Orders([.. Enumerable.Range(0, classes)]))
        {
            int[][] rows = [.. Enumerable.Range(0, spec.Response.Count)
                .Select(row => Array.ConvertAll(order, k => spec.Response.Counts[(row * classes) + k]))];
            var moved = CategoricalResponseSpec.Create(TableAxis.Create("class", order), Response.Multinomial(rows), spec.Design);
            var fit = Regular(MultinomialLogit.Fit(moved, Symmetric, Token));
            Near(expected.GetProperty("deviance").GetDouble(), fit.Deviance);
            for (var k = 0; k < classes; k++)
                AllNear(ReferenceFile.Doubles(expected.GetProperty("coefficients")[k]), fit.GetCoefficients(k).AsReadOnlySpan());
        }

        static IEnumerable<int[]> Orders(int[] items) => items.Length < 2 ? [items]
            : items.SelectMany(first => Orders([.. items.Where(item => item != first)]), (first, rest) => (int[])[first, .. rest]);
    }

    [Theory]
    [InlineData(10_000)]
    [InlineData(30_000)]
    [InlineData(10_000_000)]
    public void RareOutcomesConverge(int trials)
    {
        // With only a constant, the fitted proportion is the observed one. Multiples of an irrational number spread the cases.
        for (var i = 0; i < 500; i++)
        {
            var rate = Math.Pow(10, -5 + (3 * Spread(i, 0.6180339887498949)));
            var events = Enumerable.Range(0, 6)
                .Select(j => (int)Math.Ceiling(2 * rate * trials * Spread((6 * i) + j, 0.7548776662466927))).ToArray();
            int[][] rows = [.. events.Select(count => new[] { count, trials - count })];
            var fit = Regular(MultinomialLogit.Fit(CategoricalResponseSpec.Create(Classes(2), Response.Multinomial(rows),
                new DesignMatrixBuilder(6).Intercept().Build())));
            var expected = events.Sum() / (6.0 * trials);
            Assert.Equal(expected, fit.Probabilities[0], 1e-8 * expected);
        }

        static double Spread(int index, double step) => (index * step) % 1;
    }

    [Fact]
    public void ManyEqualProfilesDoNotAddUpTheirRounding()
    {
        const int Trials = 10;
        const int Events = 0;
        const int Profiles = 60_000;
        // Four of the first eight profiles have one more event.
        int[][] rows = [.. Enumerable.Range(0, Profiles).Select(i => i < 8 ? Events + (i % 2) : Events)
            .Select(count => new[] { count, Trials - count })];
        var spec = CategoricalResponseSpec.Create(Classes(2), Response.Multinomial(rows),
            new DesignMatrixBuilder(Profiles).Intercept().Build());
        var fit = Regular(MultinomialLogit.Fit(spec));
        Near((Events + (4.0 / Profiles)) / Trials, fit.Probabilities[0]);
    }

    [Fact]
    public void ADistantProfileDoesNotDisturbTheOthers()
    {
        // The fitted probability of the last profile is one from the first distance on, so its distance does not matter.
        int[][] rows = [[4, 2], [3, 4], [2, 5], [1, 2], [0, 3]];
        for (var power = 3; power <= 300; power++)
        {
            var spec = CategoricalResponseSpec.Create(Classes(2), Response.Multinomial(rows), Line([0, 1, 2, 3, Math.Pow(10, power)]));
            var fit = Regular(MultinomialLogit.Fit(spec));
            AllNear([-0.46113914294306612, 0.5721307432861756], fit.GetCoefficients(1).AsReadOnlySpan());
        }
    }

    [Theory]
    [InlineData(1e3)]
    [InlineData(1e6)]
    [InlineData(1e12)]
    [InlineData(1e16)]
    [InlineData(1e40)]
    [InlineData(1e200)]
    public void AContradictionByADistantProfileIsNeverSeparation(double distance)
    {
        // Every class was observed on both sides of another in the near profiles, so a finite maximum exists.
        int[][] near = [[4, 1, 2], [2, 3, 1], [1, 3, 3], [1, 4, 2], [0, 5, 3]];
        int[][] distant = [[5, 0, 0], [0, 5, 0], [0, 0, 5], [4, 1, 0], [0, 1, 4], [1, 3, 1]];
        foreach (var counts in distant)
        {
            int[][] rows = [counts, .. near];
            var spec = CategoricalResponseSpec.Create(Classes(3), Response.Multinomial(rows), Line([distance, -1, 0.5, 1, 1.5, 2]));
            var result = MultinomialLogit.Fit(spec);
            if (distance <= 1e6)
                Regular(result);
            else if (result is CategoryResult.Failure failure)
                Assert.NotEqual(CategoryFitError.Separated, failure.Error);
        }
    }

    [Fact]
    public void TwoFarProfilesDoNotHideEachOther()
    {
        // The third class appears only in the two far profiles, at very different distances. Both limit it, so a finite maximum
        // exists.
        int[][] rows = [[0, 16, 8, 1], [16, 4, 0, 1], [0, 15, 6, 0], [20, 5, 0, 1], [12, 1, 0, 2], [18, 7, 0, 2], [17, 6, 0, 1]];
        foreach (var near in new[] { 1e13, 1e16 })
        {
            var spec = CategoricalResponseSpec.Create(Classes(4), Response.Multinomial(rows),
                Line([near, -0.777, 1e19, -0.3946, -0.7059, -0.4132, -0.4086]));
            if (MultinomialLogit.Fit(spec) is CategoryResult.Failure failure)
                Assert.NotEqual(CategoryFitError.Separated, failure.Error);
        }
    }

    // Exact fractions show that each of these has a finite maximum. The log likelihoods have 50 digits before rounding.
    public static TheoryData<string, double[][], int[][], double> FiniteMaxima => new()
    {
        { "origin", [[1, 1, 1], [1e14, 1e14 + 1, 1e14 + 1e8]], [[1, 1], [1, 1], [0, 1]], 2 * Math.Log(0.5) },
        { "close values", [[1, 1, 1, 1], [0, 1 + 5e-14, 1, 2]], [[3, 0], [2, 1], [1, 2], [0, 3]], double.NaN },
        {
            "far row", [[1, 1, 1, 1, 1], [3, -1, -1, -3, 0], [0, -1, -3, -1e16, 1]],
            [[1, 1, 0], [0, 1, 0], [13, 10, 7], [0, 1, 1], [0, 1, 0]], -6.7492108906916724
        },
        {
            "almost a whole number",
            [
                [1, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1], [-2, -8, 12, 2, 4, 0, 14, 10, 16.000000000008, 20, 0, -21],
                [2, -5, 4, -3, -2, -2, 5, 4, 4, 3, 2, -5], [3, -1, -2, -4, -4, -2, -1, -2, -4, -5, 1, 4]
            ],
            [[3, 1], [1, 2], [3, 2], [1, 1], [1, 2], [3, 3], [0, 3], [3, 0], [2, 0], [0, 3], [3, 0], [3, 0]], -6.4365686311864393
        },
        {
            "constant hidden at 1e11", [[1, 1, 1, 1, -2, -2], [1, -1, 2, -2, 1e11, -1e11]],
            [[1, 1, 0], [1, 1, 0], [1, 1, 0], [1, 1, 0], [1, 1, 0], [1, 1, 0]], 6 * Math.Log(2.0 / 9)
        },
        {
            "constant hidden at 1e12", [[1, 1, 1, 1, -2, -2], [1, -1, 2, -2, 1e12, -1e12]],
            [[1, 1, 0], [1, 1, 0], [1, 1, 0], [1, 1, 0], [1, 1, 0], [1, 1, 0]], 6 * Math.Log(2.0 / 9)
        },
        {
            "nearly separated", [[1, 1, 1, 1, 1, 1], [0, 0, -2, 0, 2, -3], [-2, -1, 0, -1, -100, 0]],
            [[26, 4], [1, 1], [1, 0], [1, 0], [2, 0], [1, 0]], double.NaN
        },
    };

    [Theory]
    [MemberData(nameof(FiniteMaxima))]
    public void AFiniteMaximumIsNeverDenied(string name, double[][] columns, int[][] rows, double logLikelihood)
    {
        ArgumentNullException.ThrowIfNull(columns);
        ArgumentNullException.ThrowIfNull(rows);
        var result = MultinomialLogit.Fit(Spec(columns, rows));
        if (result is CategoryResult.Regular { Fit: var fit })
        {
            if (!double.IsNaN(logLikelihood))
                Near(logLikelihood, fit.LogLikelihood);
            return;
        }

        var error = Failure(result).Error;
        Assert.True(error is CategoryFitError.NotConverged or CategoryFitError.InvalidSolution, $"{name}: {error}");
    }

    [Fact]
    public void AnExactSeparationOverTwoColumnsIsFound()
    {
        int[][] rows = [[0, 1, 0, 0, 1], [13, 11, 0, 1, 5], [0, 1, 0, 0, 0]];
        var result = MultinomialLogit.Fit(Spec([[1.1, 0.5, 1.7], [-1.2, 0, 0.7]], rows));
        Assert.Equal(CategoryFitError.Separated, Failure(result).Error);
    }

    [Fact]
    public void TwentyThousandSingleTrialsFitTheDefaultBudget() =>
        Assert.InRange(CategoryWorkspace.Estimate(20_000, 5, 10)!.Value, 1, CategoryFitOptions.DefaultMaxWorkspaceBytes);

    [Fact]
    public void AnUnclearDirectionIsNotSeparation()
    {
        // An exact calculation shows that a finite maximum exists. Rounding hides that from the size of a step alone.
        int[][] rows =
        [
            [15, 0, 0, 0, 0], [6, 0, 2, 1, 1], [10, 0, 1, 0, 0], [0, 0, 13, 0, 0], [17, 1, 1, 0, 0], [13, 0, 0, 0, 0],
            [2, 0, 8, 0, 1], [4, 0, 6, 0, 0], [0, 0, 10, 0, 1], [1, 0, 13, 0, 0], [0, 0, 0, 0, 11], [15, 2, 0, 0, 0],
            [17, 0, 0, 0, 0]
        ];
        var design = new DesignMatrixBuilder().Intercept()
            .Continuous<double>("x1",
            [
                0.10979715600134665, -0.48306662378975496, 0.897697537158475, -100000000, 0.7524964873457778,
                -0.16173739599144898, -0.39204765734823777, -0.5872018894121059, -0.9692014613976709,
                -0.7573021677123859, 0.3466864979577653, -0.27791153792194623, 0.5249780451529558
            ])
            .Continuous<double>("x2",
            [
                -0.0017292336568838218, -0.8860950022405456, -0.13398545474465262, 0.561591846664246,
                0.9794120145865772, 0.4666158563767633, 0.5709073029323048, 0.5500366993015804, -0.42526120572595916,
                0.9149562296992895, -10000000000000000, 0.45676946335321733, 0.010795952291598576
            ])
            .Continuous<double>("x3",
            [
                -0.21408421230226948, 0.0802147346922264, -0.5843859750704774, 0.981339902608348, -0.3526706124435508,
                -0.657871580523379, 0.8421409688154893, 0.48105563478593516, 0.6431730434499556, 0.9528880296055637,
                -0.1549168262420766, -0.7414441722172518, -0.44346363909703845
            ]).Build();
        var result = MultinomialLogit.Fit(CategoricalResponseSpec.Create(Classes(5), Response.Multinomial(rows), design));
        if (result is CategoryResult.Failure failure)
            Assert.NotEqual(CategoryFitError.Separated, failure.Error);
    }

    [Fact]
    public void AnInaccurateSolutionIsRefused()
    {
        // At this distance the solver settles with an error of 2e-4 in the score equations.
        int[][] rows = [[1, 0, 47], [0, 31, 17], [1, 26, 27], [2, 20, 15], [2, 26, 23]];
        var design = new DesignMatrixBuilder().Continuous<double>("x",
            [1e13, -0.8450033906125479, 0.11458039615050919, 0.016388732481928958, -0.05177535538178657]).Build();
        var failure = Failure(MultinomialLogit.Fit(CategoricalResponseSpec.Create(Classes(3), Response.Multinomial(rows), design)));
        Assert.Equal(CategoryFitError.InvalidSolution, failure.Error);
        Assert.InRange(failure.MaximumScaledScoreError!.Value, 1e-6, 1);
    }

    [Fact]
    public void TheScoreCheckFindsAnErrorOfOneClass()
    {
        // The column is 2 and 4, so the scale is 4. An excess of one in the first profile gives 0.5 for the first class, over
        // sizes of 0.5 * (3 + 2) + 1 * (1 + 1) = 4.5. The second class has 0.5 over 0.5 * (4 + 5) + 1 * (3 + 3) = 10.5.
        var design = new DesignMatrixBuilder().Continuous<double>("x", [2, 4]).Build();
        var spec = CategoricalResponseSpec.Create(Classes(2), Response.Multinomial([[3, 4], [1, 3]]), design);
        Near(0.5 / 4.5, CategoryFit.ScoreError(spec, [0, 1], [1, -1, 0, 0], [2, 5, 1, 3]));
        Assert.Equal(0, CategoryFit.ScoreError(spec, [0, 1], [0, 0, 0, 0], [3, 4, 1, 3]));
    }

    [Theory]
    [InlineData(1e-200)]
    [InlineData(1e200)]
    public void TheUnitsOfAPredictorDoNotMatter(double unit)
    {
        double[] x = [0, 1, 2, 3];
        var response = Response.Multinomial([[4, 2], [3, 4], [2, 5], [1, 2]]);
        var fit = Regular(MultinomialLogit.Fit(CategoricalResponseSpec.Create(Classes(2), response, Line(x))));
        var scaled = Regular(MultinomialLogit.Fit(CategoricalResponseSpec.Create(Classes(2), response,
            Line(Array.ConvertAll(x, value => value * unit)))));
        AllNear(fit.Probabilities, scaled.Probabilities);
        Near(fit.GetCoefficients(1)[1], scaled.GetCoefficients(1)[1] * unit);
    }

    [Fact]
    public void AProfileWithNoTrialsKeepsItsRowAndHasNoProbabilities()
    {
        var spec = Read(ReferenceFile.Find(References.GetProperty("cases"), "continuous"));
        var fit = Regular(MultinomialLogit.Fit(spec));
        Assert.Equal(0, spec.Response.Trials[4]);
        Assert.All(fit.Probabilities.Slice(16, 4).ToArray(), value => Assert.True(double.IsNaN(value)));
        Assert.Equal([0, 0, 0, 0], fit.FittedCounts.Slice(16, 4).ToArray());
        Assert.Equal(44, fit.Probabilities.ToArray().Count(double.IsFinite));

        var empty = CategoricalResponseSpec.Create(Classes(2), Response.Multinomial([[0, 0], [0, 0]]), Line([0, 1]));
        Assert.Equal(CategoryFitError.NoTrials, Failure(MultinomialLogit.Fit(empty)).Error);
    }

    [Fact]
    public void AnUnobservedClassIsNamedWhenTheDesignContainsAConstant()
    {
        var response = Response.Multinomial([[3, 4, 0], [5, 2, 0], [1, 6, 0]]);
        var failure = Failure(MultinomialLogit.Fit(CategoricalResponseSpec.Create(Classes(3), response, Line([0, 1, 2]))));
        Assert.Equal((CategoryFitError.MissingClass, 2), (failure.Error, failure.MissingClass));

        // The first of two unobserved classes is the one reported.
        failure = Failure(MultinomialLogit.Fit(CategoricalResponseSpec.Create(Classes(4),
            Response.Multinomial([[3, 0, 2, 0], [1, 0, 4, 0]]), Line([0, 1]))));
        Assert.Equal((CategoryFitError.MissingClass, 1), (failure.Error, failure.MissingClass));

        // A distant profile does not hide the constant.
        foreach (var distance in new[] { 1000, 1e8, 1e200 })
        {
            failure = Failure(MultinomialLogit.Fit(CategoricalResponseSpec.Create(Classes(3),
                Response.Multinomial([[3, 4, 0], [5, 2, 0], [1, 6, 0], [2, 3, 0]]), Line([0, 1, 2, distance]))));
            Assert.Equal((CategoryFitError.MissingClass, 2), (failure.Error, failure.MissingClass));
        }

        // An indicator for each group adds up to a constant without an intercept.
        var groups = new DesignMatrixBuilder(3).Continuous<double>("a", [1, 1, 0]).Continuous<double>("b", [0, 0, 1]).Build();
        failure = Failure(MultinomialLogit.Fit(CategoricalResponseSpec.Create(Classes(3), response, groups)));
        Assert.Equal((CategoryFitError.MissingClass, 2), (failure.Error, failure.MissingClass));
    }

    [Theory]
    // Each class has a range of its own.
    [InlineData(new[] { 4, 0, 0, 3, 0, 0, 0, 5, 0, 0, 2, 0, 0, 0, 6, 0, 0, 1 })]
    // Only the third class is apart, in the last two profiles, and the other two overlap.
    [InlineData(new[] { 4, 2, 0, 3, 4, 0, 2, 5, 0, 1, 2, 0, 0, 0, 6, 0, 0, 1 })]
    // The third class appears only at the largest value, beside the others.
    [InlineData(new[] { 4, 2, 0, 3, 4, 0, 2, 5, 0, 1, 2, 0, 3, 2, 0, 2, 1, 1 })]
    public void SeparationIsReportedAtAnyOriginOfThePredictor(int[] counts)
    {
        ArgumentNullException.ThrowIfNull(counts);
        int[][] rows = [.. counts.Chunk(3)];
        foreach (var origin in new[] { 0, 2000.1, -1e6 })
        {
            double[] x = [.. Enumerable.Range(0, 6).Select(i => origin + (0.1 * i))];
            var spec = CategoricalResponseSpec.Create(Classes(3), Response.Multinomial(rows), Line(x));
            var failure = Failure(MultinomialLogit.Fit(spec));
            Assert.Equal(CategoryFitError.Separated, failure.Error);
            Assert.InRange(failure.Iterations, 1, 50);
        }
    }

    [Fact]
    public void ProfilesOnABoundaryStoredInBinaryAreStillSeparated()
    {
        // The first five profiles lie on 3x + z = 4300 in decimal, and hold every class. Binary numbers miss that line slightly.
        // The others lie on the side of their own classes.
        int[] steps = [-13, 4, 21, -27, 9, 16, -8, 2, -19, 28];
        int[] sides = [0, 0, 0, 0, 0, 3, -7, 12, -2, 9];
        int[][] rows = [[2, 1, 3], [1, 4, 2], [3, 2, 2], [4, 1, 1], [2, 3, 1], [4, 0, 0], [0, 2, 3], [1, 0, 0], [0, 4, 1], [3, 0, 0]];
        var design = new DesignMatrixBuilder().Intercept()
            .Continuous<double>("x", Array.ConvertAll(steps, a => (10000 + a) / 10.0))
            .Continuous<double>("z", [.. steps.Zip(sides, (a, side) => (13000 - (3 * a) + (7 * side)) / 10.0)]).Build();
        var spec = CategoricalResponseSpec.Create(Classes(3), Response.Multinomial(rows), design);
        Assert.Equal(CategoryFitError.Separated, Failure(MultinomialLogit.Fit(spec)).Error);
    }

    [Theory]
    [InlineData(100)]
    [InlineData(1000)]
    public void AnObservationWithAVanishingProbabilityDoesNotHideTheMaximum(double outlier)
    {
        // The first class of the last profile was observed once, with a fitted probability below the normal numbers.
        double[] x = [-1, -0.5, 0, 0.5, 1, outlier];
        int[] successes = [450, 27_000, 500_000, 973_000, 999_550, 3];
        int[] trials = [1_000_000, 1_000_000, 1_000_000, 1_000_000, 1_000_000, 4];
        int[][] rows = [.. successes.Zip(trials, (y, n) => new[] { n - y, y })];
        var fit = Regular(MultinomialLogit.Fit(CategoricalResponseSpec.Create(Classes(2), Response.Multinomial(rows), Line(x))));
        var grouped = new RegressionSpec(Line(x), Response.Binomial(successes, trials), Link.Logit);
        var logistic = GeneralizedLinearModel.FitBinomial(grouped, Token).GetFitOrThrow();
        AllNear(logistic.Coefficients.AsReadOnlySpan(), fit.GetCoefficients(1).AsReadOnlySpan());
        Near(logistic.Deviance, fit.Deviance);
        Near(logistic.LogLikelihood, fit.LogLikelihood);
        Assert.InRange(fit.Probabilities[10], 0, 1e-300);
        Assert.Equal(double.PositiveInfinity, fit.Pearson);
    }

    [Fact]
    public void SeparationIsFoundBesideADistantProfile()
    {
        // The first class appears only in the distant profile. The other two overlap.
        int[][] rows = [[0, 2, 1], [0, 3, 1], [0, 1, 2], [3, 1, 1]];
        var spec = CategoricalResponseSpec.Create(Classes(3), Response.Multinomial(rows), Line([0.2, 0.8, 0.5, -1000]));
        Assert.Equal(CategoryFitError.Separated, Failure(MultinomialLogit.Fit(spec)).Error);
    }

    [Fact]
    public void OneOpposingObservationMakesTheFitFinite()
    {
        // These are the counts of the last case above, with one more trial of the third class at the smallest value.
        int[][] rows = [[4, 2, 1], [3, 4, 0], [2, 5, 0], [1, 2, 0], [3, 2, 0], [2, 1, 1]];
        var fit = Regular(MultinomialLogit.Fit(CategoricalResponseSpec.Create(Classes(3), Response.Multinomial(rows),
            Line([0, 0.1, 0.2, 0.3, 0.4, 0.5]))));
        Near(2, fit.FittedCounts.ToArray().Where((_, cell) => cell % 3 == 2).Sum());
    }

    [Fact]
    public void ADependentColumnIsNamedEvenIfAnEmptyProfileHidesIt()
    {
        var response = Response.Multinomial([[3, 4], [5, 2], [1, 6], [0, 0]]);
        var design = new DesignMatrixBuilder().Intercept().Continuous<double>("x", [0, 1, 2, 3])
            .Continuous<double>("twice", [0, 2, 4, 7]).Build();
        var failure = Failure(MultinomialLogit.Fit(CategoricalResponseSpec.Create(Classes(2), response, design)));
        Assert.Equal(CategoryFitError.RankDeficient, failure.Error);
        Assert.Same(design.Schema.Columns[2], Assert.Single(failure.AliasedColumns));
    }

    [Fact]
    public void TheRankToleranceDecidesWhetherAColumnRepeatsAnother()
    {
        var design = new DesignMatrixBuilder().Continuous<double>("x", [0, 1, 2, 3])
            .Continuous<double>("nearly", [0, 1.001, 2, 3]).Build();
        var spec = CategoricalResponseSpec.Create(Classes(2), Response.Multinomial([[4, 2], [3, 4], [2, 5], [1, 2]]), design);
        Regular(MultinomialLogit.Fit(spec));
        var loose = new CategoryFitOptions { Counts = new CountFitOptions { RankTolerance = 0.01 } };
        var failure = Failure(MultinomialLogit.Fit(spec, loose, Token));
        Assert.Equal(CategoryFitError.RankDeficient, failure.Error);
        Assert.Same(design.Schema.Columns[1], Assert.Single(failure.AliasedColumns));

        // The solver also refuses columns that a very small tolerance lets through. It does not know which one to name.
        design = new DesignMatrixBuilder().Continuous<double>("x", [1, 2, 3, 5])
            .Continuous<double>("nearly", [1, 2, 3, double.BitIncrement(5)]).Build();
        spec = CategoricalResponseSpec.Create(Classes(2), Response.Multinomial([[4, 2], [3, 4], [2, 5], [1, 2]]), design);
        var strict = new CategoryFitOptions { Counts = new CountFitOptions { RankTolerance = 1e-17 } };
        failure = Failure(MultinomialLogit.Fit(spec, strict, Token));
        Assert.Equal(CategoryFitError.RankDeficient, failure.Error);
        Assert.Empty(failure.AliasedColumns);
    }

    [Fact]
    public void OtherFailuresAreReportedWithoutEstimates()
    {
        var response = Response.Multinomial([[3, 4], [5, 2], [1, 6]]);
        var spec = CategoricalResponseSpec.Create(Classes(2), response, Line([0, 1, 2]));
        var limited = Failure(MultinomialLogit.Fit(spec, new CategoryFitOptions { MaxWorkspaceBytes = 100 }, Token));
        Assert.Equal(CategoryFitError.WorkspaceLimit, limited.Error);
        Assert.True(limited.EstimatedWorkspaceBytes > 100);
        Assert.Null(CategoryWorkspace.Estimate(int.MaxValue, int.MaxValue, int.MaxValue));
        // Ten profiles, three classes and two columns make a weighted design of 30 by 4. Its share is 10 * 120 + 8 * 16 numbers,
        // that of the design 16 * 20 + 8 * 4 and that of the vectors 12 * 30 + 8 * 10 + 16 * 4 + 2 * 9.
        Assert.Equal(8 * (1328 + 352 + 522), CategoryWorkspace.Estimate(10, 3, 2));

        var stopped = Failure(MultinomialLogit.Fit(spec,
            new CategoryFitOptions { Counts = new CountFitOptions { MaxIterations = 1 } }, Token));
        Assert.Equal((CategoryFitError.NotConverged, 1), (stopped.Error, stopped.Iterations));

        var missing = CategoricalResponseSpec.Create(Classes(2), response, Line([0, double.NaN, 2]));
        Assert.Equal(CategoryFitError.MissingData, Failure(MultinomialLogit.Fit(missing)).Error);
    }

    [Fact]
    public void ArgumentsAreCheckedAndCancellationThrows()
    {
        var spec = CategoricalResponseSpec.Create(Classes(2), Response.Multinomial([[3, 4], [5, 2]]), Line([0, 1]));
        var other = CodingOptions.Treatment.With(TableAxis.Create<int>("other", [0, 1]), Coding.Treatment(1));
        Assert.Throws<ArgumentException>("options",
            () => MultinomialLogit.Fit(spec, new CategoryFitOptions { Coding = other }, Token));
        CategoryFitOptions[] outside =
        [
            new() { MaxWorkspaceBytes = 0 },
            new() { Counts = new CountFitOptions { MaxIterations = 0 } },
            new() { Counts = new CountFitOptions { Tolerance = 0 } },
            new() { Counts = new CountFitOptions { Tolerance = 1 } },
            new() { Counts = new CountFitOptions { RankTolerance = 1 } },
        ];
        foreach (var options in outside)
            Assert.Throws<ArgumentOutOfRangeException>(() => MultinomialLogit.Fit(spec, options, Token));
        var fit = Regular(MultinomialLogit.Fit(spec));
        Assert.Throws<ArgumentException>("key", () => fit.GetCoefficients(2));
        Assert.Throws<ArgumentException>(() => fit.GetCoefficients("0"));
        Assert.Throws<OperationCanceledException>(
            () => MultinomialLogit.Fit(spec, new CategoryFitOptions(), new CancellationToken(canceled: true)));
    }

    private static CategoricalResponseSpec Read(JsonElement source)
    {
        int[][] rows = [.. source.GetProperty("counts").EnumerateArray()
            .Select(row => row.EnumerateArray().Select(count => count.GetInt32()).ToArray())];
        var builder = new DesignMatrixBuilder(rows.Length);
        var column = 0;
        foreach (var values in source.GetProperty("columns").EnumerateArray())
            builder.Continuous<double>($"x{column++}", ReferenceFile.Doubles(values));
        return CategoricalResponseSpec.Create(Classes(rows[0].Length), Response.Multinomial(rows), builder.Build());
    }

    private static CategoricalResponseSpec Spec(double[][] columns, int[][] rows)
    {
        var builder = new DesignMatrixBuilder(rows.Length);
        for (var j = 0; j < columns.Length; j++)
            builder.Continuous<double>($"x{j}", columns[j]);
        return CategoricalResponseSpec.Create(Classes(rows[0].Length), Response.Multinomial(rows), builder.Build());
    }

    private static TableAxis Classes(int count) => TableAxis.Create<int>("class", [.. Enumerable.Range(0, count)]);

    private static TableAxis Axis(string name, int levels) => TableAxis.Create<int>(name, [.. Enumerable.Range(0, levels)]);

    private static DesignMatrix Line(double[] x) => new DesignMatrixBuilder().Intercept().Continuous<double>("x", x).Build();

    private static CategoryFit Regular(CategoryResult result) => Assert.IsType<CategoryResult.Regular>(result).Fit;

    private static TableFit Regular(TableFitResult result) => Assert.IsType<TableFitResult.Regular>(result).Fit;

    private static CategoryResult.Failure Failure(CategoryResult result) => Assert.IsType<CategoryResult.Failure>(result);

    private static void AllNear(ReadOnlySpan<double> expected, ReadOnlySpan<double> actual)
    {
        Assert.Equal(expected.Length, actual.Length);
        for (var i = 0; i < expected.Length; i++)
            Near(expected[i], actual[i]);
    }
}
