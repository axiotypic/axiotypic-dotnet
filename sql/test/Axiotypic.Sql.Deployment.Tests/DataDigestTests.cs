// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Sql.Deployment.Tests;

/// <summary>Which changes a repeated publish could make to rows without the upgrade check seeing them.</summary>
public sealed class DataDigestTests
{
    private const string Table = """
        create table dbo.widget
        (
            id int not null primary key,
            a int null,
            b int null,
            note nvarchar(400) null,
            settings xml null,
            tags json null,
            place geography null,
            photo image null,
            anything sql_variant null,
            remark text collate Latin1_General_CI_AS null,
            version rowversion,
            age as datediff_big(nanosecond, '2027-01-04', sysutcdatetime()),
            twice as a * 2 persisted
        );
        insert into dbo.widget (id, a, b, note, settings, tags, place, photo, anything)
        values (1, 1, 2, replicate(N'n', 300), N'<a />', N'{"a":1}', geography::Point(1, 2, 4326), 0x01, 1),
               (2, 1, 2, replicate(N'n', 300), N'<a />', N'{"a":1}', geography::Point(1, 2, 4326), 0x01, 1);
        """;

    [SqlServerTheory]
    // Two rows that change alike.
    [InlineData("update dbo.widget set a = 9;", "a, twice")]
    [InlineData("update dbo.widget set a = null;", "a, twice")]
    [InlineData("update dbo.widget set a = b, b = a where id = 1;", "a, b, twice")]
    [InlineData("update dbo.widget set note = replicate(N'n', 299) + N'm' where id = 1;", "note")]
    [InlineData("update dbo.widget set settings = N'<b />' where id = 1;", "settings")]
    [InlineData("update dbo.widget set tags = N'{\"a\":2}' where id = 1;", "tags")]
    [InlineData("update dbo.widget set place = geography::Point(1, 3, 4326) where id = 1;", "place")]
    [InlineData("update dbo.widget set photo = 0x02 where id = 1;", "photo")]
    [InlineData("update dbo.widget set anything = N'one' where id = 1;", "anything")]
    public async Task A_change_of_value_is_seen_with_the_columns_it_is_in(string change, string columns)
    {
        await using var database = await TestDatabase.CreateAsync();
        await database.ExecuteAsync(Table);
        var before = await ReadAsync(database);
        await database.ExecuteAsync(change);

        var difference = Assert.Single(DataDigest.Differences(before, await ReadAsync(database), new JournalSettings()));

        Assert.Equal($"`[dbo].[widget]` values changed over 2 row(s) in column(s) {columns}", difference);
    }

    [SqlServerFact]
    public async Task Rows_that_exchange_a_value_are_seen_although_no_column_changes()
    {
        await using var database = await TestDatabase.CreateAsync();
        await database.ExecuteAsync("create table dbo.widget (id int not null, note varchar(10) null); insert into dbo.widget values (1, 'a'), (2, 'b');");
        var before = await ReadAsync(database);
        await database.ExecuteAsync("update dbo.widget set note = case id when 1 then 'b' else 'a' end;");

        Assert.Equal(["`[dbo].[widget]` values changed over 2 row(s)"], DataDigest.Differences(before, await ReadAsync(database), new JournalSettings()));
    }

    [SqlServerFact]
    public async Task What_changes_without_a_change_of_value_is_not_a_difference()
    {
        await using var database = await TestDatabase.CreateAsync();
        await database.ExecuteAsync(Table);
        var before = await ReadAsync(database);
        // The row version changes, and so does the computed column that reads the clock.
        await database.ExecuteAsync("update dbo.widget set a = a;");

        Assert.Empty(DataDigest.Differences(before, await ReadAsync(database), new JournalSettings()));
    }

    private static Task<DataDigest> ReadAsync(TestDatabase database) =>
        DataDigest.ReadAsync(database.Target, new SqlDeploymentSettings(), TestContext.Current.CancellationToken);
}
