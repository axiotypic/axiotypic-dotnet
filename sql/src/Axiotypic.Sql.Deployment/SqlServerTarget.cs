// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Microsoft.Data.SqlClient;

namespace Axiotypic.Sql.Deployment;

/// <summary>A database, and how to sign in to its server.</summary>
/// <remarks>The server and database come from here alone. A connection string supplies only credentials and options.</remarks>
public sealed class SqlServerTarget
{
    private readonly SqlSignIn _signIn;

    /// <summary>Initializes a target.</summary>
    /// <param name="server">The server, as a connection string's data source.</param>
    /// <param name="database">The database's name on the server.</param>
    /// <param name="signIn">How to sign in. Targets can share one.</param>
    public SqlServerTarget(string server, string database, SqlSignIn signIn)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(server);
        ArgumentException.ThrowIfNullOrWhiteSpace(database);
        ArgumentNullException.ThrowIfNull(signIn);
        Server = server;
        Database = database;
        _signIn = signIn;
    }

    /// <summary>The server, as a connection string's data source.</summary>
    public string Server { get; }

    /// <summary>The database's name on the server.</summary>
    public string Database { get; }

    internal SqlServerTarget OnDatabase(string database) => new(Server, database, _signIn);

    // Every action refreshes first, so none runs on a token taken for an earlier one.
    internal Task RefreshAsync(CancellationToken cancellationToken) => _signIn.RefreshAsync(cancellationToken);

    // The arguments that name and reach the target. They go in a response file, never on a command line.
    internal IEnumerable<string> SqlPackageArguments() => _signIn.UsesToken
        ? [$"/TargetServerName:{Server}", $"/TargetDatabaseName:{Database}", $"/AccessToken:{_signIn.Token}"]
        : [$"/TargetConnectionString:{_signIn.ConnectionString(Server, Database)}"];

    /// <summary>Refreshes the sign-in if it needs it, and opens an unpooled connection.</summary>
    internal async Task<SqlConnection> OpenConnectionAsync(CancellationToken cancellationToken)
    {
        await RefreshAsync(cancellationToken).ConfigureAwait(false);
        var connection = CreateConnection();
        try
        {
            await connection.OpenAsync(cancellationToken).ConfigureAwait(false);
            return connection;
        }
        catch
        {
            await connection.DisposeAsync().ConfigureAwait(false);
            throw;
        }
    }

    /// <summary>Replaces every credential this target has used with <c>***</c>.</summary>
    /// <param name="text">Text that may quote a credential.</param>
    public string Redact(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        return _signIn.Redact(text);
    }

    private SqlConnection CreateConnection() => _signIn.UsesToken
        ? new SqlConnection(new SqlConnectionStringBuilder { DataSource = Server, InitialCatalog = Database, Encrypt = true, Pooling = false }.ConnectionString)
        {
            AccessToken = _signIn.Token,
        }
        : new SqlConnection(_signIn.ConnectionString(Server, Database));
}
