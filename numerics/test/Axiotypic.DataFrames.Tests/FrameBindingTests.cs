// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Collections;
using Axiotypic.Collections.Generic;

namespace Axiotypic.DataFrames;

public sealed class FrameBindingTests
{
    [Fact]
    public void TryGetSeriesChecksTheNameBeforeCallingACustomIndexer()
    {
        var frame = new CountingFrame();
        Assert.Throws<ArgumentNullException>("name", () => frame.TryGetSeries(null!, out _));
    }

    [Fact]
    public void TypedLookupsReadTheInterfaceNameOfACustomReadOnlySeries()
    {
        var series = new NamedSeries();
        var frame = ReadOnlyDataFrame.Create(series);
        var site = Col.Named<int>("site");
        var schema = FrameSchema.Create(site);
        Assert.Same(series, frame.Column(site));
        Assert.Same(series, frame.Bind(schema).Column(site));

        series.Alias = "clinic";
        Assert.Throws<ArgumentException>("frame", () => frame.Column(site));
        Assert.Throws<ArgumentException>("frame", () => frame.Bind(schema));
        Assert.Same(series, frame.Column<int>("clinic"));
    }

    [Fact]
    public void TypedLookupReportsTheFirstTwoMatchesAndTheIndexerReturnsTheFirst()
    {
        ReadOnlyDataFrame frame =
        [
            ReadOnlySeries.Create([1], "site"),
            ReadOnlySeries.Create([2], "Site"),
            ReadOnlySeries.Create(["A"], "site"),
            ReadOnlySeries.Create([3], "site"),
        ];

        Assert.Same(frame[0], frame["site"]);
        Assert.Same(frame[1], frame.Column<int>("Site"));
        var error = Assert.Throws<ArgumentException>("frame", () => frame.Column<string>("site"));
        Assert.Contains("Columns 0 and 2", error.Message, StringComparison.Ordinal);
        var issue = Assert.Single(frame.Check(FrameSchema.Create(Col.Named<string>("site"))).Issues);
        Assert.Equal(0, issue.Index);
        Assert.Equal(2, issue.SecondIndex);
    }

    [Fact]
    public void TheSameReferencesWorkInEitherOrderWithoutConvertingOrCopying()
    {
        var site = Col.Named<string>("site");
        var hours = Col.Named<double>("hours");
        var schema = FrameSchema.Create(site, hours);
        var times = Series.Create([1.0, 3.0], "hours");
        DataFrame frame = [times, Series.Create(["A", "B"], "site")];
        ReadOnlyDataFrame other = [ReadOnlySeries.Create(["C"], "site"), ReadOnlySeries.Create([4.0], "hours")];

        var binding = frame.Bind(schema, exact: true);
        Assert.Equal(2, binding.RowCount);
        Assert.Same(times, binding.Column(hours));
        Assert.Same(times, binding.Column(Col.Named<double>("hours")));
        Assert.Same(times, frame.Column<double>("hours"));
        Assert.Same(times, frame.Column(hours));
        Assert.Same(times, frame.Column<double>(0));
        Assert.Same(other[1], other.Bind(schema).Column(hours));
        Assert.Equal("C", other.Column(site)[0]);

        times[0] = 9;
        frame["hours"] = Series.Create([5.0, 6.0]);
        Assert.Equal(9, binding.Column(hours)[0]);
        Assert.Equal(5, frame.Column(hours)[0]);
        Assert.Equal(5, frame.Bind(schema).Column(hours)[0]);
        frame["hours"] = Series.Create([5, 6]);
        Assert.False(frame.Check(schema).IsValid);
        Assert.Throws<ArgumentException>("frame", () => frame.Column(hours));
        Assert.Throws<ArgumentException>("reference", () => binding.Column(Col.Named<int>("hours")));
        Assert.Throws<ArgumentException>("reference", () => binding.Column(Col.Named<int>("other")));
    }

    [Fact]
    public void APreviouslyBoundNameStillSelectsTheOriginalSeriesAfterARename()
    {
        var hours = Col.Named<double>("hours");
        var schema = FrameSchema.Create(hours);
        var times = Series.Create([2.0], "hours");
        var frame = DataFrame.Create(times);
        var bound = frame.Bind(schema);
        var description = Assert.Single(frame.DescribeColumns());

        times.Name = "duration";
        Assert.Equal("hours", description.Name);
        Assert.Same(times, bound.Column(hours));
        Assert.Same(times, frame.Column<double>("duration"));
        Assert.Equal(FrameIssueCode.Missing, Assert.Single(frame.Check(schema).Issues).Code);
        Assert.Throws<ArgumentException>("frame", () => frame.Bind(schema));
    }

    [Fact]
    public void DirectAndBoundLookupsAllocateNothingAfterBinding()
    {
        var fee = Col.Named<NaValue<decimal>>("fee");
        NaValue<decimal>[] values = [0m, default, 12.50m];
        var frame = ReadOnlyDataFrame.Create(ReadOnlySeries.Create(values, "fee"));
        var bound = frame.Bind(FrameSchema.Create(fee));
        _ = frame.Column(fee);
        _ = bound.Column(fee);

        var before = AllocationCounter.Start();
        var direct = frame.Column(fee);
        var selected = bound.Column(fee);
        var allocated = GC.GetAllocatedBytesForCurrentThread() - before;

        Assert.Equal(0, allocated);
        Assert.Same(direct, selected);
        Assert.True(selected[1].IsNa);
        Assert.Equal(2, selected[2].Value.Scale);
    }

    [Fact]
    public void AmbiguityPrecedesTypeAndTheOriginalIndexersStillChooseTheFirst()
    {
        var hours = Col.Named<double>("hours");
        ReadOnlyDataFrame frame =
        [
            ReadOnlySeries.Create([1], "hours"),
            ReadOnlySeries.Create([2.0], "Hours"),
            ReadOnlySeries.Create([3.0], "hours"),
            ReadOnlySeries.Create([4.0], "hours"),
            ReadOnlySeries.Create([5.0]),
        ];
        Assert.Same(frame[0], frame["hours"]);
        Assert.Equal(2, frame.Column<double>("Hours")[0]);
        var error = Assert.Throws<ArgumentException>("frame", () => frame.Column(hours));
        Assert.Contains("0 and 2", error.Message, StringComparison.Ordinal);
        Assert.Contains("hours", error.Message, StringComparison.Ordinal);
        Assert.Equal(3, frame.Column<double>(2)[0]);
        Assert.Equal(5, frame.Column<double>(4)[0]);
        Assert.Throws<ArgumentOutOfRangeException>("index", () => frame.Column<int>(-1));
        Assert.Throws<ArgumentOutOfRangeException>("index", () => frame.Column<int>(frame.Count));
        Assert.Throws<ArgumentException>("frame", () => frame.Column<double>(0));

        DataFrame mutable = [Series.Create([1], "x"), Series.Create(["a"], "x")];
        Assert.Same(mutable[0], mutable["x"]);
        Assert.Throws<ArgumentException>("frame", () => mutable.Column<int>("x"));
        Assert.Equal("a", mutable.Column<string>(1)[0]);
    }

    [Fact]
    public void ACheckReportsAllRequirementsInOrderThenEveryExtraColumn()
    {
        var schema = FrameSchema.Create(Col.Named<int>("id"), Col.Named<double>("hours"), Col.Named<NaValue<decimal>>("fee"));
        ReadOnlyDataFrame frame =
        [
            ReadOnlySeries.Create([1.0], "hours"),
            ReadOnlySeries.Create([12.50m], "fee"),
            ReadOnlySeries.Create([1], "ID"),
            ReadOnlySeries.Create([2], "hours"),
            ReadOnlySeries.Create([3], "hours"),
            ReadOnlySeries.Create([4]),
        ];
        var check = frame.Check(schema);
        Assert.False(check.IsValid);
        Assert.Equal([FrameIssueCode.Missing, FrameIssueCode.Ambiguous, FrameIssueCode.WrongType],
            check.Issues.Select(i => i.Code));
        Assert.Equal("id", check.Issues[0].Name);
        Assert.Null(check.Issues[0].Index);
        Assert.Equal(0, check.Issues[1].Index);
        Assert.Equal(3, check.Issues[1].SecondIndex);
        Assert.Equal(typeof(decimal), check.Issues[2].ActualType);
        Assert.Equal(typeof(NaValue<decimal>), check.Issues[2].ExpectedType);
        var wrong = Assert.Throws<ArgumentException>("frame", () => frame.Column<NaValue<decimal>>("fee"));
        Assert.Contains("Decimal", wrong.Message, StringComparison.Ordinal);
        Assert.Contains("NaValue", wrong.Message, StringComparison.Ordinal);
        Assert.Throws<ArgumentException>("frame", () => frame.Bind(schema));

        var exact = frame.Check(schema, exact: true);
        Assert.Equal(5, exact.Issues.Count);
        Assert.All(exact.Issues.Skip(3), issue => Assert.Equal(FrameIssueCode.Unexpected, issue.Code));
        Assert.Equal("ID", exact.Issues[3].Name);
        Assert.Equal(2, exact.Issues[3].Index);
        Assert.Null(exact.Issues[4].Name);
        Assert.Equal(5, exact.Issues[4].Index);
        var fee = Col.Named<decimal>("fee");
        var onlyFee = FrameSchema.Create(fee);
        Assert.True(frame.Check(onlyFee).IsValid);
        Assert.Same(frame[1], frame.Bind(onlyFee).Column(fee));
        Assert.Throws<ArgumentException>("frame", () => frame.Bind(onlyFee, exact: true));
    }

    [Fact]
    public void ACollectionCastCannotChangeTheResultsOfAFrame()
    {
        var frame = ReadOnlyDataFrame.Create(ReadOnlySeries.Create([1], "id"));
        var check = frame.Check(FrameSchema.Create(Col.Named<int>("missing")));
        var id = Col.Named<int>("id");
        var join = frame.JoinWithPositions(frame, id, id, JoinKind.Inner, JoinRelationship.OneToOne, 1);
        foreach (var result in new object[] { check.Issues, frame.DescribeColumns(), frame.Profile(), join.LeftRows, join.RightRows })
        {
            Assert.Throws<NotSupportedException>(() => ((ICollection)result).SyncRoot);
            Assert.Throws<NotSupportedException>(() => ((IList)result).Clear());
            Assert.Throws<NotSupportedException>(() => ((IList)result)[0] = null);
        }

        Assert.False(check.IsValid);
    }

    [Fact]
    public void ReferencesAndSchemasValidateNamesTypesAndOwnership()
    {
        Assert.Throws<ArgumentNullException>("name", () => Col.Named<int>(null!));
        Assert.Throws<ArgumentException>("name", () => Col.Named<int>(" \t"));
        Assert.Throws<ArgumentException>("name", () => ReadOnlyDataFrame.Empty.Column<int>(""));
        Assert.Throws<ArgumentException>(() => Col.Named<Guid>("id"));
        Assert.Throws<ArgumentException>(() => ReadOnlyDataFrame.Empty.Column<Guid>("id"));
        Assert.Throws<ArgumentException>("fields", () => FrameSchema.Create(new Field("id", typeof(Guid))));
        Assert.Throws<ArgumentException>("fields", () => FrameSchema.Create(new Field(" ", typeof(int))));
        Assert.Throws<ArgumentException>("fields", () => FrameSchema.Create(Col.Named<string>("id"), Col.Named<int>("id")));
        Assert.Throws<ArgumentNullException>("fields", () => FrameSchema.Create(null!));
        Assert.Throws<ArgumentNullException>("fields", () => FrameSchema.Create([null!]));
        Assert.Throws<ArgumentNullException>("reference", () => ReadOnlyDataFrame.Empty.Column((ColumnRef<int>)null!));
        Assert.Throws<ArgumentNullException>("schema", () => ReadOnlyDataFrame.Empty.Bind(null!));
        Assert.Throws<ArgumentNullException>("schema", () => ReadOnlyDataFrame.Empty.Check(null!));
        Assert.Throws<ArgumentNullException>("frame", () => DataFrameExtensions.Column<int>(null!, "id"));
        Assert.Throws<ArgumentNullException>("frame", () => DataFrameExtensions.DescribeColumns(null!));

        var id = new Field("id", typeof(int));
        IFrameField[] fields = [id, Col.Named<int>("ID")];
        var schema = FrameSchema.Create(fields);
        id.Name = "changed";
        id.ItemType = typeof(double);
        fields[1] = id;
        Assert.Equal(["id", "ID"], schema.Fields.Select(f => f.Name));
        ReadOnlyDataFrame frame = [ReadOnlySeries.Create([1], "ID"), ReadOnlySeries.Create([2], "id")];
        Assert.Equal(2, frame.Bind(schema).Column(Col.Named<int>("id"))[0]);
    }

    [Fact]
    public void AnEmptyFrameDiffersFromAFrameWithAnEmptyColumn()
    {
        var empty = ReadOnlyDataFrame.Empty;
        var none = FrameSchema.Create();
        Assert.True(empty.Check(none, exact: true).IsValid);
        Assert.Equal(0, empty.Bind(none).RowCount);
        Assert.Empty(empty.DescribeColumns());
        var schema = FrameSchema.Create(Col.Named<double>("hours"));
        Assert.Equal(FrameIssueCode.Missing, Assert.Single(empty.Check(schema).Issues).Code);
        Assert.Throws<ArgumentException>("frame", () => empty.Column<double>("hours"));
        var named = ReadOnlyDataFrame.Create(ReadOnlySeries.Create(Array.Empty<double>(), "hours"));
        Assert.True(named.Check(schema, exact: true).IsValid);
        Assert.Empty(named.Column<double>("hours"));
        Assert.False(named.Check(none, exact: true).IsValid);
    }

    [Fact]
    public void InspectionAndBindingReadEachColumnOnceAndNeverReadACell()
    {
        var levels = ReadOnlyCategorySet.CreateOrdered("low", "high");
        var site = new ReadOnlySeries<string>(["high"], name: "site", categories: levels);
        var hours = new MetadataOnly();
        var frame = new CountingFrame(hours, site);
        var time = Col.Named<double>("hours");
        var place = Col.Named<string>("site");
        var schema = FrameSchema.Create(place, time);

        var description = frame.DescribeColumns();
        Assert.Equal(2, frame.Reads);
        Assert.Equal(1, description[1].Index);
        Assert.Equal("site", description[1].Name);
        Assert.Equal(typeof(string), description[1].ItemType);
        Assert.Equal(1, description[1].Length);
        Assert.True(description[1].IsCategorical);
        Assert.True(description[1].IsOrdinal);
        Assert.Same(levels, description[1].Categories);
        Assert.False(description[0].IsCategorical);
        Assert.True(frame.Check(schema, exact: true).IsValid);
        Assert.Equal(4, frame.Reads);
        var binding = frame.Bind(schema);
        Assert.Same(hours, binding.Column(time));
        Assert.Same(site, binding.Column(place));
        Assert.Equal(6, frame.Reads);
        Assert.Same(hours, frame.Column(time));
        Assert.Equal(8, frame.Reads);
        Assert.Same(site, frame.Column<string>(1));
        Assert.Equal(10, frame.Reads);
    }

    [Fact]
    public void CustomFieldsSupportEverySeriesTypeIncludingThe128BitIntegers()
    {
        foreach (var tag in Enum.GetValues<SeriesDataType>())
        {
            var type = Series.GetType(tag);
            var schema = FrameSchema.Create(new Field("value", type));
            var reference = Assert.Single(schema.Fields);
            Assert.Equal("value", reference.Name);
            Assert.Equal(type, reference.ItemType);
        }
    }

    [Fact]
    public void ACustomFieldRequiresTheSameTypedSeriesAsANamedReference()
    {
        // The metadata promises integers but this implementation supplies only IReadOnlySeries<double>.
        var frame = new CountingFrame(new MetadataOnly { ItemType = typeof(int) });
        var hours = Col.Named<int>("hours");
        foreach (var schema in new[] { FrameSchema.Create(hours), FrameSchema.Create(new Field("hours", typeof(int))) })
        {
            var issue = Assert.Single(frame.Check(schema).Issues);
            Assert.Equal(FrameIssueCode.WrongType, issue.Code);
            Assert.Throws<ArgumentException>("frame", () => frame.Bind(schema));
        }
    }

    [Fact]
    public void AnUnsupportedCustomElementTypeIsRejectedBeforeBinding()
    {
        var frame = new CountingFrame(new MetadataOnly { ItemType = typeof(Guid) });
        Assert.Throws<ArgumentException>("frame", () => frame.Column<double>("hours"));
        Assert.Throws<ArgumentException>("frame", () => frame.Bind(FrameSchema.Create(Col.Named<double>("hours"))));
    }

    [Fact]
    public void ACallerCanChangeColumnLengthsThroughTheSharedList()
    {
        var times = Series.Create([1.0, 2.0], "hours");
        ListCollection<Series> columns = [Series.Create([1, 2], "id"), times];
        var frame = DataFrame.Create(columns);
        var hours = Col.Named<double>("hours");
        var schema = FrameSchema.Create(hours);
        var original = frame.Bind(schema);

        columns[0] = Series.Create([1], "id");
        Assert.Throws<ArgumentException>("frame", () => frame.Bind(schema));
        Assert.Throws<ArgumentException>("frame", () => frame.Check(schema));
        Assert.Throws<ArgumentException>("frame", () => frame.DescribeColumns());
        Assert.Throws<ArgumentException>("frame", () => frame.Column(hours));
        Assert.Throws<ArgumentException>("frame", () => frame.Column<double>(1));
        Assert.Equal(2, original.RowCount);
        Assert.Same(times, original.Column(hours));

        columns[0] = null!;
        Assert.Throws<ArgumentNullException>("frame", () => frame.Bind(schema));
        columns[0] = Series.Create([1, 2], "id");
        Assert.Same(times, frame.Bind(schema).Column(hours));
    }

    [Fact]
    public void AnUnsupportedSeriesIsRejectedEvenInsideABuiltInFrame()
    {
        var unsupported = new Serialization.CoverageJsonOpaqueReadOnlySeries(SeriesDataType.Int32);
        var frame = ReadOnlyDataFrame.Create(unsupported);
        Assert.Throws<ArgumentException>("frame", () => frame.DescribeColumns());
        Assert.Throws<ArgumentException>("frame", () => frame.Check(FrameSchema.Create()));
        Assert.Throws<ArgumentException>("frame", () => frame.Bind(FrameSchema.Create()));
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(int.MaxValue)]
    public void AnInvalidColumnCountIsRejectedBeforeAllocatingOrReading(int count)
    {
        var frame = new CountingFrame { Count = count };
        Assert.Throws<ArgumentException>("frame", () => frame.Check(FrameSchema.Create()));
        Assert.Throws<ArgumentException>("frame", () => frame.Bind(FrameSchema.Create()));
        Assert.Throws<ArgumentException>("frame", () => frame.DescribeColumns());
        Assert.Throws<ArgumentException>("frame", () => frame.Column<int>(0));
        Assert.Throws<ArgumentException>("frame", () => frame.Column<int>("id"));
        Assert.Equal(0, frame.Reads);
    }

    [Fact]
    public void AShortUnrequestedColumnAlsoInvalidatesACustomFrame()
    {
        var frame = new CountingFrame(ReadOnlySeries.Create([1, 2], "id"), ReadOnlySeries.Create([3], "other"));
        var schema = FrameSchema.Create(Col.Named<int>("id"));
        Assert.Throws<ArgumentException>("frame", () => frame.Bind(schema));
        Assert.Throws<ArgumentException>("frame", () => frame.Check(schema));
        Assert.Throws<ArgumentException>("frame", () => frame.DescribeColumns());
        Assert.Throws<ArgumentException>("frame", () => frame.Column<int>("id"));
        Assert.Throws<ArgumentException>("frame", () => frame.Column<int>(0));
    }

    private sealed class Field(string name, Type type) : IFrameField
    {
        public string Name { get; set; } = name;
        public Type ItemType { get; set; } = type;
    }

    [Fact]
    public void RowOperationsValidateAllPositionsAndTypesBeforeReadingCells()
    {
        var frame = new CountingFrame(new MetadataOnly());
        Assert.Throws<ArgumentOutOfRangeException>(() => frame.TakeRows([0, 0, 1]));
        Assert.Throws<ArgumentException>(() => frame.FilterRows([true, true]));
        Assert.Throws<ArgumentException>(() => frame.TakeRows(RowSelection.Create(2, [0])));
        Assert.Throws<ArgumentException>(() => new CountingFrame(new MetadataOnly(),
            new MetadataOnly { ItemType = typeof(Guid) }).Snapshot());
        Assert.Throws<ArgumentException>(() => new CountingFrame(new MetadataOnly(),
            new MetadataOnly { ItemType = typeof(int) }).TakeRows([0]));
    }

    [Fact]
    public void ACustomSeriesSuppliesItsSpanAndAFilterIndexesEachColumnOnce()
    {
        double[] values = [2];
        var frame = new CountingFrame(new MetadataOnly { Values = values }, Series.Create([1], "id"));
        var hours = Col.Named<double>("hours");
        var result = frame.FilterRows(hours.Matches(value => value > 0));
        Assert.Equal(2, frame.Reads);
        var projection = frame.SelectColumns(hours);
        values[0] = 5;
        Assert.Equal(2, result.Column(hours)[0]);
        Assert.Equal(2, projection.Column(hours)[0]);
        Assert.Equal(5, frame.SliceRows(0, 1).Column(hours)[0]);
        var shortColumn = new MetadataOnly { Values = [] };
        Assert.Throws<ArgumentException>("frame", () => new CountingFrame(shortColumn).Snapshot());
        Assert.Throws<ArgumentException>("column", () => ReadOnlyDataFrame.Empty.WithColumn(shortColumn));
    }

    [Fact]
    public void AllReferencesBindBeforeAFilterOrCalculationReadsACustomSeries()
    {
        var hours = Col.Named<double>("hours");
        var id = Col.Named<int>("id");
        var frame = new CountingFrame(new MetadataOnly());
        var change = Col.Map(hours, id, "difference", (h, i) => h - i);
        var both = hours.IsPresent().And(id.IsPresent());
        // The custom series throws if the operation requests its span before finding the missing id.
        Assert.Throws<ArgumentException>("frame", () => frame.WithColumn(change));
        Assert.Throws<ArgumentException>("frame", () => frame.SelectRows(both));

        var shortColumn = new CountingFrame(Series.Create([1], "id"), new MetadataOnly { Values = [] });
        var skipped = id.Matches(_ => throw new InvalidOperationException()).Or(hours.IsPresent());
        Assert.Throws<ArgumentException>("frame", () => shortColumn.SelectRows(skipped));
    }

    [Fact]
    public void CustomSeriesCannotBypassCategoryValidationOrLoseTheirCategories()
    {
        var levels = new ReadOnlyCategorySet<double>([1.0, 2.0], ordered: true);
        var inconsistent = new MetadataOnly { Values = [3], Categories = levels };
        var frame = new CountingFrame(inconsistent);
        Assert.Throws<ArgumentException>("frame", () => frame.Snapshot());
        Assert.Throws<ArgumentException>("frame", () => frame.TakeRows([0]));
        Assert.Throws<ArgumentException>("column", () => ReadOnlyDataFrame.Empty.WithColumn(inconsistent));
        var missing = new MetadataOnly { Values = [3], IsCategorical = true };
        Assert.Throws<ArgumentException>("frame", () => new CountingFrame(missing).TakeRows([]));

        var valid = new MetadataOnly { Values = [2], Categories = levels, IsCategorical = true };
        var selected = new CountingFrame(valid).TakeRows([]);
        var empty = Assert.IsType<ReadOnlySeries<double>>(selected[0]);
        Assert.True(empty.IsOrdinal);
        Assert.Equal([1.0, 2.0], empty.Categories.ToArray());
    }

    [Fact]
    public void AllJoinPairsMustAgreeBeforeReadingTheFirstColumn()
    {
        var hours = Col.Named<double>("hours");
        var site = Col.Named<string>("site");
        var code = Col.Named<int>("code");
        var left = new CountingFrame(new MetadataOnly(), Series.Create(["A"], "site"));
        var numbers = new CountingFrame(new MetadataOnly(), Series.Create([1], "code"));
        var ignoreCase = CategorySet.Create(new HashSet<string>(["A"], StringComparer.OrdinalIgnoreCase));
        var texts = new CountingFrame(new MetadataOnly(), Series.Create(["A"], "site", ignoreCase));

        // MetadataOnly throws if the join asks for the first key's values.
        Assert.Throws<ArgumentException>("keys", () =>
            left.Join(numbers, [(hours, hours), (site, code)], JoinKind.Inner, JoinRelationship.OneToOne, 1));
        Assert.Throws<ArgumentException>("right", () =>
            left.Join(texts, [(hours, hours), (site, site)], JoinKind.Inner, JoinRelationship.OneToOne, 1));
        Assert.Throws<ArgumentException>("keys", () =>
            left.ReconcileKeys(numbers, [(hours, hours), (site, code)], JoinRelationship.OneToOne));
        Assert.Throws<ArgumentException>("right", () =>
            left.ReconcileKeys(texts, [(hours, hours), (site, site)], JoinRelationship.OneToOne));
    }

    [Fact]
    public void AComparerMismatchNamesTheKeyPairBeforeReadingAnyValues()
    {
        var id = Col.Named<double>("id");
        var site = Col.Named<string>("site");
        var code = Col.Named<string>("code");
        var ignoreCase = CategorySet.Create(new HashSet<string>(["A"], StringComparer.OrdinalIgnoreCase));
        var ordinal = CategorySet.Create(new HashSet<string>(["A"], StringComparer.Ordinal));
        var left = new CountingFrame(new MetadataOnly { Name = "id" }, Series.Create(["A"], "site", ignoreCase));
        var right = new CountingFrame(new MetadataOnly { Name = "id" }, Series.Create(["A"], "code", ordinal));

        var error = Assert.Throws<ArgumentException>("right", () =>
            left.Join(right, [(id, id), (site, code)], JoinKind.Full, JoinRelationship.OneToOne, 1));
        Assert.Contains("Key pair 1 ('site', 'code')", error.Message, StringComparison.Ordinal);
        Assert.Contains("comparison rules", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void ReconciliationReadsOnlyKeyValuesButChecksAllColumnNamesAndLengths()
    {
        var id = Col.Named<int>("id");
        var key = ReadOnlySeries.Create([1], "id");
        // MetadataOnly throws on any read of its values. Both frames also have an amount column.
        var left = new CountingFrame(key, new MetadataOnly { Name = "amount" });
        var right = new CountingFrame(ReadOnlySeries.Create([2], "id"), new MetadataOnly { Name = "amount" },
            ReadOnlySeries.Create([3], "count"));
        var check = left.ReconcileKeys(right, id, id, JoinRelationship.OneToOne);
        Assert.Equal([0], check.LeftOnly.Indices);
        Assert.Equal([0], check.RightOnly.Indices);
        Assert.Equal(0, check.PairCount);

        var matching = new CountingFrame(ReadOnlySeries.Create([1], "id"), new MetadataOnly { Name = "amount" });
        var match = left.ReconcileKeys(matching, id, id, JoinRelationship.OneToOne);
        Assert.Equal([0], match.MatchedLeft.Indices);
        Assert.Equal([0], match.MatchedRight.Indices);
        Assert.Equal(1, match.PairCount);

        var repeated = new CountingFrame(key, new MetadataOnly { Name = "id" });
        var blank = new CountingFrame(key, new MetadataOnly { Name = " " });
        var shorter = new CountingFrame(key, ReadOnlySeries.Create(Array.Empty<int>(), "count"));
        foreach (var invalid in new[] { repeated, blank, shorter })
        {
            Assert.Throws<ArgumentException>("right", () => left.ReconcileKeys(invalid, id, id, JoinRelationship.OneToOne));
            Assert.Throws<ArgumentException>("left", () => invalid.ReconcileKeys(right, id, id, JoinRelationship.OneToOne));
        }
    }

    [Fact]
    public void CombiningFramesIdentifiesTheInputWithInconsistentColumns()
    {
        var id = Col.Named<int>("id");
        var key = ReadOnlySeries.Create([1], "id");
        var valid = new CountingFrame(key);
        var wrongLength = new CountingFrame(key, ReadOnlySeries.Create([1d, 2], "hours"));
        var shortSpan = new CountingFrame(key, new MetadataOnly { Values = [] });
        foreach (var invalid in new[] { wrongLength, shortSpan })
        {
            Assert.Throws<ArgumentException>("right", () => valid.Join(invalid, id, id, JoinKind.Inner, JoinRelationship.OneToOne, 1));
            Assert.Throws<ArgumentException>("left", () => invalid.Join(valid, id, id, JoinKind.Inner, JoinRelationship.OneToOne, 1));
            Assert.Throws<ArgumentException>("second", () =>
                valid.WithColumn(ReadOnlySeries.Create([0d], "hours")).AppendRows(invalid));
        }
    }

    [Fact]
    public void MessagesEscapeAndShortenColumnNamesThatAnIssueKeepsWhole()
    {
        // A message shows 64 characters: these two and 62 of the others.
        var name = "a\n" + new string('x', 5_000);
        var shown = "'a\\u000a" + new string('x', 62) + "...'";
        var number = Col.Named<int>(name);
        var text = Col.Named<string>(name);
        var frame = ReadOnlyDataFrame.Create(ReadOnlySeries.Create([1], name));
        var twice = ReadOnlyDataFrame.Create(frame[0], frame[0]);
        var texts = DataFrame.Create(Series.Create(["b"], name, CategorySet.Create(["b", " b"])));
        ((Series<string>)texts[0]).ValueLabels.Add("b", "B");
        ((Series<string>)texts[0]).ValueLabels.Add(" b", "Other");

        var issue = Assert.Single(frame.Check(FrameSchema.Create(), exact: true).Issues);
        Assert.Equal(name, issue.Name);
        Assert.Equal($"Column 0 {shown} is outside the schema.", issue.ToString());

        var bound = frame.Bind(FrameSchema.Create(number));
        var levels = new ReadOnlyCategorySet<double>([1.0, 2.0], ordered: false);
        var integers = new ReadOnlyCategorySet<int>([1], ordered: false);
        Action[] failures =
        [
            () => FrameSchema.Create(number, number),
            () => frame.Bind(FrameSchema.Create(), exact: true),
            () => frame.Column(text),
            () => frame.Column<int>("a\n" + new string('x', 4_000)),
            () => twice.Column(number),
            () => bound.Column(text),
            () => frame.Bind(FrameSchema.Create()).Column(number),
            () => frame.GroupByColumns(number, number),
            () => frame.SelectColumns(number, number),
            () => twice.WithColumn(Series.Create([1], "b")),
            () => frame.WithColumn(Series.Create([1, 2], name)),
            () => frame.WithColumn(Series.Create([1], "b")).RenameColumn(1, name),
            () => frame.GroupByColumns(number).Summarize(Rows.Count().As(name)),
            () => Col.Named<char>(name).Mean(),
            () => texts.WithColumn(text.Trim()),
            () => texts.WithColumn(text.FillMissing("c")),
            () => Categorical(1).GroupByColumns(Col.Named<double>(name)).Summarize(Col.Named<double>(name).Mean()),
            () => Categorical(3).Profile(),
            () => IgnoresCase().WithColumn(text.Recode(new Dictionary<string, string> { ["b"] = "c", ["B"] = "c" })),
            () => Custom(new MetadataOnly { Name = name, Values = [] }),
            () => Custom(new MetadataOnly { Name = name, Values = [1], Categories = levels }),
            () => Custom(new MetadataOnly { Name = name, Values = [1], Categories = integers }),
        ];
        for (var i = 0; i < failures.Length; i++)
        {
            var message = Record.Exception(failures[i])?.Message;
            Assert.True(message?.Contains(shown, StringComparison.Ordinal), $"Failure {i}: {message}");
        }

        CountingFrame Categorical(double value) =>
            new(new MetadataOnly { Name = name, Values = [value], Categories = levels, IsCategorical = true });
        DataFrame IgnoresCase() => DataFrame.Create(Series.Create(["b"], name,
            CategorySet.Create(new HashSet<string>(["b"], StringComparer.OrdinalIgnoreCase))));
        static void Custom(MetadataOnly series) => new CountingFrame(series).Snapshot();
    }

    [Fact]
    public void AJoinByTimeThatCannotFitInAnArrayStopsBeforeReadingAnyValue()
    {
        var visited = Col.Named<DateTimeOffset>("visited");
        var left = new CountingFrame(new MetadataOnly<DateTimeOffset>
        {
            Name = "visited",
            Length = int.MaxValue,
            DataType = SeriesDataType.DateTimeOffset,
        });
        ReadOnlyDataFrame right = [ReadOnlySeries.Create([DateTimeOffset.UnixEpoch], "measured")];
        var error = Assert.Throws<InvalidOperationException>(() => left.JoinAsOf(right, (visited, Col.Named<DateTimeOffset>("measured")), [],
            ExactTimes.Include, TimeSpan.MaxValue, int.MaxValue));
        Assert.Contains($"exceed {Array.MaxLength} rows", error.Message, StringComparison.Ordinal);
    }

    private sealed class NamedSeries() : ReadOnlySeries<int>([1], "site"), IReadOnlySeries
    {
        internal string Alias { get; set; } = "site";
        string IReadOnlySeries.Name => Alias;
    }

    private sealed class CountingFrame(params IReadOnlySeries[] columns) : IReadOnlyDataFrame
    {
        public int Reads { get; private set; }
        public string? Name => null;
        public int Count { get; init; } = columns.Length;

        public IReadOnlySeries this[int index]
        {
            get
            {
                Reads++;
                return columns[index];
            }
        }

        public IReadOnlySeries? this[string name] => throw new NotSupportedException();
        public IEnumerable<IReadOnlySeries> GetReadOnlySeriesEnumerable() => throw new NotSupportedException();
    }

    [Fact]
    public void ABadSeriesIsBlamedOnTheColumnInARowResultAndOnTheFrameInASummary()
    {
        var hours = Col.Named<double>("hours");
        foreach (var (series, message) in new[]
        {
            (new MetadataOnly { Values = [] }, "reports 1 rows but supplies 0"),
            (new MetadataOnly { Values = [1], IsCategorical = true }, "inconsistent category metadata"),
        })
        {
            var groups = new CountingFrame(Series.Create([1], "id"), series).GroupByColumns(Col.Named<int>("id"));
            var error = Assert.Throws<ArgumentException>("column", () => groups.RunningTotal(hours));
            Assert.Contains(message, error.Message, StringComparison.Ordinal);
            error = Assert.Throws<ArgumentException>("column", () => groups.FillForward(hours, 1));
            Assert.Contains(message, error.Message, StringComparison.Ordinal);
            error = Assert.Throws<ArgumentException>("frame", () => groups.Summarize(hours.Sum()));
            Assert.Contains(message, error.Message, StringComparison.Ordinal);
        }
    }

    private sealed class MetadataOnly : MetadataOnly<double>;

    private class MetadataOnly<T> : IReadOnlySeries<T> where T : IEquatable<T>
    {
        public string Name { get; init; } = "hours";
        public int Length { get; init; } = 1;
        public int Count => Length;
        public bool IsEmpty => false;
        public bool IsCategorical { get; init; }
        public bool IsNullable => false;
        public bool IsNumeric => true;
        public bool HasValueLabels => false;
        public SeriesDataType DataType { get; init; } = SeriesDataType.Float64;
        public Type ItemType { get; init; } = typeof(T);
        public IReadOnlyCategorySet Categories { get; init; } = new ReadOnlyCategorySet<T>();
        public IReadOnlyValueLabelCollection<T> ValueLabels => throw new NotSupportedException();
        IReadOnlyValueLabelCollection IReadOnlySeries.ValueLabels => ValueLabels;
        public T this[int index] => throw new NotSupportedException();
        public SeriesValue GetValue(int index) => throw new NotSupportedException();
        internal T[]? Values { get; init; }
        public ReadOnlySpan<T> AsReadOnlySpan() => Values ?? throw new NotSupportedException();
        public IReadOnlySeries<T> Slice(int start, int length) => throw new NotSupportedException();
        public IEnumerator<T> GetEnumerator() => throw new NotSupportedException();
        IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
        public bool Equals(IReadOnlySeries<T>? other) => ReferenceEquals(this, other);
    }
}
