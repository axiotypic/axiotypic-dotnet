// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Data;
using System.Data.Common;
using System.Globalization;
using System.Numerics;
using Axiotypic.Numerics;
using Axiotypic.Testing;

namespace Axiotypic.DataFrames.Import;

public sealed class ExportTests
{
    private static readonly ColumnRef<string> s_case = Col.Named<string>("case");
    private static readonly ColumnRef<string> s_site = Col.Named<string>("site");
    private static readonly ColumnRef<double> s_hours = Col.Named<double>("hours");
    private static readonly ColumnRef<NaValue<decimal>> s_fee = Col.Named<NaValue<decimal>>("fee");
    private static readonly ColumnRef<double> s_score = Col.Named<double>("score");

    // The five visits of docs/data-frames-plan.md.
    private static readonly ReadOnlyDataFrame s_visits = Frame(
        new ReadOnlySeries<string>(["001", "002", "003", "004", "005"], "case"),
        new ReadOnlySeries<string>([" A ", " B ", "B", "A", "A"], "site"),
        new ReadOnlySeries<double>([0, 2, 0, 2, double.NaN], "hours"),
        new ReadOnlySeries<NaValue<decimal>>([0.00m, 12.50m, NaValue<decimal>.Na, 7.50m, 0.00m], "fee"),
        new ReadOnlySeries<double>([5, 8, 6, 7, 6], "score"));

    // Every type that a series can hold, and what the README says that a reader supplies. Null means an error.
    private static readonly Dictionary<Type, Type?> s_fieldTypes = new()
    {
        [typeof(sbyte)] = typeof(short),
        [typeof(byte)] = typeof(byte),
        [typeof(short)] = typeof(short),
        [typeof(ushort)] = typeof(int),
        [typeof(int)] = typeof(int),
        [typeof(uint)] = typeof(long),
        [typeof(long)] = typeof(long),
        [typeof(ulong)] = typeof(decimal),
        [typeof(Int128)] = null,
        [typeof(UInt128)] = null,
        [typeof(Half)] = typeof(float),
        [typeof(float)] = typeof(float),
        [typeof(double)] = typeof(double),
        [typeof(decimal)] = typeof(decimal),
        [typeof(bool)] = typeof(bool),
        [typeof(char)] = typeof(string),
        [typeof(string)] = typeof(string),
        [typeof(DateOnly)] = typeof(DateOnly),
        [typeof(DateTime)] = typeof(DateTime),
        [typeof(DateTimeOffset)] = typeof(DateTimeOffset),
        [typeof(DateTime64)] = typeof(DateTime),
    };

    public static TheoryData<SeriesDataType> DataTypes => [.. Enum.GetValues<SeriesDataType>()];

    [Theory]
    [MemberData(nameof(DataTypes))]
    public void EveryTypeOfColumnHasTheFieldTypeOfTheTableOrFailsBeforeTheFirstRow(SeriesDataType dataType)
    {
        var type = Series.GetType(dataType);
        var scalar = type.IsGenericType ? type.GenericTypeArguments[0] : type;
        var series = (ReadOnlySeries)Activator.CreateInstance(typeof(ReadOnlySeries<>).MakeGenericType(type),
            Array.CreateInstance(type, 1), "count", null, null)!;
        var frame = Frame(new ReadOnlySeries<int>([1], "id"), series);

        if (s_fieldTypes[scalar] is { } expected)
        {
            using var reader = frame.AsDataReader();
            Assert.Equal(expected, reader.GetFieldType(1));
            Assert.Equal(expected.Name, reader.GetDataTypeName(1));
        }
        else
        {
            var error = Assert.Throws<ArgumentException>("frame", () => frame.AsDataReader());
            Assert.Contains("Column 1 ('count')", error.Message, StringComparison.Ordinal);
            Assert.Contains($"{type}", error.Message, StringComparison.Ordinal);
        }
    }

    // Anyone can derive a series from the base class without giving it typed values.
    [Fact]
    public void ASeriesWithoutValuesOfItsTypeFailsBeforeTheFirstRow()
    {
        var frame = Frame(new ReadOnlySeries<int>([1], "id"), new UntypedSeries());
        var error = Assert.Throws<ArgumentException>("frame", () => frame.AsDataReader());
        Assert.Contains("Column 1 ('count')", error.Message, StringComparison.Ordinal);
        Assert.DoesNotContain("common database type", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void IntegersSurviveARoundTrip()
    {
        Integers<sbyte, short>(n => checked((sbyte)n), -128, 0, 126);
        Integers<byte, byte>(null, 0, 1, 254);
        Integers<short, short>(null, short.MinValue, 0, short.MaxValue - 1);
        Integers<ushort, int>(n => checked((ushort)n), 0, 1, ushort.MaxValue - 1);
        Integers<int, int>(null, int.MinValue, 0, int.MaxValue - 1);
        Integers<uint, long>(n => checked((uint)n), 0, 1, uint.MaxValue - 1);
        Integers<long, long>(null, long.MinValue, 0, long.MaxValue - 1);
        Integers<ulong, decimal>(n => checked((ulong)n), 0, 1, ulong.MaxValue - 1);
        Integers<DateTime64, DateTime>(time => new(new DateTimeOffset(time)),
            DateTime64.MinValue, DateTime64.UnixEpoch, new(DateTime64.MaxValue.TotalMilliseconds - 1));

        // The plain columns can also hold the integer that NaInt<T> reserves for missing values.
        RoundTrip<ulong, decimal>([ulong.MaxValue], n => checked((ulong)n));
        RoundTrip<DateTime64, DateTime>([DateTime64.MaxValue], time => new(new DateTimeOffset(time)));

        static void Integers<T, TField>(Func<TField, T>? back, params T[] values)
            where T : struct, IBinaryInteger<T>, IMinMaxValue<T> where TField : notnull
        {
            RoundTrip(values, back);
            Gaps<T, NaInt<T>, TField>(values, value => value, NaInt<T>.Na, back is null ? null : n => back(n));
        }
    }

    [Fact]
    public void FloatingPointNumbersSurviveARoundTrip()
    {
        Floats<Half, float>(x => (Half)x);
        Floats<float, float>(null);
        Floats<double, double>(null);

        static void Floats<T, TField>(Func<TField, T>? back)
            where T : struct, IFloatingPointIeee754<T>, IMinMaxValue<T> where TField : notnull
        {
            T[] values = [T.MinValue, T.NegativeZero, T.Epsilon, T.CreateChecked(1.5), T.MaxValue, T.PositiveInfinity];
            Gaps(values, value => value, T.NaN, back);
            Gaps<T, NaFloat<T>, TField>(values, value => value, NaFloat<T>.Na, back is null ? null : x => back(x));
        }
    }

    [Fact]
    public void OtherValuesSurviveARoundTrip()
    {
        Values<bool, bool>(null, false, true);
        Values<char, string>(text => text.Single(), 'x', '\0', '\ud800');
        Values<string, string>(null, "", " A ", "NA");
        Values<decimal, decimal>(null, decimal.MinValue, 0m, 12.50m, decimal.MaxValue);
        Values<DateOnly, DateOnly>(null, DateOnly.MinValue, new(2024, 2, 29), DateOnly.MaxValue);
        Values<DateTime, DateTime>(null, DateTime.MinValue, new(2024, 2, 29, 10, 30, 0, DateTimeKind.Utc), DateTime.MaxValue);
        Values<DateTimeOffset, DateTimeOffset>(null, DateTimeOffset.MinValue, new(2024, 2, 29, 10, 30, 0, TimeSpan.FromHours(2)));

        static void Values<T, TField>(Func<TField, T>? back, params T[] values)
            where T : IEquatable<T>, IComparable<T>, ISpanParsable<T> where TField : notnull
        {
            RoundTrip(values, back);
            Gaps<T, NaValue<T>, TField>(values, value => value, NaValue<T>.Na, back is null ? null : x => back(x));
        }
    }

    [Fact]
    public void TimesKeepTheirKindAndOffset()
    {
        var utc = new DateTime(2024, 2, 29, 10, 30, 0, DateTimeKind.Utc);
        var offset = new DateTimeOffset(2024, 2, 29, 12, 30, 0, TimeSpan.FromHours(2));
        using var reader = Frame(new ReadOnlySeries<DateTime64>([new(offset)], "instant"),
            new ReadOnlySeries<DateTime>([utc], "utc"),
            new ReadOnlySeries<DateTime>([DateTime.SpecifyKind(utc, DateTimeKind.Unspecified)], "plain"),
            new ReadOnlySeries<DateTimeOffset>([offset], "offset")).AsDataReader();
        Assert.True(reader.Read());

        Assert.Equal((utc, DateTimeKind.Utc), (reader.GetDateTime(0), reader.GetDateTime(0).Kind));
        Assert.Equal((utc, DateTimeKind.Utc), (reader.GetDateTime(1), reader.GetDateTime(1).Kind));
        Assert.Equal(DateTimeKind.Unspecified, reader.GetDateTime(2).Kind);
        Assert.True(offset.EqualsExact(reader.GetFieldValue<DateTimeOffset>(3)));
    }

    [Fact]
    public async Task ATableLoadsTheFiveVisits()
    {
        using var table = new DataTable { Locale = CultureInfo.InvariantCulture };
        table.Load(s_visits.AsDataReader());

        Assert.Equal(["case", "site", "hours", "fee", "score"], table.Columns.Cast<DataColumn>().Select(column => column.ColumnName));
        Assert.Equal([typeof(string), typeof(string), typeof(double), typeof(decimal), typeof(double)],
            table.Columns.Cast<DataColumn>().Select(column => column.DataType));
        Assert.Equal(5, table.Rows.Count);
        Assert.Equal(["001", "002", "003", "004", "005"], Cells("case"));
        Assert.Equal([" A ", " B ", "B", "A", "A"], Cells("site"));
        Assert.Equal([0.0, 2.0, 0.0, 2.0, DBNull.Value], Cells("hours"));
        Assert.Equal([0.00m, 12.50m, DBNull.Value, 7.50m, 0.00m], Cells("fee"));
        Assert.Equal([5.0, 8.0, 6.0, 7.0, 6.0], Cells("score"));

        // The async methods come from the base class.
        using var reader = s_visits.AsDataReader();
        var schema = FrameSchema.Create(s_case, s_site, s_hours.NullAs(double.NaN), s_fee, s_score);
        var again = await reader.ReadFrameAsync(schema, TestContext.Current.CancellationToken);
        Assert.Equal(s_visits.Column(s_case), again.Column(s_case));
        Assert.Equal(s_visits.Column(s_site), again.Column(s_site));
        Assert.Equal(s_visits.Column(s_hours), again.Column(s_hours));
        Assert.Equal(s_visits.Column(s_fee), again.Column(s_fee));
        Assert.Equal(s_visits.Column(s_score), again.Column(s_score));

        IEnumerable<object> Cells(string name) => table.Rows.Cast<DataRow>().Select(row => row[name]);
    }

    [Fact]
    public void TheSchemaSaysWhichFieldsCanBeNull()
    {
        var frame = Frame(new ReadOnlySeries<int>([1], "plain"), new ReadOnlySeries<NaInt<int>>([1], "optional"),
            new ReadOnlySeries<double>([1], "number"), new ReadOnlySeries<string>(["a"], "text"));
        using var reader = frame.AsDataReader();
        using var keeping = frame.AsDataReader(keepNaN: true);

        var columns = reader.GetColumnSchema();
        Assert.Equal(["plain", "optional", "number", "text"], columns.Select(column => column.ColumnName));
        Assert.Equal([0, 1, 2, 3], columns.Select(column => column.ColumnOrdinal));
        Assert.Equal([typeof(int), typeof(int), typeof(double), typeof(string)], columns.Select(column => column.DataType));
        Assert.Equal([false, true, true, true], columns.Select(column => column.AllowDBNull));
        Assert.Equal([false, true, false, true], keeping.GetColumnSchema().Select(column => column.AllowDBNull));
    }

    [Fact]
    public void NaNIsNullUnlessTheCallerKeepsIt()
    {
        var frame = Frame(new ReadOnlySeries<double>([double.NaN], "double"), new ReadOnlySeries<float>([float.NaN], "float"),
            new ReadOnlySeries<Half>([Half.NaN], "half"), new ReadOnlySeries<NaFloat<double>>([double.NaN], "optional"));
        using var reader = frame.AsDataReader();
        using var keeping = frame.AsDataReader(keepNaN: true);
        Assert.True(reader.Read() && keeping.Read());

        Assert.All(Enumerable.Range(0, 4), i => Assert.True(reader.IsDBNull(i)));
        Assert.Equal([false, false, false, true], Enumerable.Range(0, 4).Select(keeping.IsDBNull));
        Assert.Equal(double.NaN, keeping.GetDouble(0));
        Assert.Equal(float.NaN, keeping.GetFloat(1));
        Assert.Equal(float.NaN, keeping.GetValue(2));
        Assert.Equal(DBNull.Value, keeping.GetValue(3));
    }

    [Fact]
    public void ANullReferenceInAPlainTextColumnIsNull()
    {
        using var reader = Frame(new ReadOnlySeries<string>([null!, ""], "site")).AsDataReader();
        Assert.True(reader.Read());
        Assert.True(reader.IsDBNull(0));
        Assert.True(reader.Read());
        Assert.Equal("", reader.GetString(0));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData(" ")]
    public void AColumnWithoutANameFails(string? name)
    {
        var frame = Frame(new ReadOnlySeries<int>([1], "id"), new ReadOnlySeries<int>([1], name));
        var error = Assert.Throws<ArgumentException>("frame", () => frame.AsDataReader());
        Assert.Contains("Column 1 has no name", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void ARepeatedNameFailsAndCannotAddLinesToTheMessage()
    {
        var frame = Frame(new ReadOnlySeries<int>([1], "id\n"), new ReadOnlySeries<int>([1], "ID\n"), new ReadOnlySeries<double>([1], "id\n"));
        var error = Assert.Throws<ArgumentException>("frame", () => frame.AsDataReader());
        Assert.Contains("Columns 0 and 2 both have the name 'id\\u000a'", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void ReadingNumbersByTypeAllocatesNothing()
    {
        const int Rows = 1_000;
        var numbers = Enumerable.Range(0, Rows).ToArray();
        using var reader = Frame(
            new ReadOnlySeries<double>([.. numbers.Select(n => n % 5 == 0 ? double.NaN : n)], "double"),
            new ReadOnlySeries<NaInt<int>>([.. numbers.Select(n => n % 7 == 0 ? NaInt<int>.Na : n)], "int"),
            new ReadOnlySeries<ulong>([.. numbers.Select(n => (ulong)n)], "ulong"),
            new ReadOnlySeries<NaValue<decimal>>([.. numbers.Select(n => (NaValue<decimal>)(decimal)n)], "decimal")).AsDataReader();

        // The first rows compile the methods.
        _ = Sum(reader, 10);
        var before = AllocationCounter.Start();
        var sum = Sum(reader, int.MaxValue);
        var allocated = GC.GetAllocatedBytesForCurrentThread() - before;

        Assert.Equal(0, allocated);
        Assert.Equal(numbers.Skip(10).Sum(n => (n % 5 == 0 ? 0 : n) + (n % 7 == 0 ? 0 : n) + (2 * n)), sum);

        static double Sum(DbDataReader reader, int rows)
        {
            double sum = 0;
            for (int row = 0; row < rows && reader.Read(); row++)
            {
                sum += reader.IsDBNull(0) ? 0 : reader.GetFieldValue<double>(0);
                sum += reader.IsDBNull(1) ? 0 : reader.GetFieldValue<int>(1);
                sum += (double)reader.GetFieldValue<decimal>(2);
                sum += (double)reader.GetFieldValue<decimal>(3);
            }

            return sum;
        }
    }

    [Fact]
    public void AReaderMovesOnceThroughTheRowsAndRefusesValuesElsewhere()
    {
        using var reader = Frame(new ReadOnlySeries<int>([1, 2], "id")).AsDataReader();
        Assert.True(reader.HasRows);
        Assert.Equal(-1, reader.RecordsAffected);
        Assert.Throws<InvalidOperationException>(() => reader.GetInt32(0));
        Assert.True(reader.Read());
        Assert.Equal(1, reader.GetInt32(0));
        Assert.Equal(2, Assert.Single(reader.Cast<IDataRecord>()).GetInt32(0));
        Assert.False(reader.Read());
        Assert.False(reader.Read());
        Assert.Throws<InvalidOperationException>(() => reader.IsDBNull(0));
        Assert.False(reader.IsClosed);
        reader.Close();
        Assert.True(reader.IsClosed);
        Assert.Throws<InvalidOperationException>(() => reader.Read());
        Assert.Throws<InvalidOperationException>(() => reader.NextResult());

        using var other = Frame(new ReadOnlySeries<int>([1, 2], "id")).AsDataReader();
        Assert.True(other.Read());
        Assert.False(other.NextResult());
        Assert.False(other.Read());

        using var empty = Frame(new ReadOnlySeries<int>([], "id")).AsDataReader();
        Assert.False(empty.HasRows);
        Assert.False(empty.Read());
    }

    [Fact]
    public void LookingUpColumnPositionsAllocatesNothing()
    {
        using var reader = s_visits.AsDataReader();
        _ = reader.GetOrdinal("score");
        _ = reader.GetOrdinal("FEE");

        var before = AllocationCounter.Start();
        int sum = 0;
        for (int i = 0; i < 1_000; i++)
        {
            sum += reader.GetOrdinal("score") + reader.GetOrdinal("FEE");
        }

        var allocated = GC.GetAllocatedBytesForCurrentThread() - before;
        Assert.Equal(7_000, sum);
        Assert.Equal(0, allocated);
    }

    [Fact]
    public void ValuesCanBeReadByNamePositionOrType()
    {
        using var reader = Frame(new ReadOnlySeries<int>([7], "id"), new ReadOnlySeries<int>([8], "ID"),
            new ReadOnlySeries<NaValue<string>>([NaValue<string>.Na], "site")).AsDataReader();
        Assert.True(reader.Read());
        Assert.Equal(3, reader.FieldCount);
        Assert.Equal("site", reader.GetName(2));
        Assert.Equal((0, 1, 0, 2), (reader.GetOrdinal("id"), reader.GetOrdinal("ID"), reader.GetOrdinal("Id"), reader.GetOrdinal("SITE")));
        Assert.Equal((7, 8, DBNull.Value), (reader[0], reader["ID"], reader["site"]));
        Assert.Throws<IndexOutOfRangeException>(() => reader.GetOrdinal("fee"));
        Assert.Throws<IndexOutOfRangeException>(() => reader.GetValue(3));

        var values = new object[2];
        Assert.Equal(2, reader.GetValues(values));
        Assert.Equal([7, 8], values);
        values = new object[4];
        Assert.Equal(3, reader.GetValues(values));
        Assert.Equal([7, 8, DBNull.Value, null!], values);

        Assert.Equal(7, reader.GetFieldValue<object>(0));
        Assert.Equal(DBNull.Value, reader.GetFieldValue<object>(2));
        Assert.Throws<InvalidCastException>(() => reader.GetInt64(0));
        var missing = Assert.Throws<InvalidCastException>(() => reader.GetString(2));
        Assert.Contains("Row 0, column 'site'", missing.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void TextCanBeReadInParts()
    {
        using var reader = Frame(new ReadOnlySeries<string>(["visit"], "note")).AsDataReader();
        Assert.True(reader.Read());
        var buffer = new char[4];

        Assert.Equal(5, reader.GetChars(0, 0, null, 0, 0));
        Assert.Equal(3, reader.GetChars(0, 0, buffer, 1, 3));
        Assert.Equal("\0vis", new string(buffer));
        Assert.Equal(2, reader.GetChars(0, 3, buffer, 0, 4));
        Assert.Equal("itis", new string(buffer));
        Assert.Equal(0, reader.GetChars(0, 9, buffer, 0, 4));
        Assert.Throws<ArgumentOutOfRangeException>(() => reader.GetChars(0, -1, buffer, 0, 4));
        Assert.Equal("visit", reader.GetTextReader(0).ReadToEnd());
        Assert.Throws<NotSupportedException>(() => reader.GetBytes(0, 0, null, 0, 0));
    }

    [Fact]
    public void TheReaderSharesTheValuesAndLeavesOutCategoriesAndLabels()
    {
        int[] codes = [1, 2];
        var sites = new ReadOnlySeries<int>(codes, "site", new CategorySet<int>([1, 2, 3]).AsReadOnly());
        using var reader = Frame(sites).AsDataReader();
        codes[0] = 3;
        var frame = reader.ReadFrame(FrameSchema.Create(Col.Named<int>("site")));

        Assert.Equal([3, 2], frame.Column<int>("site"));
        Assert.False(frame[0].IsCategorical);
    }

    [Fact]
    public void AMutableFrameWorksToo()
    {
        var frame = new DataFrame([new Series<int>([1, 2], "id")]);
        using var reader = frame.AsDataReader();
        frame[0].Name = "new";
        Assert.Equal(0, reader.GetOrdinal("id"));
        Assert.Equal(0, reader.GetOrdinal("ID"));
        Assert.Throws<IndexOutOfRangeException>(() => reader.GetOrdinal("new"));
        Assert.Equal([1, 2], reader.ReadFrame(FrameSchema.Create(Col.Named<int>("id"))).Column<int>("id"));
        Assert.Throws<ArgumentNullException>("frame", () => ((DataFrame)null!).AsDataReader());
    }

    private static ReadOnlyDataFrame Frame(params ReadOnlySeries[] columns) => ReadOnlyDataFrame.Create(columns);

    // No gaps, some gaps, only gaps and no rows.
    private static void Gaps<TScalar, T, TField>(TScalar[] values, Func<TScalar, T> wrap, T missing, Func<TField, T>? back)
        where T : IEquatable<T>
    {
        RoundTrip([.. values.Select(wrap)], back, missing);
        RoundTrip([missing, .. values.SelectMany(value => new[] { wrap(value), missing })], back, missing);
        RoundTrip([missing, missing], back, missing);
        RoundTrip([], back, missing);
    }

    // Without a converter, the default field of Import must accept what the reader supplies.
    private static void RoundTrip<T, TField>(T[] values, Func<TField, T>? back, params T[] missing) where T : IEquatable<T>
    {
        var frame = Frame(new ReadOnlySeries<T>(values, "x"));
        var field = Col.Named<T>("x").Import();
        field = missing.Length > 0 ? field.NullAs(missing[0]) : field;
        using var reader = frame.AsDataReader();
        Assert.Equal(typeof(TField), reader.GetFieldType(0));
        Assert.Equal(values, reader.ReadFrame(FrameSchema.Create(back is null ? field : field.ConvertFrom(back))).Column<T>("x"));

        using var nulls = frame.AsDataReader();
        Assert.Equal(values.Select(CategorySet.IsMissing), nulls.Cast<IDataRecord>().Select(row => row.IsDBNull(0)));
    }

    private sealed class UntypedSeries() : ReadOnlySeries(SeriesDataType.Int32, typeof(int), 1, "count")
    {
        public override bool HasValueLabels => false;

        public override SeriesValue GetValue(int index) => SeriesValue.FromInt32(42);

        protected override IReadOnlyValueLabelCollection GetReadOnlyValueLabelCollection() => throw new NotSupportedException();

        protected override IReadOnlyCategorySet GetReadOnlyCategorySet() => throw new NotSupportedException();
    }
}
