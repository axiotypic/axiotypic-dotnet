// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Sql.Deployment.Tests;

public sealed class MinimalSeedTests
{
    [SqlServerFact]
    public async Task A_required_foreign_key_uses_a_parent_row_with_every_key_column_set()
    {
        await using var database = await TestDatabase.CreateAsync();
        await database.ExecuteAsync("""
            create table dbo.parent (a int not null, b int null, unique clustered (a, b));
            create table dbo.child (a int not null, b int not null, foreign key (a, b) references dbo.parent (a, b));
            insert into dbo.parent values (1, null);
            """);

        var unavailable = Assert.Single((await SeedAsync(database, "[dbo].[child]")).Tables);
        await database.ExecuteAsync("insert into dbo.parent values (2, 3);");

        var result = await SeedAsync(database, "[dbo].[child]", "[dbo].[parent]");

        Assert.Equal([SeedOutcome.Seeded, SeedOutcome.Populated], result.Tables.Select(table => table.Outcome));
        Assert.Equal("[dbo].[child]", Assert.Single(result.Inserted));
        Assert.Equal(3, await database.ScalarAsync("select b from dbo.child;"));
        Assert.Equal(SeedOutcome.Unseeded, unavailable.Outcome);
        Assert.Contains("[dbo].[parent]", unavailable.Message, StringComparison.Ordinal);
    }

    [SqlServerFact]
    public async Task A_parent_seeded_for_a_child_is_reported_once_and_reused()
    {
        await using var database = await TestDatabase.CreateAsync();
        await database.ExecuteAsync("""
            create table dbo.parent (id int identity primary key);
            create table dbo.child (a int not null references dbo.parent (id), b int not null references dbo.parent (id));
            """);

        var result = await SeedAsync(database, "[dbo].[child]", "[dbo].[parent]");

        Assert.Equal(["[dbo].[child]", "[dbo].[parent]"], result.Inserted.Order(StringComparer.Ordinal));
        Assert.All(result.Tables, table => Assert.Equal(SeedOutcome.Seeded, table.Outcome));
        Assert.Equal("With a row in each parent: [dbo].[parent].", result.Tables[0].Message);
        Assert.Equal("As the parent of another changed table.", result.Tables[1].Message);
        Assert.Equal(1, await database.ScalarAsync("select count(*) from dbo.parent;"));
    }

    private static Task<MinimalSeed.SeedResult> SeedAsync(TestDatabase database, params string[] tables) =>
        MinimalSeed.SeedAsync(database.Target, tables, Array.Empty<string>().ToLookup(value => value),
            new Dictionary<string, string>(), new HashSet<(string, string)>(), new UpgradeCheckSettings().ValidationFunctions,
            TestContext.Current.CancellationToken);
}
