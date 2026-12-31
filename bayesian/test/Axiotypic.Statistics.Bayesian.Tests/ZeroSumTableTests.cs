// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;
using Axiotypic.DataFrames;
using Axiotypic.Numerics.RandomNumbers;
using Axiotypic.Statistics.Distributions;
using Axiotypic.Statistics.Modeling;
using static Axiotypic.Statistics.Bayesian.SavedPosteriorFiles;
using static Axiotypic.Statistics.Bayesian.ZeroSumEffectsTests;

namespace Axiotypic.Statistics.Bayesian;

public sealed class ZeroSumTableTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    // One reading for the first cell, two for the second, three for the third, one for the fourth and so on.
    private static Model Declare(int rows, int columns, Func<Model, Expr, Expr> table)
    {
        int[] cell = [.. Enumerable.Range(0, rows * columns).SelectMany(i => Enumerable.Repeat(i, 1 + (i % 3)))];
        var model = new Model();
        var average = model.Parameter("average", new Normal(0, 2));
        var scale = model.Parameter("scale", new HalfNormal(1));
        var mean = average + Functions.Gather(table(model, scale), cell);
        model.Observe("y", new Normal(mean, 0.8), [.. cell.Select((_, i) => Math.Cos(3.0 * i))]);
        return model;
    }

    private static Model Declare(int rows, int columns, ZeroSumCoordinates coordinates) => Declare(rows, columns, (model, scale) =>
        model.ZeroSumTable("table", scale, new Dimension("row", rows), new Dimension("column", columns), coordinates).Values);

    [Theory]
    [InlineData(2, 2, ZeroSumCoordinates.StandardNormal)]
    [InlineData(4, 6, ZeroSumCoordinates.StandardNormal)]
    [InlineData(30, 3, ZeroSumCoordinates.StandardNormal)]
    [InlineData(2, 2, ZeroSumCoordinates.EffectScale)]
    [InlineData(4, 6, ZeroSumCoordinates.EffectScale)]
    [InlineData(30, 3, ZeroSumCoordinates.EffectScale)]
    public void EveryRowAndEveryColumnAddsUpToZero(int rows, int columns, ZeroSumCoordinates coordinates)
    {
        var model = Declare(rows, columns, coordinates);
        ParameterDraws[] sources =
        [
            model.SamplePrior(1000, 3, Token),
            model.Sample(new NutsOptions(4) { Chains = 2, Warmup = 200, Draws = 250 }, cancellationToken: Token),
        ];
        foreach (var source in sources)
        {
            Assert.Equal(rows * columns, source["table"].Length);
            Assert.Equal((rows - 1) * (columns - 1), source[Sampled("table", coordinates)].Length);
            for (var chain = 0; chain < source.Chains; chain++)
            {
                for (var draw = 0; draw < source.Draws; draw++)
                {
                    var values = source.GetDraw(chain, draw);
                    double[] effects = [.. Enumerable.Range(0, rows * columns).Select(i => values["table", i])];
                    var limit = 1e-12 * effects.Max(Math.Abs);
                    Assert.True(limit > 0);
                    Assert.All(Enumerable.Range(0, rows),
                        row => Assert.InRange(effects.Skip(row * columns).Take(columns).Sum(), -limit, limit));
                    Assert.All(Enumerable.Range(0, columns),
                        column => Assert.InRange(effects.Where((_, i) => i % columns == column).Sum(), -limit, limit));
                }
            }
        }
    }

    // The products of two sets of orthonormal columns that each add up to zero, one for the rows and one for the columns.
    // They span the same space as the matrix of the library, so the densities agree where the tables do.
    [Theory]
    [InlineData(2, 2)]
    [InlineData(4, 6)]
    [InlineData(7, 3)]
    public void TheDensityEqualsThatOfAnotherMatrix(int rows, int columns)
    {
        var (left, right) = (Helmert(rows), Helmert(columns));
        var free = (rows - 1) * (columns - 1);
        var matrix = Tensor.CreateFromShape<double>([rows * columns, free]);
        for (var i = 0; i < rows * columns; i++)
        {
            for (var j = 0; j < free; j++)
            {
                matrix[i, j] = left[i / columns, j / (columns - 1)] * right[i % columns, j % (columns - 1)];
            }
        }

        var actual = Declare(rows, columns, ZeroSumCoordinates.StandardNormal).Compile();
        var expected = Declare(rows, columns, (m, scale) =>
        {
            var z = m.Parameter("z", new Normal(0, 1), new Dimension("column", free));
            return m.Deterministic("table", scale * Functions.Dot(matrix.AsReadOnlyTensorSpan(), z));
        }).Compile();
        foreach (var scale in new[] { 0.05, 0.7, 3 })
        {
            double[] position = [0.4, Math.Log(scale), .. Enumerable.Range(0, free).Select(j => Math.Sin(1 + (2.0 * j)))];
            var effects = EffectsAt(actual, position);

            // Each column has length one, so its product with the effects gives back the value that it multiplies.
            double[] other = [0.4, Math.Log(scale), .. Enumerable.Range(0, free)
                .Select(j => Enumerable.Range(0, rows * columns).Sum(i => matrix[i, j] * effects[i]) / scale)];
            Assert.All(EffectsAt(expected, other), (effect, i) => Assert.Equal(effect, effects[i], 1e-12));
            var gradient = new double[position.Length];
            Assert.Equal(expected.Evaluate(other, gradient), actual.Evaluate(position, gradient), 1e-10);
            GraphTests.CheckGradient(actual, position, 1e-6);
        }
    }

    // The values of one form are the scale times those of the other. The change of variables subtracts the logarithm of the
    // scale from the log density, once for each value.
    [Theory]
    [InlineData(2, 2)]
    [InlineData(4, 6)]
    [InlineData(7, 3)]
    public void BothFormsHaveTheSameDensityAfterTheChangeOfVariables(int rows, int columns)
    {
        var free = (rows - 1) * (columns - 1);
        var standard = Declare(rows, columns, ZeroSumCoordinates.StandardNormal).Compile();
        var scaled = Declare(rows, columns, ZeroSumCoordinates.EffectScale).Compile();
        foreach (var scale in new[] { 0.05, 0.7, 3 })
        {
            double[] z = [.. Enumerable.Range(0, free).Select(j => Math.Sin(1 + (2.0 * j)))];
            double[] first = [0.4, Math.Log(scale), .. z];
            double[] second = [0.4, Math.Log(scale), .. z.Select(value => scale * value)];
            var effects = EffectsAt(standard, first);
            Assert.All(EffectsAt(scaled, second), (effect, i) => Assert.Equal(effects[i], effect, 1e-12));
            var gradient = new double[first.Length];
            Assert.Equal(standard.Evaluate(first, gradient) - (free * Math.Log(scale)), scaled.Evaluate(second, gradient), 1e-10);
            GraphTests.CheckGradient(scaled, second, 1e-6);
        }
    }

    // The mean of each effect is zero, so the average product of two effects estimates their covariance. For normal values
    // with covariance C, one product has variance C[i, i] C[j, j] + C[i, j]².
    [Theory]
    [InlineData(2, 2, 0.5, false, ZeroSumCoordinates.StandardNormal)]
    [InlineData(4, 6, 2, false, ZeroSumCoordinates.StandardNormal)]
    [InlineData(4, 6, 2, true, ZeroSumCoordinates.StandardNormal)]
    [InlineData(2, 2, 0.5, false, ZeroSumCoordinates.EffectScale)]
    [InlineData(4, 6, 2, false, ZeroSumCoordinates.EffectScale)]
    [InlineData(4, 6, 2, true, ZeroSumCoordinates.EffectScale)]
    public void PriorDrawsHaveTheDocumentedCovariance(int rows, int columns, double standardDeviation, bool perEffect,
        ZeroSumCoordinates coordinates)
    {
        const int Draws = 40_000;

        // This factor gives each effect the standard deviation.
        var factor = perEffect ? Math.Sqrt(rows * columns / ((rows - 1.0) * (columns - 1))) : 1;
        var model = new Model();
        model.ZeroSumTable("table", standardDeviation * factor, new Dimension("row", rows), new Dimension("column", columns),
            coordinates);
        var draws = model.SamplePrior(Draws, 1596, Token)["table"];
        double[][] values = [.. Enumerable.Range(0, rows * columns).Select(i => draws.Draws(i).ToArray())];
        var square = standardDeviation * standardDeviation * factor * factor;
        var variance = perEffect ? standardDeviation * standardDeviation : square * (1 - (1.0 / rows)) * (1 - (1.0 / columns));
        var limit = 5 * Math.Sqrt(variance / Draws);
        for (var i = 0; i < values.Length; i++)
        {
            Assert.InRange(values[i].Average(), -limit, limit);
            for (var j = 0; j <= i; j++)
            {
                var expected = (i / columns == j / columns, i % columns == j % columns) switch
                {
                    (true, true) => variance,
                    (true, false) => -square * (1 - (1.0 / rows)) / columns,
                    (false, true) => -square * (1 - (1.0 / columns)) / rows,
                    _ => square / (rows * columns),
                };
                var error = Math.Sqrt(((variance * variance) + (expected * expected)) / Draws);
                Assert.InRange(TensorPrimitives.Dot(values[i], values[j]) / Draws, expected - (5 * error), expected + (5 * error));
            }
        }
    }

    // With two readings in every cell, the data on the average, the rows, the columns and the table separate. Each then has a
    // normal posterior that a hand calculation gives.
    [Theory]
    [InlineData(ZeroSumCoordinates.StandardNormal)]
    [InlineData(ZeroSumCoordinates.EffectScale)]
    public void TheTableIsWhatTheEffectsOfTheRowsAndTheColumnsLeaveOut(ZeroSumCoordinates coordinates)
    {
        string[] year = ["first", "first", "first", "second", "second", "second"];
        string[] age = ["young", "middle", "old", "young", "middle", "old"];
        double[] y = [2, 5, 9, 4, 6, 1, 4, 7, 11, 6, 10, 1];

        // The cell means are 3, 6, 10 and 5, 8, 1. The rows then average 19/3 and 14/3, the columns 4, 7 and 5.5.
        double[] left = [-1.0 - (5 / 6.0), -1.0 - (5 / 6.0), 4.5 - (5 / 6.0), 1.0 + (5 / 6.0), 1.0 + (5 / 6.0), -4.5 + (5 / 6.0)];
        var years = GroupIndex.Create(Series.Create([.. year, .. year], name: "year"), ["first", "second"]);
        var ages = GroupIndex.Create(Series.Create([.. age, .. age], name: "age"), ["young", "middle", "old"]);
        var model = new Model();
        var average = model.Parameter("average", new Normal(0, 10));
        var yearEffect = model.ZeroSumEffects("year", 2, Dimension.ForGroups(years));
        var ageEffect = model.ZeroSumEffects("age", 2, Dimension.ForGroups(ages));
        var both = model.ZeroSumTable("both", 1.5, Dimension.ForGroups(years), Dimension.ForGroups(ages), coordinates);
        model.Observe("y", new Normal(average + yearEffect[years] + ageEffect[ages] + both[years, ages], 1.2), y);
        var fit = model.Sample(new NutsOptions(17), cancellationToken: Token);
        var check = fit.CheckSampling();
        Assert.True(check.Passed, check.ToString());

        // Two readings per cell give its mean the variance 0.72, against 2.25 for the scale.
        const double Weight = 2.25 / (2.25 + 0.72);
        var standardDeviation = Math.Sqrt(Weight * 0.72 * (1 - (1 / 2.0)) * (1 - (1 / 3.0)));
        for (var i = 0; i < left.Length; i++)
        {
            var actual = fit["both"].Summary(i, 0.95, Token);
            Assert.InRange(actual.Mean - (Weight * left[i]), -5 * actual.MonteCarloStandardError, 5 * actual.MonteCarloStandardError);
            Assert.InRange(actual.StandardDeviation / standardDeviation, 0.9, 1.1);
        }
    }

    [Theory]
    [InlineData(ZeroSumCoordinates.StandardNormal)]
    [InlineData(ZeroSumCoordinates.EffectScale)]
    public void ALookupGivesTheCellOfEachRow(ZeroSumCoordinates coordinates)
    {
        var years = GroupIndex.Create(Series.Create([2024, 2023, 2024, 2024], name: "year"), [2023, 2024]);
        var ages = GroupIndex.Create(Series.Create(["old", "young", "young", "middle"], name: "age"), ["young", "middle", "old"]);
        var (rows, columns) = (Dimension.ForGroups(years), Dimension.ForGroups(ages));
        var model = new Model();
        var table = model.Scope("survey").ZeroSumTable("both", 1, rows, columns, coordinates);
        Assert.Same(rows, table.Rows);
        Assert.Same(columns, table.Columns);
        Assert.Equal(6, table.Values.Length);
        model.Deterministic("groups", table[years, ages]);
        model.Deterministic("map", table[years.Map([2023]), ages.Map(["old"])]);
        model.Deterministic("positions", table[[1, 0], [0, 2]]);
        model.Deterministic("cell", table[1, 2]);
        Assert.Equal([Sampled("survey.both", coordinates)], model.Compile().Parameters.Select(p => p.Name));
        var draws = model.SamplePrior(20, 5, Token);
        Check("groups", 5, 0, 3, 4);
        Check("map", 2);
        Check("positions", 3, 2);
        Check("cell", 5);
        Assert.Equal(["survey.both[2023, young]", "survey.both[2023, middle]", "survey.both[2023, old]",
            "survey.both[2024, young]", "survey.both[2024, middle]", "survey.both[2024, old]"],
            Enumerable.Range(0, 6).Select(i => draws["survey.both"].Summary(i, 0.95, Token).Name));

        void Check(string name, params int[] cells)
        {
            Assert.Equal(cells.Length, draws[name].Length);
            Assert.All(cells, (cell, i) => Assert.Equal(draws["survey.both"].Draws(cell), draws[name].Draws(i)));
        }
    }

    [Fact]
    public void ALookupThatDoesNotFitTheTableIsRefused()
    {
        var years = GroupIndex.Create(Series.Create(["a", "b"], name: "year"), ["a", "b"]);
        var ages = GroupIndex.Create(Series.Create(["a", "b"], name: "age"), ["a", "b"]);
        var model = new Model();
        var table = model.ZeroSumTable("table", 1, Dimension.ForGroups(years), Dimension.ForGroups(ages));

        // The two groupings have the same keys, so only their identity shows that these are the wrong way round.
        Assert.Throws<ArgumentException>("rows", () => table[ages, years]);
        Assert.Throws<ArgumentException>("columns", () => table[years, years]);
        Assert.Throws<ArgumentException>("columns", () => table[years, ages.Map(["a"])]);
        Assert.Throws<ArgumentNullException>("rows", () => table[null!, ages]);
        Assert.Throws<ArgumentNullException>("columns", () => table[years, null!]);
        Assert.Throws<ArgumentException>("columns", () => table[[0, 1], [0]]);
        Assert.Throws<ArgumentOutOfRangeException>("rows", () => table[[], []]);
        Assert.Throws<ArgumentOutOfRangeException>("rows", () => table[[2], [0]]);
        Assert.Throws<ArgumentOutOfRangeException>("columns", () => table[[0], [-1]]);
        Assert.Throws<ArgumentOutOfRangeException>("row", () => table[-1, 0]);
        Assert.Throws<ArgumentOutOfRangeException>("column", () => table[0, 2]);

        // One axis without groups needs positions.
        var mixed = model.ZeroSumTable("mixed", 1, Dimension.ForGroups(years), new Dimension("wave", 3));
        Assert.Throws<ArgumentException>("columns", () => mixed[years, ages]);
        Assert.Equal(2, mixed[years.Codes, [2, 0]].Length);
    }

    [Fact]
    public void EveryCellHasItsOwnName()
    {
        Assert.Equal(["0, 0", "0, 1", "0, 2", "1, 0", "1, 1", "1, 2"], Names(new Dimension("row", 2), new Dimension("column", 3)));
        Assert.Equal(["x, 0", "x, 1", "y, 0", "y, 1"], Names(new Dimension("row", ["x", "y"]), new Dimension("column", 2)));
        Assert.Equal(["1,5, a", "1,5, b", "2, a", "2, b"],
            Names(new Dimension("row", ["1,5", "2"]), new Dimension("column", ["a", "b"])));

        // Without the backslashes, the first and the last of these would both be "a, b, c".
        Assert.Equal([@"a, b\, c", "a, c", @"a\, b, b\, c", @"a\, b, c"],
            Names(new Dimension("row", ["a", "a, b"]), new Dimension("column", ["b, c", "c"])));
        Assert.Equal([@"a\\, b\, c", @"a\\, c", @"a\\\, b, b\, c", @"a\\\, b, c"],
            Names(new Dimension("row", [@"a\", @"a\, b"]), new Dimension("column", ["b, c", "c"])));

        static IReadOnlyList<string>? Names(Dimension rows, Dimension columns)
        {
            var model = new Model();
            model.ZeroSumTable("table", 1, rows, columns);
            return model.SamplePrior(1, 1, Token)["table"].Dimension?.ElementNames;
        }
    }

    [Theory]
    [InlineData(ZeroSumCoordinates.StandardNormal)]
    [InlineData(ZeroSumCoordinates.EffectScale)]
    public void AReloadedPosteriorPredictsAtTheFittedCells(ZeroSumCoordinates coordinates)
    {
        var fit = Fit(Declare());
        var loaded = Reload(fit);
        Assert.Equal(["average", "year.z", "age.z", "scale", Sampled("year and age", coordinates), "year", "age", "year and age"],
            loaded.Variables.Select(v => v.Name));
        Assert.Equal("year and age[2024, middle]", loaded["year and age"].Summary(4, 0.95, Token).Name);
        Assert.Equal(fit["year and age"].Draws(), loaded["year and age"].Draws());
        var means = Declare().PredictExpectedResponse(loaded, Token)["next"];
        for (var chain = 0; chain < loaded.Chains; chain++)
        {
            for (var draw = 0; draw < loaded.Draws; draw++)
            {
                var values = loaded.GetDraw(chain, draw);
                var expected = values["average"] + values["year", 1] + values["age", 2] + values["year and age", 5];
                Assert.Equal(expected, means.Draws(0)[(chain * loaded.Draws) + draw], 12);
            }
        }

        // The example in the guide.
        Model Declare()
        {
            int[] year = [2023, 2023, 2023, 2024, 2024, 2024];
            string[] age = ["young", "middle", "old", "young", "middle", "old"];
            var years = GroupIndex.Create(Series.Create(year, name: "year"), levels: [2023, 2024]);
            var ages = GroupIndex.Create(Series.Create(age, name: "age"), levels: ["young", "middle", "old"]);
            var (byYear, byAge) = (Dimension.ForGroups(years), Dimension.ForGroups(ages));

            var model = new Model();
            var average = model.Parameter("average", new Normal(0, 5));
            var yearEffect = model.ZeroSumEffects("year", 1, byYear);
            var ageEffect = model.ZeroSumEffects("age", 1, byAge);
            var scale = model.Parameter("scale", new HalfNormal(1));
            var both = model.ZeroSumTable("year and age", scale, byYear, byAge, coordinates);
            var mean = average + yearEffect[years] + ageEffect[ages] + both[years, ages];
            model.Observe("y", new Normal(mean, 0.5), [2.1, 3.4, 2.9, 1.8, 3.9, 4.2]);

            var (nextYear, nextAge) = (years.Map([2024]), ages.Map(["old"]));
            var next = average + yearEffect[nextYear] + ageEffect[nextAge] + both[nextYear, nextAge];
            model.Outcome("next", new Normal(next, 0.5), 1);
            return model;
        }
    }

    [Theory]
    [InlineData(ZeroSumCoordinates.StandardNormal)]
    [InlineData(ZeroSumCoordinates.EffectScale)]
    public void SavedDrawsGiveNewCalculationsOfTheEffects(ZeroSumCoordinates coordinates)
    {
        var loaded = Reload(Fit(Declare(out _)));
        var model = Declare(out var table);
        var difference = model.Calculate(loaded, "difference", table[1, 2] - table[0, 2], cancellationToken: Token);
        var copy = model.Calculate(loaded, "copy", table.Values, cancellationToken: Token);
        for (var chain = 0; chain < loaded.Chains; chain++)
        {
            for (var draw = 0; draw < loaded.Draws; draw++)
            {
                var index = (chain * loaded.Draws) + draw;
                var values = loaded.GetDraw(chain, draw);
                Assert.Equal(values["table", 5] - values["table", 2], difference.Draws(0)[index], 12);
                for (var i = 0; i < copy.Length; i++)
                {
                    Assert.Equal(values["table", i], copy.Draws(i)[index], 12);
                }
            }
        }

        Model Declare(out TableExpr table)
        {
            TableExpr? declared = null;
            var model = ZeroSumTableTests.Declare(2, 3, (m, scale) => (declared = m.ZeroSumTable("table", scale,
                new Dimension("row", 2), new Dimension("column", 3), coordinates)).Values);
            table = declared!;
            return model;
        }
    }

    // Nothing else observes the cell of the first row, so the refit reads only some cells of the table.
    [Theory]
    [InlineData(ZeroSumCoordinates.StandardNormal)]
    [InlineData(ZeroSumCoordinates.EffectScale)]
    public void ARefitWithoutARowEqualsAModelOfTheOtherRows(ZeroSumCoordinates coordinates)
    {
        int[] row = [1, 0, 0, 0, 1, 1, 0, 1];
        int[] column = [2, 0, 1, 2, 0, 1, 0, 1];
        double[] y = [0.3, -1.1, 0.8, 0.2, 1.4, -0.6, -0.9, 0.1];
        var model = Declare(row, column, y);
        var score = model.LogLikelihood(Fit(model), "y", Token).Loo(Token);
        for (var left = 0; left < 2; left++)
        {
            int[] kept = [.. Enumerable.Range(0, y.Length).Where(i => i != left)];
            var refit = model.LeaveOut(score, left, HeldOutInputs.KeepAsFitted).Training;
            var byHand = Declare([.. kept.Select(i => row[i])], [.. kept.Select(i => column[i])], [.. kept.Select(i => y[i])])
                .Compile();
            var position = Enumerable.Range(0, byHand.CoordinateCount).Select(i => Math.Sin(1 + (2.3 * i))).ToArray();
            var (expected, actual) = (new double[position.Length], new double[refit.CoordinateCount]);
            Assert.Equal(byHand.Evaluate(position, expected), refit.Evaluate(position, actual), 1e-12);
            for (var i = 0; i < expected.Length; i++)
            {
                Assert.Equal(expected[i], actual[i], 1e-12);
            }
        }

        Model Declare(int[] rows, int[] columns, double[] observed)
        {
            var target = new Model();
            var average = target.Parameter("average", new Normal(0, 2));
            var scale = target.Parameter("scale", new HalfNormal(1));
            var table = target.ZeroSumTable("table", scale, new Dimension("row", 2), new Dimension("column", 3), coordinates);
            target.Observe("y", new Normal(average + table[rows, columns], 0.8), observed);
            return target;
        }
    }

    // The sampled values belong to no cell, so only the effects show which rows and columns the draws in a file belong to.
    [Theory]
    [InlineData(true, ZeroSumCoordinates.StandardNormal)]
    [InlineData(false, ZeroSumCoordinates.StandardNormal)]
    [InlineData(true, ZeroSumCoordinates.EffectScale)]
    [InlineData(false, ZeroSumCoordinates.EffectScale)]
    public void AReloadedPosteriorNeedsTheSameTableInTheSameForm(bool grouped, ZeroSumCoordinates coordinates)
    {
        string[] rows = ["A", "B"];
        string[] columns = ["x", "y", "z"];
        var loaded = Reload(Fit(Declare(rows, columns, coordinates)));
        Declare(rows, columns, coordinates).PredictExpectedResponse(loaded, Token);
        foreach (var (otherRows, otherColumns) in new (string[], string[])[]
            { (["B", "A"], columns), (rows, ["x", "z", "y"]), (["A", "C"], columns), (columns, rows) })
        {
            var error = Assert.Throws<ArgumentException>(
                () => Declare(otherRows, otherColumns, coordinates).PredictExpectedResponse(loaded, Token));
            Assert.Contains("'table' have other names", error.Message, StringComparison.Ordinal);
        }

        var form = coordinates == ZeroSumCoordinates.StandardNormal ? ZeroSumCoordinates.EffectScale : ZeroSumCoordinates.StandardNormal;
        Assert.Contains($"'{Sampled("table", form)}' where the file has '{Sampled("table", coordinates)}'",
            Assert.Throws<ArgumentException>(() => Declare(rows, columns, form).PredictExpectedResponse(loaded, Token)).Message,
            StringComparison.Ordinal);

        Model Declare(string[] left, string[] right, ZeroSumCoordinates form)
        {
            var model = new Model();
            var table = model.ZeroSumTable("table", 2, Create("row", left), Create("column", right), form);
            model.Observe("y", new Normal(table.Values, 1), [-3, 0, 3, 2, 1, -4]);
            model.Outcome("next", new Normal(table[0, 1], 1), 1);
            return model;
        }

        Dimension Create(string name, string[] levels) => grouped
            ? Dimension.ForGroups(GroupIndex.Create(Series.Create(levels, name: name), levels)) : new Dimension(name, levels);
    }

    // The scale is x + 1. A negative one would only change the signs, so nothing but the check refuses it.
    [Theory]
    [InlineData(ZeroSumCoordinates.StandardNormal)]
    [InlineData(ZeroSumCoordinates.EffectScale)]
    public void ACalculatedScaleMustBePositive(ZeroSumCoordinates coordinates)
    {
        var (model, _, table) = Declare();
        CheckRejection(model.Compile());
        model.Outcome("next", new Normal(table.Values, 1), 6);
        CheckRejection(model.Compile());
        model.Observe("y", new Normal(table.Values, 1), [1, 2, 3, 4, 5, 6]);
        CheckRejection(model.Compile());
        Assert.Throws<ArithmeticException>(() => model.SamplePrior(200, 1, Token));

        // A best fit leaves the priors out. The data settle x here, and an observation of -2 would put the scale at -1.
        Assert.Equal(1, Assert.IsType<BestFit>(FindBestFit(1).Value)["x"].Value, 1e-6);
        Assert.IsType<SearchStopped>(FindBestFit(-2).Value);

        BestFitResult FindBestFit(double observed)
        {
            var (fitted, x, effects) = Declare();
            fitted.Observe("measured", new Normal(x, 1), [observed]);
            fitted.Observe("y", new Normal(effects.Values, 1), [-1, 0, 1, 1, 0, -1]);
            return fitted.FindBestFit(new BestFitOptions(1) { Searches = 1 }, [[0, 0, 0]], Token);
        }

        (Model Model, Expr X, TableExpr Table) Declare()
        {
            var created = new Model();
            var x = created.Parameter("x", new Normal(0, 1));
            return (created, x, created.ZeroSumTable("table", x + 1, new Dimension("row", 2), new Dimension("column", 3), coordinates));
        }

        static void CheckRejection(CompiledModel compiled)
        {
            GraphTests.CheckGradient(compiled, [0.25, 0.5, -1]);
            var gradient = new double[3];
            Assert.Equal(double.NegativeInfinity, compiled.Evaluate([-1, 0.5, -1], gradient));
            Assert.Equal(double.NegativeInfinity, compiled.Evaluate([-1.5, 0.5, -1], gradient));
        }
    }

    // Every effect depends on several of the sampled values, or shares its only one, so no value can stand for a new group.
    [Theory]
    [InlineData(2, 2, ZeroSumCoordinates.StandardNormal)]
    [InlineData(4, 6, ZeroSumCoordinates.StandardNormal)]
    [InlineData(2, 2, ZeroSumCoordinates.EffectScale)]
    [InlineData(4, 6, ZeroSumCoordinates.EffectScale)]
    public void AnAverageOverANewGroupIsRefused(int rows, int columns, ZeroSumCoordinates coordinates)
    {
        var model = Declare(rows, columns, coordinates);
        var fit = Fit(model);
        Assert.Throws<ArgumentException>("averageOver", () => model.LogLikelihood(fit, "y", "table", Token));
        Assert.Throws<ArgumentException>("averageOver",
            () => model.LogLikelihood(fit, "y", Sampled("table", coordinates), Token));
    }

    [Fact]
    public void AnInvalidCallLeavesTheModelUnchanged()
    {
        var model = new Model();
        var (rows, columns, one) = (new Dimension("row", 2), new Dimension("column", 3), new Dimension("one", 1));
        var vector = model.Parameter("vector", new HalfNormal(1), columns);
        model.Parameter("taken.z", new Normal(0, 1));
        var foreign = new Model().Parameter("scale", new HalfNormal(1));
        Assert.Throws<ArgumentNullException>("name", () => model.ZeroSumTable(null!, 1, rows, columns));
        Assert.Throws<ArgumentException>("name", () => model.ZeroSumTable(" ", 1, rows, columns));
        Assert.Throws<ArgumentException>("name", () => model.ZeroSumTable("vector", 1, rows, columns));
        Assert.Throws<ArgumentException>("name", () => model.ZeroSumTable("taken", 1, rows, columns));
        Assert.Throws<ArgumentException>("name", () => model.Root.ZeroSumTable("a.b", 1, rows, columns));
        Assert.Throws<ArgumentNullException>("scale", () => model.ZeroSumTable("table", (Expr)null!, rows, columns));
        Assert.Throws<ArgumentException>("scale", () => model.ZeroSumTable("table", vector, rows, columns));
        Assert.Throws<ArgumentException>("scale", () => model.ZeroSumTable("table", foreign, rows, columns));
        Assert.Throws<ArgumentOutOfRangeException>("scale", () => model.ZeroSumTable("table", 0, rows, columns));
        Assert.Throws<ArgumentOutOfRangeException>("scale", () => model.ZeroSumTable("table", double.NaN, rows, columns));
        Assert.Throws<ArgumentNullException>("rows", () => model.ZeroSumTable("table", 1, null!, columns));
        Assert.Throws<ArgumentNullException>("columns", () => model.ZeroSumTable("table", 1, rows, null!));
        Assert.Throws<ArgumentException>("rows", () => model.ZeroSumTable("table", 1, one, columns));
        Assert.Throws<ArgumentException>("columns", () => model.ZeroSumTable("table", 1, rows, one));
        Assert.Throws<ArgumentOutOfRangeException>("coordinates",
            () => model.ZeroSumTable("table", 1, rows, columns, (ZeroSumCoordinates)2));
        Assert.Throws<OverflowException>(
            () => model.ZeroSumTable("table", 1, new Dimension("row", 50_000), new Dimension("column", 50_000)));
        Assert.Equal(["vector", "taken.z"], model.Compile().Parameters.Select(p => p.Name));

        // The failed calls leave the name free.
        model.ZeroSumTable("table", 1, rows, columns);
    }

    // Both forms have the same posterior, so the difference between two means is only Monte Carlo error.
    [Fact]
    [Trait("Tier", "Slow")]
    public void BothFormsGiveTheSamePosterior()
    {
        var fits = new[] { ZeroSumCoordinates.StandardNormal, ZeroSumCoordinates.EffectScale }.Select((coordinates, i) =>
        {
            var fit = Simulated(4, 6, 8, 1728, coordinates).Sample(
                new NutsOptions((ulong)(35 + i)) { Warmup = 1000, Draws = 4000, TargetAcceptance = 0.95 }, cancellationToken: Token);
            var check = fit.CheckSampling();
            Assert.True(check.Passed, $"{coordinates}. {check}");
            return fit;
        }).ToArray();
        foreach (var name in new[] { "average", "scale", "table" })
        {
            for (var i = 0; i < fits[0][name].Length; i++)
            {
                var left = fits[0][name].Summary(i, 0.95, Token);
                var right = fits[1][name].Summary(i, 0.95, Token);
                var error = Math.Sqrt(Math.Pow(left.MonteCarloStandardError, 2) + Math.Pow(right.MonteCarloStandardError, 2));
                Assert.True(Math.Abs(left.Mean - right.Mean) <= 5 * error, $"{left} {right}");
            }
        }
    }

    // One dataset can fail on one platform and pass on another, so the limit is for the total. The standard normal form
    // fails far more of these fits.
    [Fact]
    [Trait("Tier", "Slow")]
    public void TheEffectScalePassesTheChecksWithManyRowsPerCell()
    {
        var failed = new string?[20];
        Parallel.For(0, failed.Length, new ParallelOptions { CancellationToken = Token }, i =>
        {
            var check = Simulated(4, 6, 16, (ulong)i, ZeroSumCoordinates.EffectScale)
                .Sample(new NutsOptions((ulong)i) { MaxDegreeOfParallelism = 1 }, cancellationToken: Token).CheckSampling();
            failed[i] = check.Passed ? null : $"Dataset {i}. {check}";
        });
        Assert.True(failed.Count(f => f is not null) <= 2, string.Join(Environment.NewLine, failed.Where(f => f is not null)));
    }

    // Readings around 2, with a standard deviation of 1 between rows, between columns, between cells and within a cell.
    private static Model Simulated(int rows, int columns, int readings, ulong seed, ZeroSumCoordinates coordinates)
    {
        var rng = new Philox((1_596UL << 32) | seed);
        double[] rowMeans = [.. Enumerable.Range(0, rows).Select(_ => Draw())];
        double[] columnMeans = [.. Enumerable.Range(0, columns).Select(_ => Draw())];
        double[] cellMeans = [.. Enumerable.Range(0, rows * columns).Select(_ => Draw())];
        int[] row = [.. Enumerable.Range(0, rows * columns * readings).Select(i => i / readings / columns)];
        int[] column = [.. Enumerable.Range(0, rows * columns * readings).Select(i => i / readings % columns)];
        double[] y = [.. row.Select((r, i) => 2 + rowMeans[r] + columnMeans[column[i]] + cellMeans[i / readings] + Draw())];
        var (left, right) = (new Dimension("row", rows), new Dimension("column", columns));
        var model = new Model();
        var average = model.Parameter("average", new Normal(0, 5));
        var rowEffect = model.ZeroSumEffects("row", model.Parameter("rowScale", new HalfNormal(2)), left, coordinates);
        var columnEffect = model.ZeroSumEffects("column", model.Parameter("columnScale", new HalfNormal(2)), right, coordinates);
        var table = model.ZeroSumTable("table", model.Parameter("scale", new HalfNormal(2)), left, right, coordinates);
        model.Observe("y", new Normal(average + rowEffect[row] + columnEffect[column] + table[row, column], 1), y);
        return model;

        double Draw() => NormalDistribution.Standard.Sample(rng);
    }
}
