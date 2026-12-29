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

    private protected override async Task<DbConnection> ConnectAsync()
    {
        var settings = Environment.GetEnvironmentVariable(Variable);
        Assert.SkipWhen(string.IsNullOrEmpty(settings), $"Set {Variable} to the connection string of a SQL Server.");
        var connection = new SqlConnection(new SqlConnectionStringBuilder(settings) { Pooling = false }.ConnectionString);
        await connection.OpenAsync(TestContext.Current.CancellationToken);
        return connection;
    }

    private protected override Task CreateVisitsAsync(DbConnection connection) => ExecuteAsync(connection, $"""
        create table #visits (case_id nvarchar(9) not null, site nvarchar(9) not null, hours float,
            fee numeric(9, 2), score int, visited date not null, person uniqueidentifier not null);
        insert into #visits values {Visits};
        """);
}
