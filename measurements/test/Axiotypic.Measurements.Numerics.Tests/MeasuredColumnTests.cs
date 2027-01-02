// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics;
using System.Reflection;
using Axiotypic.DataFrames;
using Axiotypic.Numerics;
using Axiotypic.Statistics;
using Axiotypic.Testing;
using Axiotypic.Values.Units;

namespace Axiotypic.Measurements.Numerics.Tests;

public class MeasuredColumnTests
{
    private static readonly DefinitionId Id = new("frequency", 1);
    private static readonly VariableDefinition<int> Counts =
        Variable.Numeric(new DefinitionId("counts", 1), MeasurementScale.Absolute, new NumericDomain<int>(0, 100));

    private static VariableDefinition<byte> Frequency(byte first, byte second, byte third) =>
        Variable.Categorical(Id, MeasurementScale.Ordinal,
            new Category<byte>("never", first, "Never"),
            new Category<byte>("sometimes", second, "Sometimes"),
            new Category<byte>("often", third, "Often"));

    [Theory]
    [InlineData(40, 10, 70)]
    [InlineData(1, 2, 100)]
    public void OrderedCodebookSurvivesRecodingAndUnusedLevels(byte first, byte second, byte third)
    {
        var definition = Frequency(first, second, third);
        byte[] codes = [first, third];
        var column = MeasuredColumn.Bind(definition, codes, "answer");
        codes[0] = second;

        Assert.Same(definition, column.Definition);
        Assert.Same(definition, column.SourceDefinition);
        Assert.True(column.Series.IsOrdinal);
        Assert.Equal<int>([1, 0, 1], column.Series.CategoryCounts());
        Assert.Equal("Sometimes", column.Series.ValueLabels[second]);
        Assert.True(column.TryQuantile(0.5, out var median));
        Assert.Equal(first, median);
        Assert.Equal(median, column.Series.CategoryMedian());
        var domain = Assert.IsType<CategoryDomain<byte>>(definition.Domain);
        Assert.True(domain.TryGetCategory(median, out var category));
        Assert.Equal("never", category.Key);
    }

    [Fact]
    public void NominalLabelsMayRepeatWithoutInventingAnOrder()
    {
        var definition = Variable.Categorical(Id, MeasurementScale.Nominal,
            new Category<string>("a", "A", "Same"), new Category<string>("b", "B", "Same"),
            new Category<string>("c", "C", "Third"));
        string[] values = ["C", "A", "A"];
        var column = MeasuredColumn.Bind(definition, values.AsSpan(0, 2), "answer");
        values[0] = "B";
        Assert.Equal("C", column.Series[0]);
        Assert.True(column.Series.IsCategorical);
        Assert.False(column.Series.IsOrdinal);
        Assert.Equal<int>([1, 0, 1], column.CategoryCounts());
        Assert.Empty(column.Series.ValueLabels);
        Assert.Equal("Same", column.Definition.DescribeDomain().Categories[1].Label);
        Assert.Throws<InvalidOperationException>(() => column.TryQuantile(0.5, out _));
    }

    [Theory]
    [InlineData(MeasurementScale.Nominal)]
    [InlineData(MeasurementScale.Ordinal)]
    public void AnAuthorCannotChooseCodesThatShareAHashInTheSeries(MeasurementScale scale)
    {
        const int Count = 2_000;
        ulong[] codes = [.. Enumerable.Range(1, Count).Select(i => ((ulong)i << 32) | (uint)i)];
        Assert.Single(codes.Select(code => code.GetHashCode()).Distinct());

        var definition = Variable.Categorical(Id, scale,
            [.. codes.Select((code, i) => new Category<ulong>($"k{i}", code, $"L{i}"))]);
        var column = MeasuredColumn.Bind(definition, codes, "codes");
        var categories = Assert.IsType<ReadOnlyCategorySet<ulong>>(column.Series.Categories);
        const BindingFlags Internal = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public;
        object comparers = categories.GetType().GetProperty("Comparers", Internal)!.GetValue(categories)!;
        var equality = (IEqualityComparer<ulong>)comparers.GetType().GetProperty("Equality", Internal)!.GetValue(comparers)!;
        Assert.InRange(codes.Select(equality.GetHashCode).Distinct().Count(), Count - 5, Count);

        Assert.Equal(scale == MeasurementScale.Ordinal, categories.IsOrdered);
        Assert.Equal(codes, categories);
        Assert.Equal(Enumerable.Repeat(1, Count), column.CategoryCounts());
    }

    [Fact]
    public void EveryPresentCodeIsCheckedAndInvalidRowsReportTheirOriginalIndex()
    {
        var definition = Frequency(40, 10, 70);
        Assert.Equal(1, Assert.Throws<ProjectionException>(() =>
            MeasuredColumn.Bind<byte>(definition, [40, 55], "rating")).SourceIndex);
        Assert.Equal(2, Assert.Throws<ProjectionException>(() =>
            MeasuredColumn.Project(Counts, [999, 0, -1], [false, true, true], "count", MissingRowHandling.Omit)).SourceIndex);
        Assert.Equal(0, Assert.Throws<ProjectionException>(() =>
            MeasuredColumn.Project(Counts, [999, -1], [false, true], "count", MissingRowHandling.Reject)).SourceIndex);
        Assert.Throws<ArgumentException>(() => MeasuredColumn.Bind(Counts, [1], " "));
        Assert.Throws<ArgumentException>(() => MeasuredColumn.Project(Counts, [1], [], "x", MissingRowHandling.Omit));
        Assert.Throws<ArgumentOutOfRangeException>(() => MeasuredColumn.Project(Counts, [], [], "x", (MissingRowHandling)255));
        var unsupported = Variable.Numeric(Id, MeasurementScale.Absolute, new NumericDomain<BigInteger>(0, 100));
        Assert.Throws<NotSupportedException>(() => MeasuredColumn.Bind(unsupported, [], "counts"));
    }

    [Fact]
    public void AnImpossibleSourceCountFailsBeforeReadingOrAllocatingRows()
    {
        foreach (var count in new[] { -1, int.MaxValue })
        {
            var source = new InvalidSource(count);
            Assert.Throws<ArgumentException>("source", () => MeasuredColumn.Project(source, "x", MissingRowHandling.Omit));
            Assert.Throws<ArgumentException>("source", () => MeasuredColumn.ProjectDouble(source, "x", MissingRowHandling.Omit));
        }
    }

    [Fact]
    public void AMissingDefinitionNamesTheSourceBeforeReadingRows()
    {
        var source = new InvalidSource(1) { Definition = null! };
        Assert.Throws<ArgumentException>("source", () => MeasuredColumn.Project(source, "x", MissingRowHandling.Omit));
        Assert.Throws<ArgumentException>("source", () => MeasuredColumn.ProjectDouble(source, "x", MissingRowHandling.Omit));
    }

    private sealed class InvalidSource(int count) : IMeasuredValues<decimal>
    {
        public VariableDefinition<decimal> Definition { get; init; } =
            Variable.Numeric(Id, MeasurementScale.Interval, new NumericDomain<decimal>(0, 1));

        public int Count => count;

        public bool TryGetValue(int index, out decimal value) => throw new InvalidOperationException("Unexpected read.");
    }

    [Fact]
    public void KeepingEveryRowNeedsNoArrayOfSourceIndices()
    {
        const int Count = 1_024;
        var values = new int[Count];
        var present = new bool[Count];
        Array.Fill(present, true);
        var bound = AllocationCounter.Allocated(() => MeasuredColumn.Bind(Counts, values, "bound"));
        var complete = AllocationCounter.Allocated(
            () => MeasuredColumn.Project(Counts, values, present, "complete", MissingRowHandling.Omit));
        present[1] = false;
        var masked = AllocationCounter.Allocated(
            () => MeasuredColumn.Project(Counts, values, present, "masked", MissingRowHandling.Preserve));

        // Allow the value snapshot, any validity mask and fixed costs, but no extra integer per row.
        const int Budget = (Count * sizeof(int)) + 1_024;
        Assert.Multiple(
            () => Assert.InRange(bound, 0, Budget),
            () => Assert.InRange(complete, 0, Budget),
            () => Assert.InRange(masked, 0, Budget + Count));
    }

    [Fact]
    public void SourceIndicesCoverExactlyTheRetainedRows()
    {
        int[] values = [1, 2, 3, 4];
        bool[] present = [true, true, false, true];
        var bound = MeasuredColumn.Bind(Counts, values, "bound");
        var masked = MeasuredColumn.Project(Counts, values, present, "masked", MissingRowHandling.Preserve);
        var omitted = MeasuredColumn.Project(Counts, values, present, "omitted", MissingRowHandling.Omit);

        foreach (var column in MeasuredFrame.Create(bound, masked).Columns)
        {
            Assert.Equal<int>([0, 1, 2, 3], column.SourceIndices);
            Assert.Equal(3, column.SourceIndices[^1]);
            Assert.Throws<ArgumentOutOfRangeException>(() => column.SourceIndices[-1]);
            Assert.Throws<ArgumentOutOfRangeException>(() => column.SourceIndices[values.Length]);
        }

        Assert.Equal<int>([0, 1, 3], omitted.SourceIndices);
        Assert.Equal<int>([1, 2, 4], omitted.Values);
        Assert.Throws<ArgumentException>("columns", () => MeasuredFrame.Create(bound, omitted));
        Assert.Throws<ArgumentException>("columns", () => MeasuredFrame.Create(omitted, masked));
    }

    [Fact]
    public void OmittingAnySubsetPreservesThePositionsOfTheRemainingValues()
    {
        int[] values = [0, 1, 2, 3, 4, 5];
        for (int bits = 0; bits < 1 << values.Length; bits++)
        {
            bool[] present = Array.ConvertAll(values, i => (bits & (1 << i)) != 0);
            var column = MeasuredColumn.Project(Counts, values, present, "x", MissingRowHandling.Omit);
            int[] expected = Array.FindAll(values, i => present[i]);
            Assert.Equal(expected, column.SourceIndices);
            Assert.Equal<int>(expected, column.Values);
            Assert.Equal(values.Length, column.SourceCount);
        }
    }

    [Fact]
    public void NaNCannotBeAnObservedValueOrAnUnusedCode()
    {
        var definition = Variable.Categorical(Id, MeasurementScale.Ordinal,
            new Category<Half>("a", Half.One, "A"), new Category<Half>("b", Half.NaN, "B"));
        Assert.Throws<ProjectionException>(() => MeasuredColumn.Bind(definition, [Half.NaN], "answer"));
        Assert.Throws<NotSupportedException>(() => MeasuredColumn.Bind(definition, [Half.One], "answer"));
    }

    [Fact]
    public void CountsReuseTheCodebookAndSkipPreservedPlaceholders()
    {
        const int Count = 1_024;
        var categories = Enumerable.Range(0, Count).Select(i => new Category<int>($"k{i}", Count - i - 1, "Label"));
        var definition = Variable.Categorical(Id, MeasurementScale.Nominal, categories.ToArray());
        var column = MeasuredColumn.Project(definition, [0, 0, 1], [false, true, true], "x", MissingRowHandling.Preserve);
        var counts = column.CategoryCounts();
        Assert.Equal(2, counts.Sum());
        Assert.Equal(1, counts[^1]);
        Assert.Equal(1, counts[^2]);

        // Allow the result and its array header, but no second array of codes or index.
        Assert.InRange(AllocationCounter.Allocated(() => column.CategoryCounts()), 0, (Count * sizeof(int)) + 128);
    }

    [Fact]
    public void PresentValuesExcludePlaceholdersButKeepObservedZeros()
    {
        var missing = MeasuredColumn.Project(Counts, [10, 0], [true, false], "x", MissingRowHandling.Preserve);
        var zero = MeasuredColumn.Project(Counts, [10, 0], [true, true], "x", MissingRowHandling.Preserve);

        Assert.Equal(10, missing.PresentValues().Mean());
        Assert.Equal(5, zero.PresentValues().Mean());
        Assert.Equal<int>([10, 0], missing.Values);
        Assert.Same(zero.Values, zero.PresentValues());
    }

    [Theory]
    [InlineData(MissingRowHandling.Omit)]
    [InlineData(MissingRowHandling.Preserve)]
    public void NoPresentValuesGiveAnEmptySeries(MissingRowHandling policy)
    {
        var empty = MeasuredColumn.Project(Counts, [], [], "empty", policy);
        var missing = MeasuredColumn.Project(Counts, [10, 0], [false, false], "missing", policy);

        foreach (var column in new[] { empty, missing })
        {
            var present = column.PresentValues();
            Assert.Empty(present);
            Assert.Throws<EmptySequenceException>(() => present.Mean());
            Assert.False(column.TryObservedQuantile(0.5, out var value));
            Assert.Equal(0, value);
            Assert.False(column.TryQuantile(0.5, out _));
        }
    }

    [Fact]
    public void PreservedValidityDistinguishesZeroAndCountsOnlyPresentCategories()
    {
        var definition = Frequency(0, 10, 70);
        byte[] values = [0, 255, 70, 255];
        bool[] present = [true, false, true, false];
        var result = MeasuredColumn.Project(definition, values, present, "rating", MissingRowHandling.Preserve);
        values[0] = 70;
        present[1] = true;
        Assert.Equal<byte>([0, 0, 70, 0], result.Values);
        Assert.Equal<bool>([true, false, true, false], result.Present);
        Assert.Equal(2, result.MissingCount);
        Assert.Empty(result.Exclusions);
        Assert.Equal<int>([1, 0, 1], result.CategoryCounts());
        var observed = result.PresentValues();
        Assert.Equal<byte>([0, 70], observed);
        Assert.Equal("rating", observed.Name);
        Assert.Equal("Sometimes", observed.ValueLabels[10]);
        Assert.Equal<int>([1, 0, 1], observed.CategoryCounts());
        Assert.False(result.TryObservedQuantile(0.5, out _));
        Assert.False(result.TryQuantile(0.5, out _));
        Assert.Equal("rating.present", result.Present!.Name);
        var frame = MeasuredFrame.Create(result);
        Assert.Equal(2, frame.Data.Count);
        Assert.Same(result.Present, frame.Data[1]);
    }

    [Fact]
    public void MissingPlaceholdersCannotViolateTheDomain()
    {
        var definition = Frequency(40, 10, 70);
        Assert.Equal(1, Assert.Throws<ProjectionException>(() =>
            MeasuredColumn.Project<byte>(definition, [40, 0], [true, false], "x", MissingRowHandling.Preserve)).SourceIndex);
        var valid = MeasuredColumn.Project<byte>(definition, [40], [true], "x", MissingRowHandling.Preserve);
        Assert.True(Assert.Single(valid.Present!));
        var omitted = MeasuredColumn.Project<byte>(definition, [0], [false], "x", MissingRowHandling.Omit);
        Assert.Empty(omitted.Values);
        Assert.Null(omitted.Present);
        Assert.Equal<int>([0, 0, 0], omitted.CategoryCounts());
        Assert.False(omitted.TryQuantile(0.5, out _));
        Assert.Equal(new ProjectionExclusion(0, ExclusionReason.Missing), Assert.Single(omitted.Exclusions));
    }

    [Fact]
    public void DecimalPrecisionAndOriginalUnitRemainExplicit()
    {
        var definition = Variable.Quantity(Id, MeasurementScale.Ratio, KnownUnits.Minute, new NumericDomain<decimal>(0, 2));
        decimal[] data = [1m, 1.0000000000000001m];
        bool[] present = [true, true];
        var exact = MeasuredColumn.Project(definition, data, present, "duration", MissingRowHandling.Reject);
        var rounded = MeasuredColumn.ProjectDouble(definition, data, present, "estimate", MissingRowHandling.Reject);
        Assert.Equal(2.0000000000000001m, exact.Values.SumChecked());
        Assert.Equal(1.00000000000000005m, exact.Values.Mean());
        Assert.Equal(ProjectionPrecision.Exact, exact.Precision);
        Assert.Equal(ProjectionPrecision.Approximate, rounded.Precision);
        Assert.Equal(rounded.Values[0], rounded.Values[1]);
        Assert.Equal(typeof(double), rounded.Values.ItemType);
        Assert.Equal(typeof(decimal), rounded.SourceDefinition.ValueType);
        Assert.Same(KnownUnits.Minute, rounded.SourceDefinition.StorageUnit);
        Assert.Equal(exact.SourceIndices, rounded.SourceIndices);
        Assert.Equal(1.0000000000000001m, data[1]);
        var categories = Variable.Categorical(Id, MeasurementScale.Ordinal,
            new Category<decimal>("a", data[0], "First"), new Category<decimal>("b", data[1], "Second"));
        Assert.Throws<NotSupportedException>(() => MeasuredColumn.ProjectDouble(categories, data, present, "x", MissingRowHandling.Reject));
    }

    [Fact]
    public void ApproximateProjectionKeepsExactlyTheSelectedPrefixAndChecksBeforeRounding()
    {
        var definition = Variable.Numeric(Id, MeasurementScale.Ratio, new NumericDomain<decimal>(0, 1));
        decimal[] data = [0.25m, 1.0000000000000001m, 0.5m, 1m];
        bool[] present = [true, false, true, true];
        var dense = MeasuredColumn.ProjectDouble(definition, data, present, "x", MissingRowHandling.Omit);
        Assert.Equal<double>([0.25, 0.5, 1.0], dense.Values);
        Assert.Equal<int>([0, 2, 3], dense.SourceIndices);
        var masked = MeasuredColumn.ProjectDouble(definition, data, present, "x", MissingRowHandling.Preserve);
        Assert.Equal<double>([0.25, 0, 0.5, 1.0], masked.Values);
        Assert.Equal(present, masked.Present);
        Assert.Equal<double>(dense.Values, masked.PresentValues());
        Assert.Same(dense.Values, dense.PresentValues());

        present[1] = true;
        Assert.Equal(1, Assert.Throws<ProjectionException>(() =>
            MeasuredColumn.ProjectDouble(definition, data, present, "x", MissingRowHandling.Omit)).SourceIndex);
        Assert.False(masked.Present![1]);
        var sparse = MeasuredColumn.ProjectDouble(definition, data, [false, false, true, false], "x", MissingRowHandling.Omit);
        Assert.Equal(0.5, Assert.Single(sparse.Values));
        Assert.Equal(2, Assert.Single(sparse.SourceIndices));
    }

    [Fact]
    public void NumericOrdinalQuantilesUseObservedRanksWithoutInterpolation()
    {
        var definition = Variable.Numeric(Id, MeasurementScale.Ordinal, new NumericDomain<ulong>(0, ulong.MaxValue));
        var column = MeasuredColumn.Bind(definition, [ulong.MaxValue, ulong.MaxValue - 1], "rank");
        Assert.False(column.Series.IsCategorical);
        Assert.True(column.TryQuantile(0.5, out var median));
        Assert.Equal(ulong.MaxValue - 1, median);
        Assert.True(column.TryQuantile(1, out var maximum));
        Assert.Equal(ulong.MaxValue, maximum);
        Assert.Equal(ulong.MaxValue, column.Values[0]);
        Assert.Throws<ArgumentOutOfRangeException>(() => column.TryQuantile(double.NaN, out _));
    }
}
