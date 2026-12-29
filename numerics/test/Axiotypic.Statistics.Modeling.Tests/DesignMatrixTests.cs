// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;
using Axiotypic.DataFrames;
using Axiotypic.Numerics;

namespace Axiotypic.Statistics.Modeling;

public sealed class DesignMatrixTests
{
    [Fact]
    public void BuilderReproducesEveryColumnOfTheReferenceDesign()
    {
        var age = GroupExample.Ages.ToArray();
        var group = GroupExample.Groups.ToArray().Select(x => x.ToString()).ToArray();
        var builder = new DesignMatrixBuilder()
            .Continuous("age", age, center: Center.Mean)
            .Categorical("group", group, levels: ["A", "B", "C"], coding: Coding.Treatment("A"))
            .Interaction("age", "group")
            .Intercept();
        Array.Fill(age, 0);
        Array.Fill(group, "Z");
        var design = builder.Build();
        var schema = design.Schema;
        Assert.Equal(9, design.RowCount);
        Assert.Equal(6, design.ColumnCount);
        Assert.Equal(4, schema.Terms.Count);
        Assert.Equal(GroupExample.Terms.ToArray(), schema.Columns.Select(column => column.TermId));
        Assert.Equal([2, 3], schema.Term("group").ColumnIndices);
        Assert.Equal([4, 5], schema.Interaction("group", "age").ColumnIndices);
        Assert.Same(schema.Inputs[1], schema.Columns[4].Components[1].Input);
        Assert.Equal(0, schema.Columns[4].Components[1].CodingColumn);
        for (var row = 0; row < design.RowCount; row++)
        {
            Assert.Equal(GroupExample.Row(row).ToArray(), design.RowSpan(row).ToArray());
        }

        Assert.Equal(-2, design.AsTensorSpan()[3, 4]);
        builder.Continuous("extra", new double[9]);
        Assert.Equal(7, builder.Build().ColumnCount);
        Assert.Equal(6, schema.ColumnCount);
    }

    [Fact]
    public void PredictionUsesTheTrainingCenterMissingLevelAndOriginalComparer()
    {
        var age = Series.Create([8d, 10, 12], name: "age");
        var categories = CategorySet.Create(new SortedSet<string>(["C", "B", "A"], StringComparer.OrdinalIgnoreCase));
        var group = Series.Create(["A", "B", "A"], name: "group", categories: categories);
        var builder = new DesignMatrixBuilder().Intercept()
            .Continuous(age, center: Center.Mean).Categorical(group);
        age[0] = 42;
        group[0] = "B";
        categories.Clear();
        var training = builder.Interaction(age, group).Build();
        Assert.Equal(GroupExample.Row(0).ToArray(), training.RowSpan(0).ToArray());
        var schema = training.Schema;
        Assert.Equal(10, Assert.IsType<ContinuousInput<double>>(schema.Inputs[0]).Center);
        var factor = Assert.IsType<CategoricalInput<string>>(schema.Inputs[1]);
        Assert.Equal(["A", "B", "C"], factor.Levels.Keys);
        Assert.Equal(0, factor.ReferenceIndex);

        ReadOnlyDataFrame frame =
        [
            ReadOnlySeries.Create(["a", "b"], name: "group", categories: ReadOnlyCategorySet.CreateOrdered<string>("b", "a")),
            ReadOnlySeries.Create([12d, 12], name: "age"),
            ReadOnlySeries.Create([0, 1], name: "extra"),
        ];
        var prediction = schema.Transform(frame);
        Assert.Same(schema, prediction.Schema);
        Assert.Equal(GroupExample.Row(2).ToArray(), prediction.RowSpan(0).ToArray());
        Assert.Equal(GroupExample.Row(5).ToArray(), prediction.RowSpan(1).ToArray());
        var storage = Enumerable.Repeat(-77.0, 18).ToArray();
        schema.TransformInto(frame, new TensorSpan<double>(storage, [2, 6], [1, 3]));
        for (var j = 0; j < 6; j++)
        {
            Assert.Equal(GroupExample.Contrast[j], storage[(3 * j) + 1] - storage[3 * j]);
            Assert.Equal(-77, storage[(3 * j) + 2]);
        }

        Assert.Throws<ArgumentException>(() => schema.TransformInto(frame, new TensorSpan<double>(storage, [6, 2])));
        Assert.Throws<ArgumentException>(() => schema.TransformInto(frame, new TensorSpan<double>(storage, [2, 6], [0, 1])));
    }

    [Fact]
    public void ColumnNamesShowCategoryKeysAndNotValueLabels()
    {
        var region = Series.Create([1, 2, 1], name: "region", categories: new CategorySet<int>([1, 2]),
            valueLabels: new ValueLabelCollection<int>([new(1, "North"), new(2, "South")]));
        var design = new DesignMatrixBuilder().Intercept().Categorical(region).Build();
        Assert.Equal("region[2]", design.Schema.Columns[1].DisplayName);
    }

    [Fact]
    public void OverflowReportsTheColumnAndTheRow()
    {
        var scaled = new DesignMatrixBuilder().Continuous("x", [1.0, 1e10], default, Scale.By(1e-300));
        Assert.Equal("Encoding 'x' overflowed at row 1.", Assert.Throws<OverflowException>(() => scaled.Build()).Message);

        double[] large = [1, 1e200];
        var product = new DesignMatrixBuilder().Continuous("x", large).Continuous("z", large).Interaction("x", "z");
        const string Expected = "Interaction column 2 overflowed at row 1.";
        Assert.Equal(Expected, Assert.Throws<OverflowException>(() => product.Build()).Message);

        double[] small = [1, 2];
        var schema = new DesignMatrixBuilder().Continuous("x", small).Continuous("z", small).Interaction("x", "z").Build().Schema;
        ReadOnlyDataFrame frame = [ReadOnlySeries.Create(large, name: "x"), ReadOnlySeries.Create(large, name: "z")];
        Assert.Equal(Expected, Assert.Throws<OverflowException>(() => schema.Transform(frame)).Message);
        Assert.Equal(Expected, Assert.Throws<OverflowException>(
            () => schema.TransformInto(frame, new TensorSpan<double>(new double[8], [2, 3], [4, 1]))).Message);
    }

    [Fact]
    public void ProductUsesRightFastestOrderAndLiteralNamesRemainDistinct()
    {
        var design = new DesignMatrixBuilder()
            .Categorical("a", new[] { 3, 2 }, [1, 2, 3], Coding.Sum())
            .Categorical("b", new[] { 1, 3 }, [1, 2, 3], Coding.Treatment(2))
            .Interaction("a", "b").Continuous("a:b", new[] { 7, 8 }).Build();
        Assert.Equal([-1, -1, 1, 0, -1, 0, -1, 0, 7], design.RowSpan(0).ToArray());
        Assert.Equal([0, 1, 0, 1, 0, 0, 0, 1, 8], design.RowSpan(1).ToArray());
        Assert.Equal([8], design.Schema.Term("a:b").ColumnIndices);
        Assert.Equal([4, 5, 6, 7], design.Schema.Interaction("a", "b").ColumnIndices);
    }

    [Fact]
    public void OrderedIntegerCodesAreCategoricalAndAllLevelsAreRetained()
    {
        var x = Series.Create([7, 3], name: "x", categories: CategorySet.CreateOrdered<int>(7, 5, 3));
        var builder = new DesignMatrixBuilder();
        Assert.Throws<ArgumentException>(() => builder.Continuous(x));
        var design = builder.Categorical(x, Coding.Indicators()).Build();
        Assert.Equal([1, 0, 0], design.RowSpan(0).ToArray());
        Assert.Equal([0, 0, 1], design.RowSpan(1).ToArray());
        Assert.Throws<InvalidOperationException>(() => builder.Intercept());
        Assert.Throws<InvalidOperationException>(() => new DesignMatrixBuilder().Intercept().Categorical(x, Coding.Indicators()));
    }

    [Fact]
    public void SampleScalingAndACustomCenterAreLearnedOnce()
    {
        var matrix = new DesignMatrixBuilder().Continuous("x", new[] { 1, 3, 5 },
            Center.At(1), Scale.SampleStandardDeviation).Build();
        Assert.Equal(2, matrix[2, 0]);
        ReadOnlyDataFrame frame = [ReadOnlySeries.Create([7], name: "x")];
        Assert.Equal(3, matrix.Schema.Transform(frame)[0, 0]);
        Assert.Throws<ArgumentException>(() => new DesignMatrixBuilder()
            .Continuous("x", new[] { 1, 1 }, scale: Scale.SampleStandardDeviation));
        Assert.Throws<ArgumentOutOfRangeException>(() => Scale.By(0));
        Assert.Throws<ArgumentOutOfRangeException>(() => Center.At(double.NaN));
    }

    [Fact]
    public void LearnedTransformsRequireCompleteTrainingInputs()
    {
        var builder = new DesignMatrixBuilder();
        double[] values = [1, double.NaN];
        Assert.Throws<ArgumentException>("center", () => builder.Continuous("x", values, Center.Mean));
        Assert.Throws<ArgumentException>("scale", () => builder.Continuous("x", values, scale: Scale.SampleStandardDeviation));
        var design = builder.Continuous("x", new[] { 1d, 3d }, Center.Mean).Build();
        Assert.Equal(-1, design[0, 0]);
    }

    [Fact]
    public void FullIndicatorsCannotDuplicateTheInterceptOrAnotherMainEffect()
    {
        int[] groups = [1, 2, 2, 1];
        var builder = new DesignMatrixBuilder().Categorical("g", groups, [1, 2], Coding.Indicators());
        Assert.Throws<InvalidOperationException>(() => builder.Categorical("h", groups, [1, 2], Coding.Indicators()));
        builder.Continuous("x", new[] { 1, 2, 3, 4 });
        Assert.Throws<InvalidOperationException>(() => builder.Interaction("g", "x"));
        Assert.Throws<InvalidOperationException>(() => builder.Interaction("x", "g"));
        Assert.Equal(3, builder.Build().ColumnCount);
    }

    [Fact]
    public void MissingPositionsPropagateThroughTransformsAndInteractions()
    {
        var matrix = new DesignMatrixBuilder().Intercept()
            .Continuous("x", new[] { 1.0, double.NaN }, Center.At(2))
            .Categorical("g", new[] { double.NaN, 2.0 }, [1, 2])
            .Interaction("x", "g").Build();
        Assert.Equal([new MissingObservation("g", 0), new MissingObservation("x", 1)], matrix.Missing);
        Assert.Equal(-1, matrix[0, 1]);
        Assert.True(double.IsNaN(matrix[1, 1]));
        Assert.True(double.IsNaN(matrix[0, 2]));
        Assert.Equal(1, matrix[1, 2]);
        Assert.True(double.IsNaN(matrix[1, 3]));
    }

    [Fact]
    public void NaAwareIntegersRetainNumericOrderAndMissingness()
    {
        NaInt<int>[] values = [11, NaInt<int>.Na, 2];
        var categories = new CategorySet<NaInt<int>>([11, 2, 5]);
        var group = Series.Create(values, name: "g", categories: categories);
        var design = new DesignMatrixBuilder()
            .Continuous("x", values, scale: Scale.By(2))
            .Categorical(group, Coding.Treatment<NaInt<int>>(2))
            .Build();
        var input = Assert.IsType<CategoricalInput<NaInt<int>>>(design.Schema.Inputs[1]);
        Assert.Equal(0, input.Levels.IndexOf(2));
        Assert.Equal(1, input.Levels.IndexOf(5));
        Assert.Equal(2, input.Levels.IndexOf(11));
        Assert.Equal([5.5, 0, 1], design.RowSpan(0).ToArray());
        Assert.All(design.RowSpan(1).ToArray(), x => Assert.True(double.IsNaN(x)));
        Assert.Equal([1, 0, 0], design.RowSpan(2).ToArray());
        Assert.Equal([new MissingObservation("x", 1), new MissingObservation("g", 1)], design.Missing);
    }

    [Fact]
    public void ExplicitLevelsMustCoverTheSeriesAndReference()
    {
        var group = Series.Create(["B", "A"], name: "group",
            categories: CategorySet.Create(new HashSet<string>(["B", "C", "A"], StringComparer.OrdinalIgnoreCase)));
        var builder = new DesignMatrixBuilder();
        Assert.Throws<ArgumentException>(() => builder.Categorical(group, levels: ["a", "A", "b"]));
        Assert.Throws<ArgumentException>(() => builder.Categorical(group, levels: ["A", "B", "D"]));
        Assert.Throws<ArgumentException>(() => builder.Categorical(group, Coding.Treatment("other")));
        var design = builder.Categorical(group, Coding.Treatment("a"), levels: ["C", "B", "A"]).Build();
        Assert.Equal([0, 1], design.RowSpan(0).ToArray());
        Assert.Equal([0, 0], design.RowSpan(1).ToArray());
    }

    [Fact]
    public void FrameBindingRequiresExactlyOneOrdinalMatchOfTheExpectedType()
    {
        var schema = new DesignMatrixBuilder().Categorical("g", new[] { "a" }, ["a", "b"], Coding.Treatment("a")).Build().Schema;
        ReadOnlyDataFrame duplicate = [ReadOnlySeries.Create(["a"], name: "g"), ReadOnlySeries.Create([1], name: "g")];
        ReadOnlyDataFrame wrongCase = [ReadOnlySeries.Create(["a"], name: "G")];
        ReadOnlyDataFrame wrongType = [ReadOnlySeries.Create([1], name: "g")];
        ReadOnlyDataFrame unseen = [ReadOnlySeries.Create(["a", "c"], name: "g")];
        Assert.Throws<ArgumentException>(() => schema.Transform(duplicate));
        Assert.Throws<ArgumentException>(() => schema.Transform(wrongCase));
        Assert.Throws<ArgumentException>(() => schema.Transform(wrongType));
        var error = Assert.Throws<ArgumentException>(() => schema.Transform(unseen));
        Assert.Contains("'g' at row 1", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void TransformReadsEachColumnOfTheFrameOnce()
    {
        const int Inputs = 50;
        var builder = new DesignMatrixBuilder();
        var series = new List<IReadOnlySeries>();
        for (var i = 0; i < Inputs; i++)
        {
            builder.Continuous($"x{i}", [0d]);
            series.Add(ReadOnlySeries.Create([(double)i], name: $"x{i}"));
        }

        // Another order, an unnamed column and a repeated name that the design does not use.
        series.Reverse();
        series.AddRange([ReadOnlySeries.Create([1d]), ReadOnlySeries.Create([1d], name: "other"), ReadOnlySeries.Create([1d], name: "other")]);
        var frame = new CountingFrame(series);
        var row = builder.Build().Schema.Transform(frame).RowSpan(0);
        Assert.Equal(Enumerable.Range(0, Inputs).Select(i => (double)i), row.ToArray());
        Assert.Equal(series.Count, frame.Reads);
    }

    [Fact]
    public void TransformNamesTheInputThatTheFrameLacksRepeatsOrStoresAsAnotherType()
    {
        var schema = new DesignMatrixBuilder().Continuous("x", [1d, 2]).Categorical("g", ["a", "b"], ["a", "b"], Coding.Sum()).Build().Schema;
        var x = ReadOnlySeries.Create([1d], name: "x");
        var g = ReadOnlySeries.Create(["a"], name: "g");
        AssertError("Missing input 'g'.", [x]);
        AssertError("Ambiguous input 'x'.", [x, g, x]);
        AssertError("Input 'x' requires Double values.", [ReadOnlySeries.Create([1], name: "x"), g]);
        AssertError("Input 'g' requires String values.", [x, ReadOnlySeries.Create([1], name: "g")]);

        void AssertError(string message, ReadOnlyDataFrame frame) =>
            Assert.StartsWith(message, Assert.Throws<ArgumentException>("data", () => schema.Transform(frame)).Message, StringComparison.Ordinal);
    }

    [Fact]
    public void EveryLayoutOfTheDestinationReceivesTheSameDesign()
    {
        double[] x = [1, double.NaN, 4, 7];
        string[] g = ["a", "b", "c", "d"];
        string[] h = ["r", "s", "t", "r"];
        var design = new DesignMatrixBuilder().Intercept().Continuous("x", x, Center.At(1), Scale.By(3))
            .Categorical("g", g, g, Coding.Treatment("b")).Categorical("h", h, ["r", "s", "t"], Coding.Sum())
            .Interaction("x", "g").Interaction("h", "x").Build();
        ReadOnlyDataFrame frame =
            [ReadOnlySeries.Create(h, name: "h"), ReadOnlySeries.Create(x, name: "x"), ReadOnlySeries.Create(g, name: "g")];
        const double No = double.NaN;
        double[] expected =
        [
            1, 0, 1, 0, 0, 1, 0, 0, 0, 0, 0, 0,
            1, No, 0, 0, 0, 0, 1, No, No, No, No, No,
            1, 1, 0, 1, 0, -1, -1, 0, 1, 0, -1, -1,
            1, 2, 0, 0, 1, 1, 0, 0, 0, 2, 2, 0,
        ];
        var actual = new double[expected.Length];
        design.AsTensorSpan().FlattenTo(actual);
        Assert.Equal(expected, actual);

        // Dense rows, padded rows, and columns after each other.
        foreach (var (rowStride, columnStride) in new[] { (12, 1), (15, 1), (1, 4), (26, 2) })
        {
            var storage = new double[110];
            Array.Fill(storage, -77);
            design.Schema.TransformInto(frame, new TensorSpan<double>(storage, [4, 12], [rowStride, columnStride]));
            for (var i = 0; i < expected.Length; i++)
            {
                var place = (i / 12 * rowStride) + (i % 12 * columnStride);
                Assert.Equal(expected[i], storage[place]);
                storage[place] = -77;
            }

            Assert.All(storage, value => Assert.Equal(-77, value));
        }
    }

    [Fact]
    public void InvalidDeclarationsDoNotCorruptTheBuilder()
    {
        var x = Series.Create([1d, 2], name: "x");
        var y = Series.Create([3d, 4], name: "y");
        var builder = new DesignMatrixBuilder().Continuous(x);
        Assert.Throws<ArgumentException>(() => builder.Continuous(x));
        Assert.Throws<ArgumentException>(() => builder.Interaction(x, y));
        Assert.Throws<ArgumentException>(() => builder.Continuous("z", new[] { 1 }));
        builder.Continuous(y).Continuous("alias", x);
        Assert.Throws<ArgumentException>(() => builder.Interaction(x, y));
        Assert.Throws<ArgumentException>(() => builder.Interaction("x", "x"));
        builder.Interaction("x", "y");
        Assert.Throws<ArgumentException>(() => builder.Interaction("y", "x"));
        Assert.Equal(4, builder.Build().ColumnCount);
    }

    [Fact]
    public void InterceptOnlyNeedsAnExplicitRowCount()
    {
        Assert.Throws<InvalidOperationException>(() => new DesignMatrixBuilder().Intercept().Build());
        var design = new DesignMatrixBuilder(2).Intercept().Build();
        var prediction = design.Schema.Transform(rowCount: 3);
        Assert.Equal(3, prediction.RowCount);
        Assert.Equal(1, prediction[2, 0]);
        Assert.Throws<ArgumentOutOfRangeException>(() => prediction.RowSpan(3));
    }

    private sealed class CountingFrame(List<IReadOnlySeries> series) : IReadOnlyDataFrame
    {
        public int Reads { get; private set; }

        public string? Name => null;

        public int Count => series.Count;

        public IReadOnlySeries this[int index]
        {
            get
            {
                Reads++;
                return series[index];
            }
        }

        public IReadOnlySeries? this[string name] => throw new NotSupportedException();

        public IEnumerable<IReadOnlySeries> GetReadOnlySeriesEnumerable() => throw new NotSupportedException();
    }
}
