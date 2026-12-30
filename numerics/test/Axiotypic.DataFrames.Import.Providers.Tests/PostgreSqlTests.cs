// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Data.Common;
using Npgsql;

namespace Axiotypic.DataFrames.Import.Providers;

/// <summary>
/// These tests need a PostgreSQL server. They create only temporary tables, so any login that may connect will do.
/// </summary>
[Trait("Tier", "Functional")]
public sealed class PostgreSqlTests : DatabaseTests
{
    private const string Variable = "AXIOTYPIC_POSTGRESQL_TESTS_CONNECTION";

    private protected override FrameSchema Schema { get; } = FrameSchema.Create(CaseId, Site, Hours.NullAs(double.NaN), Fee, Score,
        Visited, Person.Import().ConvertFrom<Guid>(static id => id.ToString()));

    private protected override FrameSchema SavedSchema { get; } = FrameSchema.Create(CaseId, Site, Hours.NullAs(double.NaN), Fee,
        Score, Visited, Person);

    private protected override string SavedVisits => """
        temporary table saved_visits (case_id text primary key, site text not null, hours double precision, fee numeric(9, 2),
            score int, visited date not null, person text not null)
        """;

    [Theory]
    [InlineData("smallint", "1", typeof(short), true)]
    [InlineData("int", "1", typeof(int), true)]
    [InlineData("bigint", "1", typeof(long), true)]
    [InlineData("real", "1.5", typeof(float), true)]
    [InlineData("double precision", "1.5", typeof(double), true)]
    [InlineData("numeric", "12.50", typeof(decimal), true)]
    [InlineData("boolean", "true", typeof(bool), true)]
    [InlineData("text", "'a'", typeof(string), true)]
    [InlineData("timestamp", "'2024-02-29 10:30'", typeof(DateTime), true)]
    [InlineData("timestamptz", "'2024-02-29 10:30+02'", typeof(DateTime), true)]
    [InlineData("date", "'2024-02-29'", typeof(DateOnly), true)]
    [InlineData("uuid", "'5f0c1f0a-0000-4000-8000-000000000001'", typeof(Guid), false)]
    [InlineData("time", "'10:30'", typeof(TimeOnly), false)]
    [InlineData("interval", "'01:30'", typeof(TimeSpan), false)]
    public Task EachColumnTypeArrivesAsTheGuideSays(string columnType, string value, Type expected, bool accepted) =>
        CheckTypeAsync("temporary table sample", columnType, value, expected, accepted);

    [Theory]
    [InlineData(SeriesDataType.NaInt8, "smallint", "126")]
    [InlineData(SeriesDataType.NaUInt8, "smallint", "254")]
    [InlineData(SeriesDataType.NaInt16, "smallint", "32766")]
    [InlineData(SeriesDataType.NaUInt16, "int", "65534")]
    [InlineData(SeriesDataType.NaInt32, "int", "2147483646")]
    [InlineData(SeriesDataType.NaUInt32, "bigint", "4294967294")]
    [InlineData(SeriesDataType.NaInt64, "bigint", "9223372036854775806")]
    [InlineData(SeriesDataType.NaUInt64, "numeric(20, 0)", "18446744073709551614")]
    [InlineData(SeriesDataType.Float16, "real", "1.5")]
    [InlineData(SeriesDataType.Float32, "real", "1.5")]
    [InlineData(SeriesDataType.Float64, "double precision", "1.5")]
    [InlineData(SeriesDataType.NaDecimal, "numeric(9, 2)", "12.50")]
    [InlineData(SeriesDataType.NaBool, "boolean", "True")]
    [InlineData(SeriesDataType.NaChar, "text", "x")]
    [InlineData(SeriesDataType.NaString, "text", "x")]
    [InlineData(SeriesDataType.NaDateOnly, "date", "02/29/2024")]
    [InlineData(SeriesDataType.NaDateTime, "timestamp", "2024-02-29 10:30 Unspecified")]
    [InlineData(SeriesDataType.NaDateTimeOffset, "timestamptz", "2024-02-29 10:30 Utc")]
    [InlineData(SeriesDataType.NaDateTime64, "timestamptz", "2024-02-29 10:30 Utc")]
    public Task EachTypeOfColumnIsSavedAsTheGuideSays(SeriesDataType dataType, string columnType, string expected) =>
        CheckSavedAsync("temporary table saved", columnType, dataType, expected);

    [Theory]
    [InlineData("timestamptz", "2024-02-29 08:30 Utc")]
    [InlineData("timestamp", "2024-02-29 08:30 Unspecified")]
    public Task OnlyATimestampWithATimeZoneStaysInUtc(string columnType, string expected) =>
        CheckSavedUtcAsync("temporary table saved", columnType, expected);

    /// <summary>A binary copy converts nothing, so the guide warns that each column must have the type of its field.</summary>
    [Fact]
    public async Task ACopyFailsIfAColumnHasAnotherTypeOfInteger()
    {
        await using var connection = await ConnectAsync();
        await ExecuteAsync(connection, "create temporary table saved (x bigint)");
        var frame = ReadOnlyDataFrame.Create(new ReadOnlySeries<int>([1], "x"));
        await Assert.ThrowsAsync<PostgresException>(() => SaveAsync(connection, "saved", frame));
    }

    [Fact]
    public async Task NaNIsANumberInTheAverageIfTheCallerKeepsIt()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var connection = await ConnectAsync();
        await ExecuteAsync(connection, "create temporary table saved (kept double precision, omitted double precision)");
        var column = new ReadOnlySeries<double>([1, 3, double.NaN], "x");
        var frame = ReadOnlyDataFrame.Create(column);
        await using (var writer = await ((NpgsqlConnection)connection).BeginBinaryImportAsync(
            "copy saved (kept, omitted) from stdin (format binary)", ct))
        {
            using var kept = frame.AsDataReader(keepNaN: true);
            using var omitted = frame.AsDataReader();
            while (await kept.ReadAsync(ct) && await omitted.ReadAsync(ct))
            {
                await writer.WriteRowAsync(ct, kept.GetValue(0), omitted.GetValue(0));
            }

            await writer.CompleteAsync(ct);
        }

        await using var command = Command(connection, "select avg(kept), count(kept), avg(omitted), count(omitted) from saved");
        await using var reader = await command.ExecuteReaderAsync(ct);
        Assert.True(await reader.ReadAsync(ct));
        Assert.Equal((double.NaN, 3), (reader.GetDouble(0), reader.GetInt64(1)));
        Assert.Equal((2, 2), (reader.GetDouble(2), reader.GetInt64(3)));
    }

    [Fact]
    public async Task ATimestampWithATimeZoneArrivesInUtc()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var connection = await ConnectAsync();
        await using var command = Command(connection, "select timestamptz '2024-02-29 10:30+02' as seen");
        await using var reader = await command.ExecuteReaderAsync(ct);
        var seen = Col.Named<DateTime>("seen");

        var value = (await reader.ReadFrameAsync(FrameSchema.Create(seen), ct)).Column(seen)[0];

        Assert.Equal(new DateTime(2024, 2, 29, 8, 30, 0), value);
        Assert.Equal(DateTimeKind.Utc, value.Kind);
    }

    [Fact]
    public async Task DatesAndIdentifiersThatCanBeMissingLoadAsTheGuideSays()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var connection = await ConnectAsync();
        await using var command = Command(connection, """
            select visited, visited as midnight, person
            from (values (date '2024-02-29', uuid '5f0c1f0a-0000-4000-8000-000000000001'), (null, null))
                as visits (visited, person)
            """);
        await using var reader = await command.ExecuteReaderAsync(ct);
        var visited = Col.Named<NaValue<DateOnly>>("visited");
        var midnight = Col.Named<NaValue<DateTime>>("midnight");
        var person = Col.Named<NaValue<string>>("person");

        var frame = await reader.ReadFrameAsync(FrameSchema.Create(visited,
            midnight.Import().ConvertFrom<DateOnly>(static date => date.ToDateTime(TimeOnly.MinValue)),
            person.Import().ConvertFrom<Guid>(static id => id.ToString())), ct);

        Assert.Equal<NaValue<DateOnly>>([new DateOnly(2024, 2, 29), NaValue<DateOnly>.Na], frame.Column(visited));
        Assert.Equal<NaValue<DateTime>>([new DateTime(2024, 2, 29), NaValue<DateTime>.Na], frame.Column(midnight));
        Assert.Equal<NaValue<string>>(["5f0c1f0a-0000-4000-8000-000000000001", NaValue<string>.Na], frame.Column(person));
    }

    private protected override async Task<DbConnection> ConnectAsync()
    {
        var settings = Environment.GetEnvironmentVariable(Variable);
        Assert.SkipWhen(string.IsNullOrEmpty(settings), $"Set {Variable} to the connection string of a PostgreSQL server.");

        // A pooled connection could keep a temporary table of the last test.
        var connection = new NpgsqlConnection(new NpgsqlConnectionStringBuilder(settings) { Pooling = false }.ConnectionString);
        await connection.OpenAsync(TestContext.Current.CancellationToken);
        return connection;
    }

    private protected override async Task SaveAsync(DbConnection connection, string table, ReadOnlyDataFrame frame)
    {
        var ct = TestContext.Current.CancellationToken;
        await using var writer = await ((NpgsqlConnection)connection).BeginBinaryImportAsync(
            $"copy {table} from stdin (format binary)", ct);
        using var rows = frame.AsDataReader();
        var values = new object[rows.FieldCount];
        while (await rows.ReadAsync(ct))
        {
            rows.GetValues(values);
            await writer.WriteRowAsync(ct, values);
        }

        await writer.CompleteAsync(ct);
    }

    private protected override Task CreateVisitsAsync(DbConnection connection) => ExecuteAsync(connection, $"""
        create temporary table visits (case_id text not null, site text not null, hours double precision,
            fee numeric(9, 2), score int, visited date not null, person uuid not null);
        insert into visits values {Visits};
        """);
}
