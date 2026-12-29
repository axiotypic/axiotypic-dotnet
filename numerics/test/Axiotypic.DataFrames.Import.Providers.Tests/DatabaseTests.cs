// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Data.Common;
using System.Diagnostics.CodeAnalysis;
using Axiotypic.Numerics;

namespace Axiotypic.DataFrames.Import.Providers;

/// <summary>
/// The checks that every database must pass. Each one holds the five visits of docs/data-frames-plan.md in its own column
/// types and reads them with the recipe for it in docs/data-frames-sources.md, so all of them must give the same frame.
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
            .Summarize(Rows.Count(), Hours.CountPresent(), Hours.Mean(Missing.Omit));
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

    /// <summary>
    /// States the .NET type of one column. If a series can hold that type, Import must read it without a converter. If not,
    /// Import must name the type and leave the first row unread, so that the caller can add a converter and try again.
    /// </summary>
    private protected async Task CheckTypeAsync(string table, string columnType, string value, Type expected, bool accepted)
    {
        var ct = TestContext.Current.CancellationToken;
        await using var connection = await ConnectAsync();
        await ExecuteAsync(connection, $"create {table} (x {columnType})");
        var name = table.Split(' ')[^1];
        await ExecuteAsync(connection, $"insert into {name} values ({value})");
        await using var command = Command(connection, $"select x from {name}");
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
