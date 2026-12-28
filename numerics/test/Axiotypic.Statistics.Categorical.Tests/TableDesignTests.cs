// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics;
using Axiotypic.DataFrames;
using Axiotypic.Statistics.Modeling;
using Axiotypic.Statistics.Modeling.Tables;

namespace Axiotypic.Statistics.Categorical.Tests;

public sealed class TableDesignTests
{
    [Fact]
    public void C09ColumnProductsRecoverPairMarginsInTheDeclaredOrder()
    {
        var a = TableAxis.Create<int>("A", [0, 1]);
        var b = TableAxis.Create<int>("B", [0, 1]);
        var c = TableAxis.Create<int>("C", [0, 1]);
        var table = CountTable.Create([a, b, c], [46, 9, 34, 29, 32, 19, 28, 37]);
        var terms = GeneratorSet.Maximal(Generator.Of(c, b), Generator.Of(c, a));
        var spec = LogLinearSpec.Create(table, terms, SamplingPlan.FixedBy(a, b));
        var design = spec.Compile();
        // Intercept, A, B, C, AB, AC, BC. Each score is the sum at the positive levels of its term.
        long[] statistics = [234, 116, 128, 94, 65, 56, 66];
        for (var j = 0; j < statistics.Length; j++)
        {
            var column = design.GetColumn(j);
            long statistic = 0;
            for (var i = 0; i < 8; i++)
            {
                statistic += design.Counts[i] * (long)column[i];
                Assert.Equal(column[i], design.EvaluateCell(i, j));
            }

            Assert.Equal(statistics[j], statistic);
        }

        SameSpace(spec, 7);
    }

    [Theory]
    [InlineData(1, 5)]
    [InlineData(2, 11)]
    [InlineData(3, 15)]
    [InlineData(4, 16)]
    public void C11AllOrdersHaveTheExpectedSpaceAndSignedProducts(int order, int width)
    {
        var axes = Enumerable.Range(0, 4).Select(i => TableAxis.Create<int>($"x{i}", [0, 1])).ToArray();
        var table = CountTable.Create(axes, Enumerable.Repeat(1L, 16).ToArray());
        var generators = Enumerable.Range(1, 15).Where(bits => BitOperations.PopCount((uint)bits) == order)
            .Select(bits => Generator.Of(axes.Where((_, i) => (bits & (8 >> i)) != 0).ToArray())).ToArray();
        var spec = LogLinearSpec.Create(table, GeneratorSet.Maximal(generators), SamplingPlan.Poisson);
        SameSpace(spec, width);

        var sum = spec.Compile(CodingOptions.Sum);
        var treatment = spec.Compile();
        for (var j = 0; j < width; j++)
        {
            var bits = sum.Columns[j].Term.AxisIndices.Sum(index => 8 >> index);
            for (var cell = 0; cell < 16; cell++)
            {
                var odd = (BitOperations.PopCount((uint)(cell & bits)) & 1) != 0;
                Assert.Equal(odd ? -1 : 1, sum.EvaluateCell(cell, j));
                Assert.Equal((cell & bits) == bits ? 1 : 0, treatment.EvaluateCell(cell, j));
            }
        }
    }

    [Fact]
    public void C29AnAliasedProductAndItsMainEffectBothSurviveCompilation()
    {
        var s = TableAxis.Create<int>("S", [0, 1]);
        var a = TableAxis.Create<int>("A", [0, 1]);
        var h = TableAxis.Create<int>("H", [0, 1, 2, 3]);
        var mask = CellMask.Create(Enumerable.Range(0, 16).Select(i => i != 3 && i != 7).ToArray());
        var table = CountTable.Create([s, a, h], new long[16], mask);
        var all = GeneratorSet.Maximal(Generator.Of(s, a), Generator.Of(s, h), Generator.Of(a, h));
        var spec = LogLinearSpec.Create(table, all, SamplingPlan.Poisson);
        var design = spec.Compile();
        Assert.Equal(14, design.RowToCell.Length);
        Assert.Equal(13, design.Columns.Count);
        Assert.Equal(12, ExactRank(Columns(design)));
        // H=3 implies S=1 on support. Their product still differs at the omitted full cell 3.
        Assert.Equal(design.GetColumn(5), design.GetColumn(9));
        Assert.Equal(1, design.EvaluateCell(3, 5));
        Assert.Equal(0, design.EvaluateCell(3, 9));
        Assert.Equal(-1, design.CellToRow[3]);
        Assert.Equal(-1, design.CellToRow[7]);
        var reduced = GeneratorSet.Maximal(Generator.Of(s, a), Generator.Of(h));
        SameSpace(LogLinearSpec.Create(table, reduced, SamplingPlan.Poisson), 7);
    }

    [Fact]
    public void C35MixedKeysAndArbitraryReferencesRetainTheSameHierarchy()
    {
        var a = TableAxis.Create<int>("one:two", [1, 2]);
        var b = TableAxis.Create<string>("b", ["blue", "red", "green"]);
        var c = TableAxis.Create<int>("c", [1, 2]);
        var d = TableAxis.Create<int>("d", [0, 1, 2, 3]);
        var counts = new long[12];
        var pairTable = CountTable.Create([b, d], counts);
        var main = GeneratorSet.Maximal(Generator.Of(b), Generator.Of(d));
        SameSpace(LogLinearSpec.Create(pairTable, main, SamplingPlan.Poisson), 6);
        SameSpace(LogLinearSpec.Create(pairTable, GeneratorSet.Maximal(Generator.Of(b, d)), SamplingPlan.Poisson), 12);

        var table = CountTable.Create([a, b, c], counts);
        var pairs = GeneratorSet.Maximal(Generator.Of(b, c), Generator.Of(a, c), Generator.Of(a, b));
        var spec = LogLinearSpec.Create(table, pairs, SamplingPlan.Poisson);
        SameSpace(spec, 10);
        var choices = CodingOptions.Sum.With(b, Coding.Treatment("red"));
        var mixed = spec.Compile(choices);
        Assert.Equal(1, mixed.Coding[1].ReferenceIndex);
        Assert.Equal(CodingKind.Sum, mixed.Coding[0].Kind);
        Assert.Null(mixed.Coding[0].ReferenceIndex);
        Assert.Equal(0, spec.Compile().Coding[1].ReferenceIndex);
        Assert.Equal(10, ExactRank(Columns(spec.Compile()).Concat(Columns(mixed)).ToArray()));

        var triple = GeneratorSet.Maximal(Generator.Of(c, b, a));
        var full = LogLinearSpec.Create(table, triple, SamplingPlan.Poisson);
        SameSpace(full, 12);
        var design = full.Compile(choices);
        var builder = new DesignMatrixBuilder().Intercept();
        for (var j = 1; j < design.Columns.Count; j++)
            builder.Continuous<double>($"term{j}", design.GetColumn(j));
        var matrix = builder.Build();
        Assert.Equal(12, matrix.ColumnCount);
        for (var row = 0; row < matrix.RowCount; row++)
        {
            for (var j = 0; j < matrix.ColumnCount; j++)
                Assert.Equal(design.EvaluateCell(design.RowToCell[row], j), matrix[row, j]);
        }

        Assert.Equal([0, 2, 0], design.Columns[^1].LevelIndices);
        Assert.Equal([0, 1, 2], design.Columns[^1].Term.AxisIndices);
        Assert.Equal(-1, design.EvaluateCell(5, 11));
        Assert.Equal(1, design.EvaluateCell(11, 11));
    }

    [Fact]
    public void C35OffDiagonalOffsetsAndCountsUseTheSameRowsAfterExclusions()
    {
        var a = TableAxis.Create<int>("a", [0, 1, 2]);
        var b = TableAxis.Create<int>("b", [0, 1, 2]);
        var support = CellMask.Create([true, true, true, false, true, true, false, false, true]);
        var table = CountTable.Create([a, b], [2, 0, 3, 0, 4, 5, 0, 0, 0], support);
        var offset = Offset.LogExposure([1, 2, 2, 1, 1, 2, 1, 1, 1]);
        var spec = LogLinearSpec.Create(table, GeneratorSet.Maximal(Generator.Of(b)), SamplingPlan.FixedBy(a), offset);
        var design = spec.Compile();
        Assert.Equal([0, 1, 2, 4, 5], design.RowToCell.ToArray());
        Assert.Equal([0, 1, 2, -1, 3, 4, -1, -1, -1], design.CellToRow.ToArray());
        Assert.Equal([2L, 0L, 3L, 4L, 5L], design.Counts.ToArray());
        Assert.Equal([0.0, Math.Log(2), Math.Log(2), 0.0, Math.Log(2)], design.Offsets.ToArray());
        Assert.True(design.Spec.Sample.IsEmptyStratum(2));
        Assert.True(design.Spec.Table.Support[8]);
        Assert.False(design.Spec.Table.Support[7]);
    }

    [Fact]
    public void RowsCanBeMappedBackToKeyedInputAfterAChangeOfAxisOrder()
    {
        var a = TableAxis.Create<int>("a", [1, 2, 3]);
        var b = TableAxis.Create<int>("b", [0, 1]);
        var frame = ReadOnlyDataFrame.Create(
            ReadOnlySeries.Create([3, 1], "a"), ReadOnlySeries.Create([1, 0], "b"),
            ReadOnlySeries.Create([5_000_000_000L, 2L], "n"));
        var table = CountTable.FromCells(frame, [a, b], "n").Reorder(b, a);
        var terms = GeneratorSet.Maximal(Generator.Of(b));
        var design = LogLinearSpec.Create(table, terms, SamplingPlan.FixedBy(a)).Compile();
        Assert.Equal([0, 2, 3, 5], design.RowToCell.ToArray());
        Assert.Equal(3, design.CellToRow[table.SourceRowMap[0]]);
        Assert.Equal(0, design.CellToRow[table.SourceRowMap[1]]);
        Assert.Equal(-1, design.CellToRow[table.OriginalCellMap[2]]);
        Assert.Equal([2L, 0L, 0L, 5_000_000_000L], design.Counts.ToArray());
        Assert.True(design.Offsets.IsEmpty);

        var empty = CountTable.Create([a, b], new long[6]);
        var noRows = LogLinearSpec.Create(empty, terms, SamplingPlan.FixedBy(a)).Compile();
        Assert.True(noRows.RowToCell.IsEmpty);
        Assert.All(noRows.CellToRow.ToArray(), row => Assert.Equal(-1, row));
        Assert.Empty(noRows.GetColumn(0));
    }

    [Fact]
    public void TreatmentSnapshotsTheChosenLevelEvenWhenTheLookupKeyChanges()
    {
        var axis = TableAxis.Create<MutableKey>("a", [new(), new() { Value = 1 }]);
        var table = CountTable.Create([axis], [2, 1]);
        var spec = LogLinearSpec.Create(table, GeneratorSet.Maximal(Generator.Of(axis)), SamplingPlan.Poisson);
        var key = new MutableKey { Value = 1 };
        var coding = CodingOptions.Sum.With(axis, Coding.Treatment(key));
        key.Value = 0;
        Assert.Equal(1, spec.Compile(coding).Coding[0].ReferenceIndex);
        key.Value = 2;
        Assert.Equal([1d, 0d], spec.Compile(coding).GetColumn(1));
    }

    private sealed record MutableKey
    {
        public int Value { get; set; }
    }

    [Fact]
    public void SingletonAxesAndAnEmptyProfileLeaveEveryCandidateProductVisible()
    {
        var axes = Enumerable.Range(0, 12).Select(i =>
            TableAxis.Create<int>($"x{i}", i is 2 or 7 ? [0] : [0, 1])).ToArray();
        var counts = new long[1024];
        counts[0] = 1;
        var table = CountTable.Create(axes, counts);
        var terms = GeneratorSet.Maximal(Generator.Of(axes));
        var spec = LogLinearSpec.Create(table, terms, SamplingPlan.FixedBy(axes[0]));
        var design = spec.Compile();
        Assert.Equal(4096, spec.Terms.Count);
        Assert.Equal(1024, design.Columns.Count);
        Assert.Equal([0, 1, 3, 4, 5, 6, 8, 9, 10, 11], design.Columns[^1].Term.AxisIndices);
        Assert.Equal(Enumerable.Range(0, 512), design.RowToCell.ToArray());
        Assert.Equal(new double[512], design.GetColumn(1023));
        Assert.Equal(-1, design.CellToRow[1023]);
        Assert.Equal(1, design.EvaluateCell(1023, 1023));
        Assert.Equal(-1, spec.Compile(CodingOptions.Sum).EvaluateCell(1022, 1023));
    }

    [Fact]
    public void UnknownCodingsAndInvalidPositionsFailWithoutChangingTheSpec()
    {
        var a = TableAxis.Create<int>("a", [10, 20]);
        var b = TableAxis.Create<int>("b", [1, 2]);
        var other = TableAxis.Create<int>("a", [20, 10]);
        var table = CountTable.Create([a], [0, 1]);
        var spec = LogLinearSpec.Create(table, GeneratorSet.Maximal(Generator.Of(a)), SamplingPlan.Poisson);
        Assert.Throws<ArgumentException>(() => CodingOptions.Sum.With(a, Coding.Treatment(10L)));
        Assert.Throws<ArgumentException>(() => CodingOptions.Sum.With(a, Coding.Treatment(9)));
        Assert.Throws<ArgumentException>(() => CodingOptions.Sum.With(a, Coding.Indicators()));
        Assert.Throws<ArgumentException>("coding", () => spec.Compile(CodingOptions.Treatment.With(b, Coding.Sum())));
        Assert.Throws<ArgumentException>("coding", () => spec.Compile(CodingOptions.Sum.With(other, Coding.Sum())));
        var design = spec.Compile();
        Assert.Throws<ArgumentOutOfRangeException>(() => design.GetColumn(2));
        Assert.Throws<ArgumentOutOfRangeException>(() => design.EvaluateCell(-1, 0));
        Assert.Throws<ArgumentOutOfRangeException>(() => design.EvaluateCell(0, 2));
        var column = design.GetColumn(0);
        column[0] = 17;
        Assert.Equal(1, design.EvaluateCell(0, 0));
    }

    private static double[][] Columns(TableDesign design) =>
        Enumerable.Range(0, design.Columns.Count).Select(design.GetColumn).ToArray();

    private static void SameSpace(LogLinearSpec spec, int expected)
    {
        var reference = Columns(spec.Compile());
        var sum = Columns(spec.Compile(CodingOptions.Sum));
        Assert.Equal(expected, reference.Length);
        Assert.Equal(expected, ExactRank(reference));
        Assert.Equal(expected, ExactRank(sum));
        Assert.Equal(expected, ExactRank([.. reference, .. sum]));
    }

    // Test oracle for small integer contrasts. Cross-multiply rows without division or a floating-point threshold.
    private static int ExactRank(double[][] columns)
    {
        Assert.All(columns, column => Assert.All(column, value => Assert.True(value is -1 or 0 or 1)));
        var rows = Enumerable.Range(0, columns[0].Length)
            .Select(i => columns.Select(c => new BigInteger(c[i])).ToArray()).ToArray();
        var rank = 0;
        for (var j = 0; j < columns.Length && rank < rows.Length; j++)
        {
            var pivot = Array.FindIndex(rows, rank, row => !row[j].IsZero);
            if (pivot < 0)
                continue;
            (rows[rank], rows[pivot]) = (rows[pivot], rows[rank]);
            for (var i = rank + 1; i < rows.Length; i++)
            {
                var multiplier = rows[i][j];
                if (multiplier.IsZero)
                    continue;
                for (var k = j; k < columns.Length; k++)
                    rows[i][k] = rows[rank][j] * rows[i][k] - multiplier * rows[rank][k];
            }

            rank++;
        }

        return rank;
    }
}
