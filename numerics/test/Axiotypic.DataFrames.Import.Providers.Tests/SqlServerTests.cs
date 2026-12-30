// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Data.Common;
using Microsoft.Data.SqlClient;

namespace Axiotypic.DataFrames.Import.Providers;

/// <summary>
/// These tests need a SQL Server. They create only temporary tables. The variable is the one that the tests in sql/ use, so
/// one server and one workflow serve both.
/// </summary>
[Trait("Tier", "Functional")]
public sealed class SqlServerTests : DatabaseTests
{
    private const string Variable = "AXIOTYPIC_SQL_TESTS_CONNECTION";

    private protected override string Query => base.Query.Replace("visits", "#visits", StringComparison.Ordinal);

    private protected override FrameSchema Schema { get; } = FrameSchema.Create(CaseId, Site, Hours.NullAs(double.NaN), Fee, Score,
        Visited.Import().ConvertFrom<DateTime>(static time => DateOnly.FromDateTime(time)),
        Person.Import().ConvertFrom<Guid>(static id => id.ToString()));

    private protected override FrameSchema SavedSchema { get; } = FrameSchema.Create(CaseId, Site, Hours.NullAs(double.NaN), Fee,
        Score, Visited.Import().ConvertFrom<DateTime>(static time => DateOnly.FromDateTime(time)), Person);

    // The default is not in the guide. It shows that a missing number of hours stays missing.
    private protected override string SavedVisits => """
        table #saved_visits (case_id nvarchar(9) primary key, site nvarchar(9) not null, hours float default 0, fee numeric(9, 2),
            score int, visited date not null, person nvarchar(36) not null)
        """;

    [Theory]
    [InlineData("tinyint", "1", typeof(byte), true)]
    [InlineData("smallint", "1", typeof(short), true)]
    [InlineData("int", "1", typeof(int), true)]
    [InlineData("bigint", "1", typeof(long), true)]
    [InlineData("real", "1.5", typeof(float), true)]
    [InlineData("float", "1.5", typeof(double), true)]
    [InlineData("numeric(9, 2)", "12.50", typeof(decimal), true)]
    [InlineData("bit", "1", typeof(bool), true)]
    [InlineData("nvarchar(9)", "'a'", typeof(string), true)]
    [InlineData("date", "'2024-02-29'", typeof(DateTime), true)]
    [InlineData("datetime2", "'2024-02-29T10:30:00'", typeof(DateTime), true)]
    [InlineData("datetimeoffset", "'2024-02-29T10:30:00+02:00'", typeof(DateTimeOffset), true)]
    [InlineData("uniqueidentifier", "'5f0c1f0a-0000-4000-8000-000000000001'", typeof(Guid), false)]
    [InlineData("time", "'10:30'", typeof(TimeSpan), false)]
    public Task EachColumnTypeArrivesAsTheGuideSays(string columnType, string value, Type expected, bool accepted) =>
        CheckTypeAsync("table #sample", columnType, value, expected, accepted);

    [Theory]
    [InlineData(SeriesDataType.NaInt8, "smallint", "126")]
    [InlineData(SeriesDataType.NaUInt8, "tinyint", "254")]
    [InlineData(SeriesDataType.NaInt16, "smallint", "32766")]
    [InlineData(SeriesDataType.NaUInt16, "int", "65534")]
    [InlineData(SeriesDataType.NaInt32, "int", "2147483646")]
    [InlineData(SeriesDataType.NaUInt32, "bigint", "4294967294")]
    [InlineData(SeriesDataType.NaInt64, "bigint", "9223372036854775806")]
    [InlineData(SeriesDataType.NaUInt64, "numeric(20, 0)", "18446744073709551614")]
    [InlineData(SeriesDataType.Float16, "real", "1.5")]
    [InlineData(SeriesDataType.Float32, "real", "1.5")]
    [InlineData(SeriesDataType.Float64, "float", "1.5")]
    [InlineData(SeriesDataType.NaDecimal, "numeric(9, 2)", "12.50")]
    [InlineData(SeriesDataType.NaBool, "bit", "True")]
    [InlineData(SeriesDataType.NaChar, "nchar(1)", "x")]
    [InlineData(SeriesDataType.NaString, "nvarchar(9)", "x")]
    [InlineData(SeriesDataType.NaDateOnly, "date", "2024-02-29 00:00 Unspecified")]
    [InlineData(SeriesDataType.NaDateTime, "datetime2", "2024-02-29 10:30 Unspecified")]
    [InlineData(SeriesDataType.NaDateTimeOffset, "datetimeoffset", "2024-02-29 10:30 +00:00")]
    [InlineData(SeriesDataType.NaDateTime64, "datetimeoffset", "2024-02-29 10:30 +00:00")]
    public Task EachTypeOfColumnIsSavedAsTheGuideSays(SeriesDataType dataType, string columnType, string expected) =>
        CheckSavedAsync("table #saved", columnType, dataType, expected);

    [Theory]
    [InlineData("datetimeoffset", "2024-02-29 08:30 +00:00")]
    [InlineData("datetime2", "2024-02-29 08:30 Unspecified")]
    public Task OnlyAColumnWithAnOffsetStaysInUtc(string columnType, string expected) =>
        CheckSavedUtcAsync("table #saved", columnType, expected);

    /// <summary>The guide warns about this. The recipe maps the columns by name.</summary>
    [Theory]
    [InlineData(false, 2, 1)]
    [InlineData(true, 1, 2)]
    public async Task ABulkCopyUsesPositionsUnlessItMapsNames(bool byName, int first, int second)
    {
        var ct = TestContext.Current.CancellationToken;
        await using var connection = await ConnectAsync();
        await ExecuteAsync(connection, "create table #saved (first int, second int)");
        var frame = ReadOnlyDataFrame.Create(new ReadOnlySeries<int>([2], "second"), new ReadOnlySeries<int>([1], "first"));
        if (byName)
        {
            await SaveAsync(connection, "#saved", frame);
        }
        else
        {
            using var bulk = new SqlBulkCopy((SqlConnection)connection) { DestinationTableName = "#saved" };
            using var rows = frame.AsDataReader();
            await bulk.WriteToServerAsync(rows, ct);
        }

        await using var command = Command(connection, "select first, second from #saved");
        await using var reader = await command.ExecuteReaderAsync(ct);
        Assert.True(await reader.ReadAsync(ct));
        Assert.Equal((first, second), (reader.GetInt32(0), reader.GetInt32(1)));
    }

    private protected override async Task<DbConnection> ConnectAsync()
    {
        var settings = Environment.GetEnvironmentVariable(Variable);
        Assert.SkipWhen(string.IsNullOrEmpty(settings), $"Set {Variable} to the connection string of a SQL Server.");
        var connection = new SqlConnection(new SqlConnectionStringBuilder(settings) { Pooling = false }.ConnectionString);
        await connection.OpenAsync(TestContext.Current.CancellationToken);
        return connection;
    }

    private protected override async Task SaveAsync(DbConnection connection, string table, ReadOnlyDataFrame frame)
    {
        using var bulk = new SqlBulkCopy((SqlConnection)connection, SqlBulkCopyOptions.KeepNulls, null) { DestinationTableName = table };
        using var rows = frame.AsDataReader();
        for (var i = 0; i < rows.FieldCount; i++)
        {
            bulk.ColumnMappings.Add(rows.GetName(i), rows.GetName(i));
        }

        await bulk.WriteToServerAsync(rows, TestContext.Current.CancellationToken);
    }

    private protected override Task CreateVisitsAsync(DbConnection connection) => ExecuteAsync(connection, $"""
        create table #visits (case_id nvarchar(9) not null, site nvarchar(9) not null, hours float,
            fee numeric(9, 2), score int, visited date not null, person uniqueidentifier not null);
        insert into #visits values {Visits};
        """);
}
