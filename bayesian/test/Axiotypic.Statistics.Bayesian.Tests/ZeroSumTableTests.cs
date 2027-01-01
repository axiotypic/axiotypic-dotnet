// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;
using Axiotypic.DataFrames;
using Axiotypic.Statistics.Modeling;
using static Axiotypic.Statistics.Bayesian.SavedPosteriorFiles;
using static Axiotypic.Statistics.Bayesian.ZeroSumEffectsTests;

namespace Axiotypic.Statistics.Bayesian;

public sealed class ZeroSumTableTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    // One count for the first cell, two for the second, three for the third, one for the fourth and so on.
    private static (GroupIndex<string> Rows, GroupIndex<string> Columns, PoissonResponse Counts) Data(int rows, int columns)
    {
        string[] rowNames = [.. Enumerable.Range(0, rows).Select(i => $"r{i}")];
        string[] columnNames = [.. Enumerable.Range(0, columns).Select(i => $"c{i}")];
        int[] cells = [.. Enumerable.Range(0, rows * columns).SelectMany(i => Enumerable.Repeat(i, 1 + (i % 3)))];
        string[] first = [.. cells.Select(i => rowNames[i / columns])];
        string[] second = [.. cells.Select(i => columnNames[i % columns])];
        return (GroupIndex.Create(Series.Create(first, name: "row"), rowNames),
            GroupIndex.Create(Series.Create(second, name: "column"), columnNames),
            Response.Poisson([.. cells.Select((_, i) => (7 * i) % 11)]));
    }

    private static Model Declare(int rows, int columns, Func<Model, Expr, Dimension, Dimension, Expr> effects)
    {
        var (first, second, counts) = Data(rows, columns);
        var model = new Model();
        var average = model.Parameter("average", new Normal(0, 2));
        var scale = model.Parameter("scale", new HalfNormal(1));
        var effect = effects(model, scale, Dimension.ForGroups(first), Dimension.ForGroups(second));
        int[] cells = [.. Enumerable.Range(0, first.RowCount).Select(i => (first.Codes[i] * columns) + second.Codes[i])];
        model.Observe("y", new Poisson(Functions.Exp(average + Functions.Gather(effect, cells))), counts);
        return model;
    }

    private static Expr Table(Model model, Expr scale, Dimension rows, Dimension columns) =>
        model.ZeroSumTable("table", scale, rows, columns).Values;

    [Theory]
    [InlineData(2, 2)]
    [InlineData(2, 5)]
    [InlineData(4, 6)]
    public void EveryRowAndEveryColumnAddsUpToZero(int rows, int columns)
    {
        var model = Declare(rows, columns, Table);
        ParameterDraws[] sources =
        [
            model.SamplePrior(1000, 3, Token),
            model.Sample(new NutsOptions(4) { Chains = 2, Warmup = 200, Draws = 250 }, cancellationToken: Token),
        ];
        foreach (var source in sources)
        {
            Assert.Equal(rows * columns, source["table"].Length);
            Assert.Equal((rows - 1) * (columns - 1), source["table.z"].Length);
            for (var chain = 0; chain < source.Chains; chain++)
            {
                for (var draw = 0; draw < source.Draws; draw++)
                {
                    var values = source.GetDraw(chain, draw);
                    double[] effects = [.. Enumerable.Range(0, rows * columns).Select(i => values["table", i])];
                    var limit = 1e-12 * effects.Max(Math.Abs);
                    Assert.True(limit > 0);
                    Assert.All(effects.Chunk(columns), row => Assert.InRange(row.Sum(), -limit, limit));
                    Assert.All(Enumerable.Range(0, columns),
                        j => Assert.InRange(effects.Where((_, i) => i % columns == j).Sum(), -limit, limit));
                }
            }
        }
    }

    // The product of a matrix for the rows and one for the columns gives the same table from other independent standard
    // normal values, which a rotation relates to those of the library. So the densities agree where the effects do.
    [Theory]
    [InlineData(2, 2)]
    [InlineData(2, 5)]
    [InlineData(4, 6)]
    [InlineData(12, 9)]
    public void TheDensityEqualsThatOfAnotherMatrix(int rows, int columns)
    {
        var (first, second) = (Helmert(rows), Helmert(columns));
        var count = (rows - 1) * (columns - 1);
        var matrix = Tensor.CreateFromShape<double>([rows * columns, count]);
        for (var i = 0; i < rows * columns; i++)
        {
            for (var j = 0; j < count; j++)
            {
                matrix[i, j] = first[i / columns, j / (columns - 1)] * second[i % columns, j % (columns - 1)];
            }
        }

        var actual = Declare(rows, columns, Table).Compile();
        var expected = Declare(rows, columns, (m, scale, _, _) =>
        {
            var z = m.Parameter("z", new Normal(0, 1), new Dimension("product", count));
            return m.Deterministic("table", scale * Functions.Dot(matrix.AsReadOnlyTensorSpan(), z));
        }).Compile();
        foreach (var scale in new[] { 0.05, 0.7, 3 })
        {
            double[] position = [0.4, Math.Log(scale), .. Enumerable.Range(0, count).Select(j => Math.Sin(1 + (2.0 * j)))];
            var effects = EffectsAt(actual, position);
            double[] other = [0.4, Math.Log(scale), .. Enumerable.Range(0, count)
                .Select(j => Enumerable.Range(0, effects.Length).Sum(i => matrix[i, j] * effects[i]) / scale)];
            Assert.All(EffectsAt(expected, other), (effect, i) => Assert.Equal(effect, effects[i], 1e-12));
            var gradient = new double[position.Length];
            Assert.Equal(expected.Evaluate(other, gradient), actual.Evaluate(position, gradient), 1e-10);
            GraphTests.CheckGradient(actual, position, 1e-6);
        }
    }

    // Two cells in the same row and column, in one of the two or in neither have different covariances. The mean of each
    // effect is zero, so the average product of two effects estimates their covariance. For normal values with covariance C,
    // one product has variance C[i, i] C[j, j] + C[i, j]².
    [Theory]
    [InlineData(4, 6, 0.5, false)]
    [InlineData(4, 6, 2, true)]
    [InlineData(2, 3, 2, false)]
    public void PriorDrawsHaveTheDocumentedCovariance(int rows, int columns, double standardDeviation, bool perEffect)
    {
        const int Draws = 40_000;

        // This factor gives each effect the standard deviation.
        var factor = perEffect ? rows / (rows - 1.0) * (columns / (columns - 1.0)) : 1;
        var model = new Model();
        model.ZeroSumTable("table", standardDeviation * Math.Sqrt(factor), new Dimension("row", rows), new Dimension("column", columns));
        var values = model.SamplePrior(Draws, 1596, Token)["table"];
        var scale = standardDeviation * standardDeviation * factor;
        var variance = scale * (1 - (1.0 / rows)) * (1 - (1.0 / columns));
        Assert.Equal(perEffect, Math.Abs(variance - (standardDeviation * standardDeviation)) < 1e-12);
        for (var i = 0; i < rows * columns; i++)
        {
            var left = values.Draws(i);
            var limit = 5 * Math.Sqrt(variance / Draws);
            Assert.InRange(left.Average(), -limit, limit);
            for (var j = 0; j <= i; j++)
            {
                var sameRow = i / columns == j / columns ? 1 : 0;
                var sameColumn = i % columns == j % columns ? 1 : 0;
                var expected = scale * (sameRow - (1.0 / rows)) * (sameColumn - (1.0 / columns));
                var error = Math.Sqrt(((variance * variance) + (expected * expected)) / Draws);
                Assert.InRange(left.Zip(values.Draws(j), (x, y) => x * y).Average(), expected - (5 * error), expected + (5 * error));
            }
        }

        // The guide gives these two standard deviations. The standard error of a standard deviation is σ / √(2n).
        var between = Difference(0);
        CheckSpread(between, Math.Sqrt(2 * scale * (1 - (1.0 / rows))));
        CheckSpread([.. between.Zip(Difference(1), (x, y) => x - y)], 2 * Math.Sqrt(scale));

        double[] Difference(int row) =>
            [.. values.Draws(row * columns).Zip(values.Draws((row * columns) + 1), (x, y) => x - y)];

        static void CheckSpread(double[] draws, double expected) =>
            Assert.InRange(Math.Sqrt(draws.Average(x => x * x)) / expected, 1 - (5 / Math.Sqrt(2 * Draws)), 1 + (5 / Math.Sqrt(2 * Draws)));
    }

    // With the same number of readings in every cell, the data on the average, the rows, the columns and the table
    // separate. Each then has a normal posterior that a hand calculation gives.
    [Fact]
    public void TheTableHoldsWhatTheRowAndTheColumnDoNotExplain()
    {
        const int Rows = 3;
        const int Columns = 4;
        const double Noise = 1.5;
        double[] cellMeans = [3, 5, 4, 9, 2, 6, 5, 8, 4, 7, 3, 1];
        string[] row = [.. Enumerable.Range(0, 24).Select(i => $"r{i % 12 / Columns}")];
        string[] column = [.. Enumerable.Range(0, 24).Select(i => $"c{i % 12 % Columns}")];
        var rows = GroupIndex.Create(Series.Create(row, name: "row"), ["r0", "r1", "r2"]);
        var columns = GroupIndex.Create(Series.Create(column, name: "column"), ["c0", "c1", "c2", "c3"]);
        double[] y = [.. Enumerable.Range(0, 24).Select(i => cellMeans[i % 12] + (i < 12 ? 0.5 : -0.5))];
        var model = new Model();
        var average = model.Parameter("average", new Normal(0, 10));
        var rowEffect = model.ZeroSumEffects("row", 2, Dimension.ForGroups(rows));
        var columnEffect = model.ZeroSumEffects("column", 3, Dimension.ForGroups(columns));
        var table = model.ZeroSumTable("table", 1, Dimension.ForGroups(rows), Dimension.ForGroups(columns));
        model.Observe("y", new Normal(average + rowEffect[rows] + columnEffect[columns] + table[rows, columns], Noise), y);
        var fit = model.Sample(new NutsOptions(17), cancellationToken: Token);
        var check = fit.CheckSampling(null, Token);
        Assert.True(check.Passed, check.ToString());

        var grandMean = cellMeans.Average();
        double[] rowMeans = [.. cellMeans.Chunk(Columns).Select(cells => cells.Average() - grandMean)];
        double[] columnMeans = [.. Enumerable.Range(0, Columns).Select(j => cellMeans.Where((_, i) => i % Columns == j).Average() - grandMean)];
        double[] rest = [.. cellMeans.Select((mean, i) => mean - grandMean - rowMeans[i / Columns] - columnMeans[i % Columns])];
        CheckEffects("row", rowMeans, 2, 8, 1 - (1.0 / Rows));
        CheckEffects("column", columnMeans, 3, 6, 1 - (1.0 / Columns));
        CheckEffects("table", rest, 1, 2, (1 - (1.0 / Rows)) * (1 - (1.0 / Columns)));

        // Each deviation is an average over some readings, with the same constraint as the effects.
        void CheckEffects(string name, double[] deviations, double scale, int readings, double share)
        {
            var error = Noise * Noise / readings;
            var weight = scale * scale / ((scale * scale) + error);
            for (var i = 0; i < deviations.Length; i++)
            {
                var actual = fit[name].Summary(i, 0.95, Token);
                Assert.InRange(actual.Mean - (weight * deviations[i]), -5 * actual.MonteCarloStandardError, 5 * actual.MonteCarloStandardError);
                Assert.InRange(actual.StandardDeviation / Math.Sqrt(weight * error * share), 0.9, 1.1);
            }
        }
    }

    [Fact]
    public void TheCellsKeepTheOrderOfTheTwoDimensions()
    {
        var years = GroupIndex.Create(Series.Create([2025, 2024, 2025], name: "year"), [2025, 2024]);
        var areas = GroupIndex.Create(Series.Create(["West", "Paris, France", "West"], name: "area"), ["West", "North", "Paris, France"]);
        var model = new Model();
        var table = model.ZeroSumTable("year:area", 1, Dimension.ForGroups(years), Dimension.ForGroups(areas));
        Assert.Same(years, table.Rows.Groups);
        Assert.Same(areas, table.Columns.Groups);
        model.Scope("survey").ZeroSumTable("item", 1, new Dimension("item", 2), new Dimension("wave", ["first", "second"]));
        model.Deterministic("rows", table[years, areas]);
        model.Deterministic("next", table[years.Map([2024, 2024]), areas.Map(["North", "West"])]);
        model.Deterministic("cell", table[1, 2]);
        Assert.Equal(["year:area.z", "survey.item.z"], model.Compile().Parameters.Select(p => p.Name));
        var draws = model.SamplePrior(20, 5, Token);
        Assert.Equal(["2025, West", "2025, North", "2025, \"Paris, France\"", "2024, West", "2024, North", "2024, \"Paris, France\""],
            draws["year:area"].Dimension!.ElementNames);
        Assert.Equal("year, area", draws["year:area"].Dimension!.Name);
        Assert.Equal("year:area[2024, North]", draws["year:area"].Summary(4, 0.95, Token).Name);
        Assert.Equal(["0, first", "0, second", "1, first", "1, second"], draws["survey.item"].Dimension!.ElementNames);
        CheckCells("rows", 0, 5, 0);
        CheckCells("next", 4, 3);
        CheckCells("cell", 5);

        void CheckCells(string name, params int[] cells) =>
            Assert.All(cells, (cell, i) => Assert.Equal(draws["year:area"].Draws(cell), draws[name].Draws(i)));
    }

    [Fact]
    public void ALookupNeedsTheGroupingsOfTheTable()
    {
        var rows = GroupIndex.Create(Series.Create(["a", "b", "a"], name: "row"), ["a", "b"]);
        var columns = GroupIndex.Create(Series.Create(["x", "y", "y"], name: "column"), ["x", "y"]);
        var again = GroupIndex.Create(Series.Create(["a", "b", "a"], name: "row"), ["a", "b"]);
        var model = new Model();
        var table = model.ZeroSumTable("table", 1, Dimension.ForGroups(rows), Dimension.ForGroups(columns));
        var plain = model.ZeroSumTable("plain", 1, new Dimension("row", 2), Dimension.ForGroups(columns));
        Assert.Throws<ArgumentNullException>("rows", () => table[null!, columns]);
        Assert.Throws<ArgumentNullException>("columns", () => table[rows, null!]);
        Assert.Throws<ArgumentException>("rows", () => table[columns, rows]);
        Assert.Throws<ArgumentException>("rows", () => table[again, columns]);
        Assert.Throws<ArgumentException>("columns", () => table[rows, again]);
        Assert.Throws<ArgumentException>("columns", () => table[rows, columns.Map(["x"])]);
        Assert.Throws<ArgumentException>("rows", () => plain[rows, columns]);
        Assert.Throws<ArgumentOutOfRangeException>("row", () => table[2, 0]);
        Assert.Throws<ArgumentOutOfRangeException>("row", () => table[-1, 0]);
        Assert.Throws<ArgumentOutOfRangeException>("column", () => table[0, 2]);
        Assert.Throws<ArgumentOutOfRangeException>("column", () => table[0, -1]);
    }

    [Fact]
    public void AReloadedPosteriorPredictsAtTheFittedCells()
    {
        var fit = Fit(Declare([2024, 2025], ["18-39", "40-64", "65+"]));
        var loaded = Reload(fit);
        Assert.Equal("year:age[2025, 40-64]", loaded["year:age"].Summary(4, 0.95, Token).Name);
        Assert.All(fit.Quantities, quantity =>
            Assert.Equal(quantity.Draws(), loaded.GetQuantity(quantity.Variable.Name, quantity.Element).Draws()));
        var means = Declare([2024, 2025], ["18-39", "40-64", "65+"]).PredictExpectedResponse(loaded, Token)["next"];
        for (var chain = 0; chain < loaded.Chains; chain++)
        {
            for (var draw = 0; draw < loaded.Draws; draw++)
            {
                var values = loaded.GetDraw(chain, draw);
                var expected = values["average"] + values["year", 1] + values["age", 2] + values["year:age", 5];
                Assert.Equal(expected, means.Draws(0)[(chain * loaded.Draws) + draw], 12);
            }
        }

        // The example in the guide, with the levels in any order.
        static Model Declare(int[] yearLevels, string[] ageLevels)
        {
            int[] year = [2024, 2024, 2024, 2025, 2025, 2025];
            string[] age = ["18-39", "40-64", "65+", "18-39", "40-64", "65+"];
            var years = GroupIndex.Create(Series.Create(year, name: "year"), levels: yearLevels);
            var ages = GroupIndex.Create(Series.Create(age, name: "age"), levels: ageLevels);

            var model = new Model();
            var average = model.Parameter("average", new Normal(0, 5));
            var yearEffect = model.ZeroSumEffects("year", 1, Dimension.ForGroups(years));
            var ageEffect = model.ZeroSumEffects("age", 1, Dimension.ForGroups(ages));
            var table = model.ZeroSumTable("year:age", 0.5, Dimension.ForGroups(years), Dimension.ForGroups(ages));
            Expr Mean(GroupIndex years, GroupIndex ages) =>
                average + yearEffect[years] + ageEffect[ages] + table[years, ages];
            model.Observe("y", new Normal(Mean(years, ages), 0.2), [3.1, 3.4, 4.0, 2.7, 3.3, 4.4]);
            model.Outcome("next", new Normal(Mean(years.Map([2025]), ages.Map(["65+"])), 0.2), 1);
            return model;
        }
    }

    // The sampled values have no group, so only the names of the cells show which groups the draws in a file belong to.
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void AReloadedPosteriorNeedsTheSameGroupsInTheSameOrder(bool grouped)
    {
        var loaded = Reload(Fit(Declare(["a", "b", "c"], ["x", "y", "z"])));
        Declare(["a", "b", "c"], ["x", "y", "z"]).PredictExpectedResponse(loaded, Token);
        foreach (var (rows, columns) in new (string[], string[])[]
            { (["b", "a", "c"], ["x", "y", "z"]), (["a", "b", "c"], ["x", "z", "y"]), (["a", "b", "c"], ["x", "y", "w"]) })
        {
            var error = Assert.Throws<ArgumentException>(() => Declare(rows, columns).PredictExpectedResponse(loaded, Token));
            Assert.Contains("'table' have other names", error.Message, StringComparison.Ordinal);
        }

        Model Declare(string[] rows, string[] columns)
        {
            var model = new Model();
            var average = model.Parameter("average", new Normal(0, 5));
            var table = model.ZeroSumTable("table", 2, Side("row", rows), Side("column", columns));
            model.Observe("y", new Normal(average + table.Values, 1), [-3, 0, 3, -2, 1, 4, 5, 0, 1]);
            model.Outcome("next", new Normal(average + table[0, 1], 1), 1);
            return model;
        }

        Dimension Side(string name, string[] levels) =>
            grouped ? Dimension.ForGroups(GroupIndex.Create(Series.Create(levels, name: name), levels)) : new Dimension(name, levels);
    }

    // The two sets of rooms give the cells the same names, and so do the two types of year. Only the groups themselves differ.
    [Theory]
    [InlineData(ZeroSumCoordinates.StandardNormal)]
    [InlineData(ZeroSumCoordinates.EffectScale)]
    public void ASavedTableKeepsTheIdentityOfItsGroups(ZeroSumCoordinates coordinates)
    {
        SummaryNameTests.Room[] rooms = [new("A", 1), new("B", 1)];
        var years = GroupIndex.Create(Series.Create([2024, 2025], name: "year"), [2024, 2025]);
        var fit = Fit(Declare(GroupIndex.Create(new SummaryNameTests.Rooms(rooms), rooms), years));
        Assert.Throws<NotSupportedException>(() => Save(fit));
        fit = Fit(Declare(years, GroupIndex.Create(new SummaryNameTests.Rooms(rooms), rooms)));
        Assert.Throws<NotSupportedException>(() => Save(fit));

        var texts = GroupIndex.Create(Series.Create(["2024", "2025"], name: "year"), ["2024", "2025"]);
        var areas = GroupIndex.Create(Series.Create(["x", "y"], name: "area"), ["x", "y"]);
        foreach (var declare in new Func<GroupIndex, Model>[] { index => Declare(index, areas), index => Declare(areas, index) })
        {
            var loaded = Reload(Fit(declare(years)));
            declare(years).PredictExpectedResponse(loaded, Token);
            var error = Assert.Throws<ArgumentException>(() => declare(texts).PredictExpectedResponse(loaded, Token));
            Assert.Contains("groups of 'table' have other keys", error.Message, StringComparison.Ordinal);
        }

        Model Declare(GroupIndex rows, GroupIndex columns)
        {
            var model = new Model();
            var table = model.ZeroSumTable("table", 2, Dimension.ForGroups(rows), Dimension.ForGroups(columns), coordinates);
            model.Observe("y", new Normal(table.Values, 1), [-3, 0, 3, -2]);
            model.Outcome("next", new Normal(table[0, 1], 1), 1);
            return model;
        }
    }

    [Fact]
    public void ACalculatedScaleMustBePositive()
    {
        var model = new Model();
        var x = model.Parameter("x", new Normal(0, 1));
        var table = model.ZeroSumTable("table", x + 1, new Dimension("row", 2), new Dimension("column", 3));
        CheckRejection();
        model.Outcome("next", new Normal(table.Values, 1), 6);
        CheckRejection();
        model.Observe("y", new Normal(table.Values, 1), [1, 2, 3, 4, 5, 6]);
        CheckRejection();
        Assert.Throws<ArithmeticException>(() => model.SamplePrior(200, 1, Token));

        void CheckRejection()
        {
            var compiled = model.Compile();
            GraphTests.CheckGradient(compiled, [0.25, 0.5, -1]);
            Assert.Equal(double.NegativeInfinity, compiled.Evaluate([-1, 0.5, -1], new double[3]));
            Assert.Equal(double.NegativeInfinity, compiled.Evaluate([-1.5, 0.5, -1], new double[3]));
        }
    }

    // Every effect depends on all the sampled values, so no value can stand for a new group.
    [Theory]
    [InlineData(2, 2, "table")]
    [InlineData(2, 2, "table.z")]
    [InlineData(3, 4, "table")]
    [InlineData(3, 4, "table.z")]
    public void AnAverageOverANewGroupIsRefused(int rows, int columns, string name)
    {
        var model = Declare(rows, columns, Table);
        var fit = Fit(model);
        Assert.Throws<ArgumentException>("averageOver", () => model.LogLikelihood(fit, "y", name, Token));
    }

    [Fact]
    public void AnInvalidCallLeavesTheModelUnchanged()
    {
        var model = new Model();
        var rows = new Dimension("row", 3);
        var columns = new Dimension("column", 2);
        var vector = model.Parameter("vector", new HalfNormal(1), rows);
        model.Parameter("taken.z", new Normal(0, 1));
        var foreign = new Model().Parameter("scale", new HalfNormal(1));
        // Two keys give the same text.
        SummaryNameTests.Room[] keys = [new("A", 1), new("A", 2)];
        var unclear = Dimension.ForGroups(GroupIndex.Create(new SummaryNameTests.Rooms(keys), keys));
        Assert.Throws<ArgumentNullException>("name", () => model.ZeroSumTable(null!, 1, rows, columns));
        Assert.Throws<ArgumentException>("name", () => model.ZeroSumTable(" ", 1, rows, columns));
        Assert.Throws<ArgumentException>("name", () => model.ZeroSumTable("vector", 1, rows, columns));
        Assert.Throws<ArgumentException>("name", () => model.ZeroSumTable("taken", 1, rows, columns));
        Assert.Throws<ArgumentNullException>("scale", () => model.ZeroSumTable("table", (Expr)null!, rows, columns));
        Assert.Throws<ArgumentException>("scale", () => model.ZeroSumTable("table", vector, rows, columns));
        Assert.Throws<ArgumentException>("scale", () => model.ZeroSumTable("table", foreign, rows, columns));
        Assert.Throws<ArgumentOutOfRangeException>("scale", () => model.ZeroSumTable("table", 0, rows, columns));
        Assert.Throws<ArgumentNullException>("rows", () => model.ZeroSumTable("table", 1, null!, columns));
        Assert.Throws<ArgumentNullException>("columns", () => model.ZeroSumTable("table", 1, rows, null!));
        Assert.Throws<ArgumentException>("rows", () => model.ZeroSumTable("table", 1, new Dimension("row", 1), columns));
        Assert.Throws<ArgumentException>("columns", () => model.ZeroSumTable("table", 1, rows, new Dimension("column", 1)));
        Assert.Throws<ArgumentException>("rows", () => model.ZeroSumTable("table", 1, unclear, columns));
        Assert.Throws<ArgumentException>("columns", () => model.ZeroSumTable("table", 1, rows, unclear));
        Assert.Equal(["vector", "taken.z"], model.Compile().Parameters.Select(p => p.Name));

        // The failed calls leave the name free.
        model.ZeroSumTable("table", 1, rows, columns);
    }
}
