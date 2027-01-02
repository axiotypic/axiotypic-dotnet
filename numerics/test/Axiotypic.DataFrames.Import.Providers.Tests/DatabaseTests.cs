// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Data.Common;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using Axiotypic.Numerics;

namespace Axiotypic.DataFrames.Import.Providers;

/// <summary>
/// The checks that every database must pass. Each one holds the five visits of docs/data-frames-plan.md in its own column
/// types and reads them with the recipe for it in docs/data-frames-sources.md, so all of them must give the same frame. The
/// recipe that saves a frame must bring the same visits back.
/// </summary>
public abstract class DatabaseTests
{
    internal static readonly ColumnRef<string> CaseId = Col.Named<string>("case_id");
    internal static readonly ColumnRef<string> Site = Col.Named<string>("site");
    internal static readonly ColumnRef<double> Hours = Col.Named<double>("hours");
    internal static readonly ColumnRef<NaValue<decimal>> Fee = Col.Named<NaValue<decimal>>("fee");
    internal static readonly ColumnRef<NaInt<int>> Score = Col.Named<NaInt<int>>("score");
    internal static readonly ColumnRef<DateOnly> Visited = Col.Named<DateOnly>("visited");
    internal static readonly ColumnRef<string> Person = Col.Named<string>("person");

    /// <summary>The visits as SQL values, which all three databases accept.</summary>
    private protected const string Visits = """
        ('001', ' A ', 0, '0.00', 5, '2024-01-10', '5f0c1f0a-0000-4000-8000-000000000001'),
        ('002', ' B ', 2, '12.50', 8, '2024-02-29', '5f0c1f0a-0000-4000-8000-000000000002'),
        ('003', 'B', 0, null, 6, '2024-03-01', '5f0c1f0a-0000-4000-8000-000000000003'),
        ('004', 'A', 2, '7.50', 7, '2024-12-31', '5f0c1f0a-0000-4000-8000-000000000004'),
        ('005', 'A', null, '0.00', 6, '2025-01-01', '5f0c1f0a-0000-4000-8000-000000000005')
        """;

    /// <summary>The columns in another order than the schema's.</summary>
    private protected virtual string Query => "select person, visited, score, fee, hours, site, case_id from visits order by case_id";

    /// <summary>How the guide reads the visits from this database.</summary>
    private protected abstract FrameSchema Schema { get; }

    /// <summary>Opens a connection of its own, and skips the test if the database is a server that nobody named.</summary>
    private protected abstract Task<DbConnection> ConnectAsync();

    /// <summary>Puts the visits in a table that only this connection sees.</summary>
    private protected abstract Task CreateVisitsAsync(DbConnection connection);

    /// <summary>
    /// The table that the guide saves the visits in, which only this connection sees. A frame has no unique identifiers, so it
    /// holds them as text.
    /// </summary>
    private protected abstract string SavedVisits { get; }

    /// <summary>How the guide reads the saved visits back.</summary>
    private protected abstract FrameSchema SavedSchema { get; }

    /// <summary>Saves a frame with the recipe of the guide.</summary>
    private protected abstract Task SaveAsync(DbConnection connection, string table, ReadOnlyDataFrame frame);

    [Fact]
    public async Task TheVisitsGiveTheGroupedSummaryOfThePlan()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var connection = await ConnectAsync();
        await CreateVisitsAsync(connection);
        await using var command = Command(connection, Query);
        await using var reader = await command.ExecuteReaderAsync(ct);

        var visits = await reader.ReadFrameAsync(Schema, ct);

        AssertVisits([visits]);
        var bySite = visits.WithColumn(Site.Trim()).GroupByColumns(Site)
            .Summarize(Rows.Count(), Hours.CountPresent(), Hours.Mean(MissingValueHandling.Omit));
        Assert.Equal(["A", "B"], bySite.Column(Site));
        Assert.Equal([3, 2], bySite.Column<int>("count"));
        Assert.Equal([2, 2], bySite.Column<int>("hours_present"));
        Assert.Equal([1, 1], bySite.Column<double>("hours_mean"));
        Assert.Equal(5.00m, visits.DropMissing(Fee).Column(Fee).Average(fee => fee.Value));
    }

    [Fact]
    public async Task BatchesKeepTheirValuesAfterTheReaderAndTheConnectionClose()
    {
        var ct = TestContext.Current.CancellationToken;
        List<ReadOnlyDataFrame> batches = [];
        await using (var connection = await ConnectAsync())
        {
            await CreateVisitsAsync(connection);
            await using var command = Command(connection, Query);
            await using var reader = await command.ExecuteReaderAsync(ct);
            await foreach (var batch in reader.ReadBatchesAsync(Schema, 2, ct))
            {
                batches.Add(batch);
            }
        }

        Assert.Equal([2, 2, 1], batches.Select(batch => batch.RowCount));
        AssertVisits(batches);
    }

    [Fact]
    public async Task ASavedFrameComesBackUnchanged()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var connection = await ConnectAsync();
        await CreateVisitsAsync(connection);
        await ExecuteAsync(connection, $"create {SavedVisits}");
        ReadOnlyDataFrame visits;
        await using (var original = Command(connection, Query))
        await using (var reader = await original.ExecuteReaderAsync(ct))
        {
            visits = await reader.ReadFrameAsync(Schema, ct);
        }

        await SaveAsync(connection, NameIn(SavedVisits), visits);
        await using var command = Command(connection, $"select * from {NameIn(SavedVisits)} order by case_id");
        await using var saved = await command.ExecuteReaderAsync(ct);
        AssertVisits([await saved.ReadFrameAsync(SavedSchema, ct)]);
        await saved.CloseAsync();

        // Null leaves case 005 out of the average. NaN would make it NaN.
        await using var average = Command(connection, $"select avg(hours), count(hours) from {NameIn(SavedVisits)}");
        await using var summary = await average.ExecuteReaderAsync(ct);
        Assert.True(await summary.ReadAsync(ct));
        Assert.Equal((1.0, 4L), (summary.GetDouble(0), Convert.ToInt64(summary.GetValue(1), CultureInfo.InvariantCulture)));
    }

    [Fact]
    public async Task ASaveThatFailsLeavesNoRows()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var connection = await ConnectAsync();
        await ExecuteAsync(connection, $"create {SavedVisits}");

        // The last row repeats the primary key of the first.
        var frame = ReadOnlyDataFrame.Create(
            new ReadOnlySeries<string>(["001", "002", "001"], "case_id"),
            new ReadOnlySeries<string>(["A", "B", "A"], "site"),
            new ReadOnlySeries<double>([0, 2, 0], "hours"),
            new ReadOnlySeries<decimal>([0, 12.50m, 0], "fee"),
            new ReadOnlySeries<int>([5, 8, 5], "score"),
            new ReadOnlySeries<DateOnly>([new(2024, 1, 10), new(2024, 2, 29), new(2024, 1, 10)], "visited"),
            new ReadOnlySeries<string>(["a", "b", "a"], "person"));
        await Assert.ThrowsAnyAsync<DbException>(() => SaveAsync(connection, NameIn(SavedVisits), frame));

        await using var command = Command(connection, $"select count(*) from {NameIn(SavedVisits)}");
        Assert.Equal(0L, Convert.ToInt64(await command.ExecuteScalarAsync(ct), CultureInfo.InvariantCulture));
    }

    /// <summary>Saves a present and a missing value of one type, and checks what the driver then reads.</summary>
    private protected async Task CheckSavedAsync(string table, string columnType, SeriesDataType dataType, string expected)
    {
        var ct = TestContext.Current.CancellationToken;
        await using var connection = await ConnectAsync();
        await ExecuteAsync(connection, $"create {table} (x {columnType})");
        await SaveAsync(connection, NameIn(table), ReadOnlyDataFrame.Create(Sample(dataType)));

        // A database returns rows in any order unless the query sets one.
        await using var command = Command(connection, $"select x from {NameIn(table)} order by case when x is null then 1 else 0 end");
        await using var reader = await command.ExecuteReaderAsync(ct);
        Assert.True(await reader.ReadAsync(ct));
        Assert.Equal(expected, Describe(reader.GetValue(0)));
        Assert.True(await reader.ReadAsync(ct));
        Assert.True(await reader.IsDBNullAsync(0, ct));
        Assert.False(await reader.ReadAsync(ct));
    }

    /// <summary>Saves half past eight in UTC, and checks whether the driver still says that it is in UTC.</summary>
    private protected async Task CheckSavedUtcAsync(string table, string columnType, string expected)
    {
        await using var connection = await ConnectAsync();
        await ExecuteAsync(connection, $"create {table} (x {columnType})");
        var time = new DateTime(2024, 2, 29, 8, 30, 0, DateTimeKind.Utc);
        await SaveAsync(connection, NameIn(table), ReadOnlyDataFrame.Create(new ReadOnlySeries<DateTime>([time], "x")));
        await using var command = Command(connection, $"select x from {NameIn(table)}");
        Assert.Equal(expected, Describe(await command.ExecuteScalarAsync(TestContext.Current.CancellationToken)));
    }

    // The clock time alone would not show that a value has lost its time zone.
    private static string? Describe(object? value) => value switch
    {
        DateTime time => string.Create(CultureInfo.InvariantCulture, $"{time:yyyy-MM-dd HH:mm} {time.Kind}"),
        DateTimeOffset time => string.Create(CultureInfo.InvariantCulture, $"{time:yyyy-MM-dd HH:mm zzz}"),
        _ => Convert.ToString(value, CultureInfo.InvariantCulture),
    };

    // The largest number of each integer type, because that is the one that a narrower column would lose.
    private static ReadOnlySeries Sample(SeriesDataType dataType)
    {
        var time = new DateTime(2024, 2, 29, 10, 30, 0);
        return dataType switch
        {
            SeriesDataType.NaInt8 => Column(NaInt<sbyte>.MaxValue, NaInt<sbyte>.Na),
            SeriesDataType.NaUInt8 => Column(NaInt<byte>.MaxValue, NaInt<byte>.Na),
            SeriesDataType.NaInt16 => Column(NaInt<short>.MaxValue, NaInt<short>.Na),
            SeriesDataType.NaUInt16 => Column(NaInt<ushort>.MaxValue, NaInt<ushort>.Na),
            SeriesDataType.NaInt32 => Column(NaInt<int>.MaxValue, NaInt<int>.Na),
            SeriesDataType.NaUInt32 => Column(NaInt<uint>.MaxValue, NaInt<uint>.Na),
            SeriesDataType.NaInt64 => Column(NaInt<long>.MaxValue, NaInt<long>.Na),
            SeriesDataType.NaUInt64 => Column(NaInt<ulong>.MaxValue, NaInt<ulong>.Na),
            SeriesDataType.Float16 => Column((Half)1.5, Half.NaN),
            SeriesDataType.Float32 => Column(1.5f, float.NaN),
            SeriesDataType.Float64 => Column(1.5, double.NaN),
            SeriesDataType.NaDecimal => Column(12.50m, NaValue<decimal>.Na),
            SeriesDataType.NaBool => Column(true, NaValue<bool>.Na),
            SeriesDataType.NaChar => Column('x', NaValue<char>.Na),
            SeriesDataType.NaString => Column("x", NaValue<string>.Na),
            SeriesDataType.NaDateOnly => Column(DateOnly.FromDateTime(time), NaValue<DateOnly>.Na),
            SeriesDataType.NaDateTime => Column(time, NaValue<DateTime>.Na),
            SeriesDataType.NaDateTimeOffset => Column(new DateTimeOffset(time, TimeSpan.Zero), NaValue<DateTimeOffset>.Na),
            SeriesDataType.NaDateTime64 => Column(new DateTime64(new DateTimeOffset(time, TimeSpan.Zero)), NaInt<DateTime64>.Na),
            _ => throw new ArgumentOutOfRangeException(nameof(dataType)),
        };

        static ReadOnlySeries<T> Column<T>(T present, T missing) where T : IEquatable<T> => new([present, missing], "x");
    }

    // "temporary table visits (...)" is the table "visits".
    private static string NameIn(string table) => table.Split('(')[0].Trim().Split(' ')[^1];

    /// <summary>
    /// States the .NET type of one column. If a series can hold that type, Import must read it without a converter. If not,
    /// Import must name the type and leave the first row unread, so that the caller can add a converter and try again.
    /// </summary>
    private protected async Task CheckTypeAsync(string table, string columnType, string value, Type expected, bool accepted)
    {
        var ct = TestContext.Current.CancellationToken;
        await using var connection = await ConnectAsync();
        await ExecuteAsync(connection, $"create {table} (x {columnType})");
        await ExecuteAsync(connection, $"insert into {NameIn(table)} values ({value})");
        await using var command = Command(connection, $"select x from {NameIn(table)}");
        await using var reader = await command.ExecuteReaderAsync(ct);

        Assert.Equal(expected, reader.GetFieldType(0));
        Assert.Equal(accepted, Series.TryGetDataType(expected, out _));
        if (accepted)
        {
            var frame = await reader.ReadFrameAsync(FrameSchema.Create(new Field("x", expected)), ct);
            Assert.Equal(expected, frame[0].ItemType);
            Assert.Equal(1, frame.RowCount);
        }
        else
        {
            var error = await Assert.ThrowsAsync<ArgumentException>("schema",
                () => reader.ReadFrameAsync(FrameSchema.Create(Col.Named<string>("x")), ct));
            Assert.Contains($"{expected}", error.Message, StringComparison.Ordinal);
            Assert.True(await reader.ReadAsync(ct));
        }
    }

    private protected static async Task ExecuteAsync(DbConnection connection, string sql)
    {
        await using var command = Command(connection, sql);
        await command.ExecuteNonQueryAsync(TestContext.Current.CancellationToken);
    }

    [SuppressMessage("Security", "CA2100:Review SQL queries for security vulnerabilities",
        Justification = "Every statement is the test's own.")]
    private protected static DbCommand Command(DbConnection connection, string sql)
    {
        var command = connection.CreateCommand();
        command.CommandText = sql;
        return command;
    }

    internal static void AssertVisits(IReadOnlyList<ReadOnlyDataFrame> frames)
    {
        Assert.Equal(["001", "002", "003", "004", "005"], Column(CaseId));
        Assert.Equal([" A ", " B ", "B", "A", "A"], Column(Site));
        Assert.Equal([0, 2, 0, 2, double.NaN], Column(Hours));
        Assert.Equal<NaValue<decimal>>([0.00m, 12.50m, NaValue<decimal>.Na, 7.50m, 0.00m], Column(Fee));
        Assert.Equal<NaInt<int>>([5, 8, 6, 7, 6], Column(Score));
        Assert.Equal([new(2024, 1, 10), new(2024, 2, 29), new(2024, 3, 1), new(2024, 12, 31), new(2025, 1, 1)], Column(Visited));
        Assert.Equal(Enumerable.Range(1, 5).Select(i => $"5f0c1f0a-0000-4000-8000-00000000000{i}"), Column(Person));

        IEnumerable<T> Column<T>(ColumnRef<T> column) where T : IEquatable<T> => frames.SelectMany(frame => frame.Column(column));
    }

    private sealed record Field(string Name, Type ItemType) : IFrameField;
}
