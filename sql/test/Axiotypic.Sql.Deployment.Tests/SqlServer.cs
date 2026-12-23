// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Diagnostics.CodeAnalysis;
using System.Runtime.CompilerServices;
using Microsoft.Data.SqlClient;
using Xunit.v3;

namespace Axiotypic.Sql.Deployment.Tests;

/// <summary>
/// The SQL Server that the live tests use. They run when <see cref="Variable"/> holds a connection string, whose login must
/// be able to create databases, and they need sqlpackage on the path. Otherwise they are skipped. Each test creates its own
/// databases and drops only those.
/// </summary>
internal static class SqlServer
{
    public const string Variable = "AXIOTYPIC_SQL_TESTS_CONNECTION";
    public const string Collation = "Latin1_General_100_BIN2_UTF8";

    private static readonly string? s_connectionString = Environment.GetEnvironmentVariable(Variable);

    /// <summary>The mark of a test that needs a server. The attributes below add it, so that no test can lack it.</summary>
    public static IReadOnlyCollection<KeyValuePair<string, string>> Traits { get; } = [new("Tier", "Functional")];

    public static bool IsAvailable => !string.IsNullOrEmpty(s_connectionString);

    public static string ConnectionString(string database) =>
        new SqlConnectionStringBuilder(s_connectionString) { InitialCatalog = database, Pooling = false }.ConnectionString;

    public static string Name => new SqlConnectionStringBuilder(s_connectionString).DataSource;

    public static SqlSignIn SignIn => SqlSignIn.FromConnectionString(ConnectionString("master"));
}

/// <summary>A test that needs a SQL Server.</summary>
[AttributeUsage(AttributeTargets.Method)]
internal sealed class SqlServerFactAttribute : FactAttribute, ITraitAttribute
{
    public SqlServerFactAttribute([CallerFilePath] string? sourceFilePath = null, [CallerLineNumber] int sourceLineNumber = -1)
        : base(sourceFilePath, sourceLineNumber)
    {
        Skip = $"Set {SqlServer.Variable} to the connection string of a SQL Server.";
        SkipType = typeof(SqlServer);
        SkipUnless = nameof(SqlServer.IsAvailable);
    }

    public IReadOnlyCollection<KeyValuePair<string, string>> GetTraits() => SqlServer.Traits;
}

/// <summary>A test with data that needs a SQL Server.</summary>
[AttributeUsage(AttributeTargets.Method)]
internal sealed class SqlServerTheoryAttribute : TheoryAttribute, ITraitAttribute
{
    public SqlServerTheoryAttribute([CallerFilePath] string? sourceFilePath = null, [CallerLineNumber] int sourceLineNumber = -1)
        : base(sourceFilePath, sourceLineNumber)
    {
        Skip = $"Set {SqlServer.Variable} to the connection string of a SQL Server.";
        SkipType = typeof(SqlServer);
        SkipUnless = nameof(SqlServer.IsAvailable);
    }

    public IReadOnlyCollection<KeyValuePair<string, string>> GetTraits() => SqlServer.Traits;
}

/// <summary>A database that one test creates and drops.</summary>
[SuppressMessage("Security", "CA2100:Review SQL queries for security vulnerabilities", Justification = "Every statement is the test's own.")]
internal sealed class TestDatabase : IAsyncDisposable
{
    private const string Prefix = "axiotypic-sql-test-";

    private TestDatabase(string id, string name)
    {
        Id = id;
        Name = name;
    }

    /// <summary>The id a request gives.</summary>
    public string Id { get; }

    /// <summary>The database's name on the server.</summary>
    public string Name { get; }

    public SqlServerTarget Target => new(SqlServer.Name, Name, SqlServer.SignIn);

    public static async Task<TestDatabase> CreateAsync(string collation = SqlServer.Collation)
    {
        var id = Prefix + Guid.NewGuid().ToString("N")[..12];
        await ExecuteAsync("master", $"create database [{id}] collate {collation};");
        return new TestDatabase(id, id);
    }

    /// <summary>The name of a database that an upgrade check will create.</summary>
    public static TestDatabase ForUpgradeCheck()
    {
        var id = Prefix + Guid.NewGuid().ToString("N")[..12];
        return new TestDatabase(id, id + new UpgradeCheckSettings().DatabaseSuffix);
    }

    public Task ExecuteAsync(string sql) => ExecuteAsync(Name, sql);

    public async Task<object?> ScalarAsync(string sql)
    {
        await using var connection = new SqlConnection(SqlServer.ConnectionString(Name));
        await connection.OpenAsync(TestContext.Current.CancellationToken);
        using var command = connection.CreateCommand();
        command.CommandText = sql;
        return await command.ExecuteScalarAsync(TestContext.Current.CancellationToken);
    }

    public async ValueTask DisposeAsync() => await ExecuteAsync("master", $"""
        if db_id(N'{Name}') is not null
        begin
            alter database [{Name}] set single_user with rollback immediate;
            drop database [{Name}];
        end
        """, CancellationToken.None);

    private static async Task ExecuteAsync(string database, string sql, CancellationToken? cancellationToken = null)
    {
        var token = cancellationToken ?? TestContext.Current.CancellationToken;
        await using var connection = new SqlConnection(SqlServer.ConnectionString(database));
        await connection.OpenAsync(token);
        using var command = connection.CreateCommand();
        command.CommandText = sql;
        await command.ExecuteNonQueryAsync(token);
    }
}
