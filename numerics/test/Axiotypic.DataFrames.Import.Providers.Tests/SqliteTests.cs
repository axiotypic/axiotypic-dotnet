// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Data.Common;
using System.Globalization;
using Axiotypic.Numerics;
using Microsoft.Data.Sqlite;

namespace Axiotypic.DataFrames.Import.Providers;

/// <summary>SQLite runs inside the test process, so these tests need no server.</summary>
public sealed class SqliteTests : DatabaseTests
{
    // SQLite has no type for dates, exact decimals or unique identifiers, so the table holds them as text.
    private protected override FrameSchema Schema { get; } = FrameSchema.Create(CaseId, Site, Hours.NullAs(double.NaN),
        Fee.Import().ConvertFrom<string>(static text => decimal.Parse(text, CultureInfo.InvariantCulture)),
        Score.Import().ConvertFrom<long>(static n => checked((int)n)),
        Visited.Import().ConvertFrom<string>(static text =>
            DateOnly.ParseExact(text, "yyyy-MM-dd", CultureInfo.InvariantCulture)),
        Person);

    private protected override FrameSchema SavedSchema => Schema;

    private protected override string SavedVisits => """
        table saved_visits (case_id text primary key, site text not null, hours real, fee text, score integer,
            visited text not null, person text not null) strict
        """;

    [Theory]
    [InlineData("int", "1", typeof(long))]
    [InlineData("bigint", "1", typeof(long))]
    [InlineData("real", "1.5", typeof(double))]
    [InlineData("numeric", "12.5", typeof(double))]
    [InlineData("boolean", "true", typeof(long))]
    [InlineData("text", "'a'", typeof(string))]
    [InlineData("timestamp", "'2024-02-29 10:30:00'", typeof(string))]
    [InlineData("timestamptz", "'2024-02-29 10:30:00+02'", typeof(string))]
    [InlineData("date", "'2024-02-29'", typeof(string))]
    [InlineData("uuid", "'5f0c1f0a-0000-4000-8000-000000000001'", typeof(string))]
    [InlineData("time", "'10:30:00'", typeof(string))]
    [InlineData("interval", "'01:30:00'", typeof(string))]
    public Task EachColumnTypeArrivesAsTheGuideSays(string columnType, string value, Type expected) =>
        CheckTypeAsync("table sample", columnType, value, expected, accepted: true);

    /// <summary>
    /// SQLite stores a type with each value. The driver reports the type of the first one, and uses the declaration only for
    /// null. So the guide tells the reader to declare columns as integer, real or text.
    /// </summary>
    [Theory]
    [InlineData("numeric", "3", typeof(long))]
    [InlineData("numeric", "null", typeof(string))]
    [InlineData("boolean", "null", typeof(string))]
    [InlineData("integer", "null", typeof(long))]
    [InlineData("real", "null", typeof(double))]
    [InlineData("real", "3", typeof(double))]
    [InlineData("text", "null", typeof(string))]
    public async Task TheFirstRowCanChangeTheTypeOfAColumn(string columnType, string first, Type expected)
    {
        var ct = TestContext.Current.CancellationToken;
        await using var connection = await ConnectAsync();
        await ExecuteAsync(connection, $"create table sample (x {columnType}); insert into sample values ({first}), (12.5)");
        await using var command = Command(connection, "select x from sample order by rowid");
        await using var reader = await command.ExecuteReaderAsync(ct);

        Assert.Equal(expected, reader.GetFieldType(0));
    }

    [Fact]
    public async Task AnIntegerColumnNeedsACheckedConverterToBecomeInt()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var connection = await ConnectAsync();
        await ExecuteAsync(connection, """
            create table counts (n integer) strict;
            insert into counts values (1), (null), (3000000000), (2147483646), (2147483647), (-2147483648);
            """);
        await using var command = Command(connection, "select n from counts order by rowid");
        await using var reader = await command.ExecuteReaderAsync(ct);
        var n = Col.Named<NaInt<int>>("n");

        var error = await Assert.ThrowsAsync<ArgumentException>("schema",
            () => reader.ReadWithReportAsync(FrameSchema.Create(n), ct));
        Assert.Contains("System.Int64", error.Message, StringComparison.Ordinal);

        // The same reader still has its first row.
        var schema = FrameSchema.Create(n.Import().ConvertFrom<long>(static value => checked((int)value)));
        var result = await reader.ReadWithReportAsync(schema, ct);
        Assert.Equal<NaInt<int>>([1, NaInt<int>.Na, int.MaxValue - 1, int.MinValue], result.Frame.Column(n));
        Assert.Equal([0, 1, 3, 5], result.SourceIndices);
        Assert.Equal([2, 4], result.Issues.Select(issue => issue.RecordIndex));
        Assert.All(result.Issues, issue => Assert.Equal(FrameImportReason.OutOfRange, issue.Reason));
    }

    [Theory]
    [InlineData(SeriesDataType.NaInt8, "integer", "126")]
    [InlineData(SeriesDataType.NaUInt8, "integer", "254")]
    [InlineData(SeriesDataType.NaInt16, "integer", "32766")]
    [InlineData(SeriesDataType.NaUInt16, "integer", "65534")]
    [InlineData(SeriesDataType.NaInt32, "integer", "2147483646")]
    [InlineData(SeriesDataType.NaUInt32, "integer", "4294967294")]
    [InlineData(SeriesDataType.NaInt64, "integer", "9223372036854775806")]
    [InlineData(SeriesDataType.NaUInt64, "text", "18446744073709551614.0")]
    [InlineData(SeriesDataType.Float16, "real", "1.5")]
    [InlineData(SeriesDataType.Float32, "real", "1.5")]
    [InlineData(SeriesDataType.Float64, "real", "1.5")]
    [InlineData(SeriesDataType.NaDecimal, "text", "12.5")]
    [InlineData(SeriesDataType.NaBool, "integer", "1")]
    [InlineData(SeriesDataType.NaChar, "text", "x")]
    [InlineData(SeriesDataType.NaString, "text", "x")]
    [InlineData(SeriesDataType.NaDateOnly, "text", "2024-02-29")]
    [InlineData(SeriesDataType.NaDateTime, "text", "2024-02-29 10:30:00")]
    [InlineData(SeriesDataType.NaDateTimeOffset, "text", "2024-02-29 10:30:00+00:00")]
    [InlineData(SeriesDataType.NaDateTime64, "text", "2024-02-29 10:30:00")]
    public Task EachTypeOfColumnIsSavedAsTheGuideSays(SeriesDataType dataType, string columnType, string expected) =>
        CheckSavedAsync("table saved", columnType, dataType, expected);

    private protected override async Task<DbConnection> ConnectAsync()
    {
        var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync(TestContext.Current.CancellationToken);
        return connection;
    }

    private protected override async Task SaveAsync(DbConnection connection, string table, ReadOnlyDataFrame frame)
    {
        var ct = TestContext.Current.CancellationToken;
        using var rows = frame.AsDataReader();
        var names = Enumerable.Range(0, rows.FieldCount).Select(rows.GetName).ToArray();
        await using var transaction = await connection.BeginTransactionAsync(ct);
        await using var insert = (SqliteCommand)Command(connection,
            $"insert into {table} ({string.Join(", ", names)}) values ({string.Join(", ", names.Select(name => $"${name}"))})");
        insert.Transaction = (SqliteTransaction)transaction;
        foreach (var name in names)
        {
            insert.Parameters.AddWithValue($"${name}", DBNull.Value);
        }

        while (await rows.ReadAsync(ct))
        {
            for (var i = 0; i < rows.FieldCount; i++)
            {
                insert.Parameters[i].Value = rows.GetValue(i);
            }

            await insert.ExecuteNonQueryAsync(ct);
        }

        await transaction.CommitAsync(ct);
    }

    private protected override Task CreateVisitsAsync(DbConnection connection) => ExecuteAsync(connection, $"""
        create table visits (case_id text not null, site text not null, hours real, fee text, score integer,
            visited text not null, person text not null) strict;
        insert into visits values {Visits};
        """);
}
