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

    private protected override Task CreateVisitsAsync(DbConnection connection) => ExecuteAsync(connection, $"""
        create temporary table visits (case_id text not null, site text not null, hours double precision,
            fee numeric(9, 2), score int, visited date not null, person uuid not null);
        insert into visits values {Visits};
        """);
}
