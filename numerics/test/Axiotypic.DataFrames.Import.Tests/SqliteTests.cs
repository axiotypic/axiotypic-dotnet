// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Data;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using Microsoft.Data.Sqlite;

namespace Axiotypic.DataFrames.Import;

// The one real database driver in these tests. It runs inside the test process, so it needs no server. It reads the
// first row before the importer binds and reports every integer as long. It has no decimal type, so the table stores
// amounts as text.
public sealed class SqliteTests
{
    // A strict table refuses a value of the wrong type. An ordinary table keeps it, as a test below shows.
    private const string CreateVisits = """
        create table visits (id integer primary key, "case" text not null, site text, hours real, cost text) strict;
        insert into visits ("case", site, hours, cost) values
            ('001', ' A ', 0, '0.00'),
            ('002', ' B ', 2, '12.50'),
            ('003', 'B', 0, null),
            ('004', 'A', 2, '7.50'),
            ('005', 'A', null, '0.00');
        """;

    private const string SelectVisits = "select cost, id, hours, site, \"case\" from visits order by \"case\"";

    private static readonly Attendance[] s_visits =
    [
        new("001", " A ", 0, 0.00m),
        new("002", " B ", 2, 12.50m),
        new("003", "B", 0, null),
        new("004", "A", 2, 7.50m),
        new("005", "A", null, 0.00m),
    ];

    private static readonly ColumnRef<string> s_case = Col.Named<string>("case");
    private static readonly ColumnRef<string> s_site = Col.Named<string>("site");
    private static readonly ColumnRef<double> s_hours = Col.Named<double>("hours");
    private static readonly ColumnRef<NaValue<decimal>> s_fee = Col.Named<NaValue<decimal>>("fee");

    private static readonly FrameSchema s_schema = FrameSchema.Create(s_case, s_site, s_hours.NullAs(double.NaN),
        s_fee.From("cost").ConvertFrom<string>(static text => decimal.Parse(text, CultureInfo.InvariantCulture)));

    [Theory]
    [InlineData(CommandBehavior.Default)]
    [InlineData(CommandBehavior.SequentialAccess)]
    public async Task AQueryGivesTheSameFrameAsRecords(CommandBehavior behavior)
    {
        var ct = TestContext.Current.CancellationToken;
        var expected = FrameRows.For<Attendance>()
            .Column(s_case, row => row.CaseId)
            .Column(s_site, row => row.Site)
            .NullableColumn(s_hours.NullAs(double.NaN), row => row.Hours)
            .Column(s_fee, row => row.Fee is { } amount ? amount : NaValue<decimal>.Na)
            .Read(s_visits);
        using var connection = Open();
        using var command = connection.CreateCommand();
        command.CommandText = SelectVisits;
        using (var reader = await command.ExecuteReaderAsync(behavior, ct))
        {
            AssertSame(expected, reader.ReadFrame(s_schema));
            Assert.False(reader.IsClosed);
        }

        using var later = await command.ExecuteReaderAsync(behavior, ct);
        AssertSame(expected, await later.ReadFrameAsync(s_schema, ct));
        Assert.False(later.IsClosed);
    }

    [Fact]
    public async Task AReportSaysWhyItLeftOutARowAndKeepsThePositionsOfTheOthers()
    {
        var ct = TestContext.Current.CancellationToken;
        using var connection = Open();
        Execute(connection, "insert into visits (\"case\", site, hours, cost) values ('002a', null, 9, 'not-a-fee')");
        using var command = connection.CreateCommand();
        command.CommandText = SelectVisits;
        using (var reader = await command.ExecuteReaderAsync(ct))
        {
            var result = await reader.ReadWithReportAsync(s_schema, ct);
            Assert.Equal(6, result.RecordCount);
            Assert.Equal(1, result.RejectedCount);
            Assert.Equal([0, 1, 3, 4, 5], result.SourceIndices);
            Assert.Equal(["001", "002", "003", "004", "005"], result.Frame.Column(s_case));

            // The reader's columns are in the order cost, id, hours, site, case.
            Assert.Equal([("fee", 0, FrameImportReason.InvalidFormat), ("site", 3, FrameImportReason.Missing)],
                result.Issues.Select(issue => (issue.Column, issue.InputColumn!.Value, issue.Reason)));
            Assert.All(result.Issues, issue => Assert.Equal(2, issue.RecordIndex));
        }

        using var strict = await command.ExecuteReaderAsync(ct);
        var error = Assert.Throws<FrameImportException>(() => strict.ReadFrame(s_schema));
        Assert.Equal(2, error.Issue.RecordIndex);
        Assert.DoesNotContain("not-a-fee", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void AFailedBindingKeepsTheFirstRowAndAConversionChecksTheRange()
    {
        using var connection = Open();
        Execute(connection, "update visits set id = 5000000000 where \"case\" = '003'");
        using var command = connection.CreateCommand();
        command.CommandText = SelectVisits;
        using var reader = command.ExecuteReader();
        var id = Col.Named<int>("id");
        var error = Assert.Throws<ArgumentException>("schema", () => reader.ReadFrame(FrameSchema.Create(id)));
        Assert.Contains("System.Int64", error.Message, StringComparison.Ordinal);
        Assert.Contains("System.Int32", error.Message, StringComparison.Ordinal);

        var narrow = id.Import().ConvertFrom<long>(static value => checked((int)value));
        var result = reader.ReadWithReport(FrameSchema.Create(narrow));
        Assert.Equal([1, 2, 4, 5], result.Frame.Column(id));
        Assert.Equal([0, 1, 3, 4], result.SourceIndices);
        Assert.Equal(FrameImportReason.OutOfRange, Assert.Single(result.Issues).Reason);
    }

    [Fact]
    public async Task AnOrdinaryTableCanMixTypesAndTheReportFindsEachValueThatDiffers()
    {
        var ct = TestContext.Current.CancellationToken;
        using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync(ct);

        // Without the check, the driver reads 'oops' as 0 hours and 2.5 sessions as 2. It reads the fee of 3 correctly,
        // but SQLite stored that one as a whole number, so the importer rejects it too.
        Execute(connection, """
            create table mixed (id integer primary key, hours real, sessions integer, fee numeric);
            insert into mixed (hours, sessions, fee) values
                (2, 3, 12.5), ('oops', 4, 7.25), (null, 2.5, 0.5), (0, null, 3), (1.5, 1, null);
            """);
        var sessions = Col.Named<long>("sessions");
        var amount = Col.Named<double>("fee");
        var schema = FrameSchema.Create(s_hours.NullAs(double.NaN), sessions.NullAs(-1), amount.NullAs(double.NaN));
        using var command = connection.CreateCommand();
        command.CommandText = "select hours, sessions, fee from mixed order by id";
        using (var reader = await command.ExecuteReaderAsync(ct))
        {
            AssertReport(reader.ReadWithReport(schema));
        }

        using (var reader = await command.ExecuteReaderAsync(CommandBehavior.SequentialAccess, ct))
        {
            AssertReport(await reader.ReadWithReportAsync(schema, ct));
        }

        using var strict = await command.ExecuteReaderAsync(ct);
        var error = Assert.Throws<FrameImportException>(() => strict.ReadFrame(schema));
        Assert.Equal((1, "hours"), (error.Issue.RecordIndex, error.Issue.Column));

        void AssertReport(FrameImportResult result)
        {
            Assert.Equal([(1, "hours"), (2, "sessions"), (3, "fee")],
                result.Issues.Select(issue => (issue.RecordIndex, issue.Column)));
            Assert.All(result.Issues, issue => Assert.Equal(FrameImportReason.WrongType, issue.Reason));
            Assert.Equal([0, 4], result.SourceIndices);
            Assert.Equal([2, 1.5], result.Frame.Column(s_hours));
            Assert.Equal([3L, 1L], result.Frame.Column(sessions));
            Assert.Equal([12.5, double.NaN], result.Frame.Column(amount));
        }
    }

    [Fact]
    public void AmountsStoredAsTextKeepEveryDigit()
    {
        decimal[] amounts = [decimal.MaxValue, decimal.MinValue, 0.1234567890123456789012345678m, 12.50m];
        using var connection = Open();
        Execute(connection, "delete from visits");
        using (var insert = connection.CreateCommand())
        {
            insert.CommandText = "insert into visits (\"case\", cost) values ('x', $cost)";
            var cost = insert.Parameters.Add("$cost", SqliteType.Text);
            foreach (var amount in amounts)
            {
                cost.Value = amount.ToString(CultureInfo.InvariantCulture);
                Assert.Equal(1, insert.ExecuteNonQuery());
            }
        }

        using var command = connection.CreateCommand();
        command.CommandText = "select cost from visits order by id";
        using var reader = command.ExecuteReader();
        var fees = reader.ReadFrame(FrameSchema.Create(s_schema.Fields[3])).Column(s_fee);
        Assert.Equal(amounts, fees.Select(fee => fee.Value));
        Assert.Equal("12.50", fees[3].Value.ToString(CultureInfo.InvariantCulture));
    }

    [Fact]
    public async Task BatchesKeepTheirValuesAfterTheNextResultAndTheConnectionCloses()
    {
        var ct = TestContext.Current.CancellationToken;
        List<ReadOnlyDataFrame> batches = [];
        using (var connection = Open())
        using (var command = connection.CreateCommand())
        {
            command.CommandText = $"{SelectVisits}; select hours from visits where hours > 9; select hours from visits";
            using var reader = await command.ExecuteReaderAsync(ct);
            await foreach (var batch in reader.ReadBatchesAsync(s_schema, 2, ct))
            {
                batches.Add(batch);
            }

            var hours = FrameSchema.Create(s_hours.NullAs(double.NaN));
            Assert.True(await reader.NextResultAsync(ct));
            Assert.Equal(0, (await reader.ReadFrameAsync(hours, ct)).RowCount);
            Assert.True(await reader.NextResultAsync(ct));
            Assert.Equal([0, 2, 0, 2, double.NaN], (await reader.ReadFrameAsync(hours, ct)).Column(s_hours));
            Assert.False(await reader.NextResultAsync(ct));
        }

        Assert.Equal([2, 2, 1], batches.Select(batch => batch.RowCount));
        Assert.Equal(["001", "002", "003", "004", "005"], batches.SelectMany(batch => batch.Column(s_case)));
        Assert.Equal([0, 2, 0, 2, double.NaN], batches.SelectMany(batch => batch.Column(s_hours)));
    }

    private static SqliteConnection Open()
    {
        var connection = new SqliteConnection("Data Source=:memory:");
        connection.Open();
        Execute(connection, CreateVisits);
        return connection;
    }

    [SuppressMessage("Security", "CA2100:Review SQL queries for security vulnerabilities",
        Justification = "Every statement is a constant.")]
    private static void Execute(SqliteConnection connection, string sql)
    {
        using var command = connection.CreateCommand();
        command.CommandText = sql;
        command.ExecuteNonQuery();
    }

    private static void AssertSame(ReadOnlyDataFrame expected, ReadOnlyDataFrame actual)
    {
        Assert.Equal(["case", "site", "hours", "fee"], actual.Select(series => series.Name));
        Assert.Equal(expected.Column(s_case), actual.Column(s_case));
        Assert.Equal(expected.Column(s_site), actual.Column(s_site));
        Assert.Equal(expected.Column(s_hours), actual.Column(s_hours));
        Assert.Equal(expected.Column(s_fee), actual.Column(s_fee));
    }

    private sealed record Attendance(string CaseId, string Site, double? Hours, decimal? Fee);
}
