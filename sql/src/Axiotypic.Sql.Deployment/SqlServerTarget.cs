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
    /// <param name="databaseName">The database's name on the server.</param>
    /// <param name="signIn">How to sign in. Targets can share one.</param>
    public SqlServerTarget(string server, string databaseName, SqlSignIn signIn)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(server);
        ArgumentException.ThrowIfNullOrWhiteSpace(databaseName);
        ArgumentNullException.ThrowIfNull(signIn);
        Server = server;
        DatabaseName = databaseName;
        _signIn = signIn;
    }

    /// <summary>The server, as a connection string's data source.</summary>
    public string Server { get; }

    /// <summary>The database's name on the server.</summary>
    public string DatabaseName { get; }

    internal SqlServerTarget OnDatabase(string databaseName) => new(Server, databaseName, _signIn);

    // The arguments that name and reach the target. They go in a response file, never on a command line.
    internal async Task<string[]> SqlPackageArgumentsAsync(CancellationToken cancellationToken) =>
        await _signIn.GetTokenAsync(cancellationToken).ConfigureAwait(false) is { } token
            ? [$"/TargetServerName:{Server}", $"/TargetDatabaseName:{DatabaseName}", $"/AccessToken:{token}"]
            : [$"/TargetConnectionString:{_signIn.ConnectionString(Server, DatabaseName)}"];

    /// <summary>Refreshes the sign-in if it needs it, and opens an unpooled connection.</summary>
    internal async Task<SqlConnection> OpenConnectionAsync(CancellationToken cancellationToken)
    {
        var token = await _signIn.GetTokenAsync(cancellationToken).ConfigureAwait(false);
        var connection = CreateConnection(token);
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

    private SqlConnection CreateConnection(string? token) => token is not null
        ? new SqlConnection(new SqlConnectionStringBuilder { DataSource = Server, InitialCatalog = DatabaseName, Encrypt = true, Pooling = false }.ConnectionString)
        {
            AccessToken = token,
        }
        : new SqlConnection(_signIn.ConnectionString(Server, DatabaseName));
}
