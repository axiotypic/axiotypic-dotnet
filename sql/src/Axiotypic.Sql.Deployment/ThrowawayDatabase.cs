// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Diagnostics;
using System.Diagnostics.CodeAnalysis;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using Microsoft.Data.SqlClient;

namespace Axiotypic.Sql.Deployment;

/// <summary>Which database a name stands for. One that is dropped and recreated under its name is another.</summary>
internal sealed record DatabaseIdentity(int Id, DateTime Created);

/// <summary>
/// The throwaway database that an upgrade check runs on. Only a database whose name ends with the settings' suffix is
/// ever dropped.
/// </summary>
internal sealed partial class ThrowawayDatabase(
    UpgradeCheckSettings settings, SqlPackage sqlPackage, TextWriter log, SqlServerTarget master, SqlServerTarget database)
{
    /// <summary>The length a database's name must stay below, which leaves SQL Server room for the names of its files.</summary>
    public const int MaximumNameLength = 128;

    private const int Attempts = 3;

    // 1807: CREATE DATABASE could not lock model. 5061: ALTER DATABASE could not lock the new database while SQL
    // Server's own tasks held it. 1802 and 5069 say only that the statement failed, so neither is a reason to retry.
    private static readonly int[] s_lockErrors = [1807, 5061];
    private static readonly int[] s_lockCompanions = [1802, 5069];
    // Each says that the account may not read the server's state: 262 on Azure SQL Database, 297 and 300 on SQL Server.
    private static readonly int[] s_permissionErrors = [262, 297, 300];

    /// <summary>
    /// Drops the database and creates it again, empty and in the DACPAC's collation, then publishes the DACPAC to it.
    /// </summary>
    /// <remarks>
    /// sqlpackage sets database options with ROLLBACK IMMEDIATE, which fails while SQL Server's own tasks for a new
    /// database hold it. So installs on one server from this machine take turns, and one that fails only for a lock on
    /// the new database is tried again.
    /// </remarks>
    public async Task<PublishRunResult> InstallAsync(Dacpac dacpac, string profilePath, string logPath, CancellationToken cancellationToken)
    {
        if (!database.Database.EndsWith(settings.DatabaseSuffix, StringComparison.Ordinal))
        {
            throw new SqlDeploymentException($"Refusing to recreate '{database.Database}'. Only a database whose name ends with '{settings.DatabaseSuffix}' may be dropped.");
        }

        var collation = dacpac.Collation();
        if (!CollationName().IsMatch(collation))
        {
            throw new SqlDeploymentException($"{dacpac.FileName} has the collation '{collation}', which is not a collation name.");
        }

        var overrides = sqlPackage.Overrides(dacpac, allowDataLoss: false);
        var serverLock = await ServerLock.AcquireAsync(settings.ServerLock, master.Server, cancellationToken).ConfigureAwait(false);
        await using (serverLock.ConfigureAwait(false))
        {
            for (var attempt = 1; ; attempt++)
            {
                DatabaseIdentity created;
                try
                {
                    created = await RecreateAsync(collation, cancellationToken).ConfigureAwait(false);
                }
                catch (SqlException exception) when (attempt < Attempts && IsRetryable(exception.Errors.Cast<SqlError>().Select(error => error.Number)))
                {
                    await RetryAfterAsync(attempt, "created the database", cancellationToken).ConfigureAwait(false);
                    continue;
                }

                var result = await sqlPackage.PublishAsync(dacpac.Path, profilePath, database, overrides, logPath, cancellationToken).ConfigureAwait(false);
                if (result.Succeeded || attempt >= Attempts || !IsRetryable(result.Output))
                {
                    return result with { Created = created };
                }

                await RetryAfterAsync(attempt, "published", cancellationToken).ConfigureAwait(false);
            }
        }
    }

    /// <summary>
    /// What sqlpackage said about a failed publish. Its errors come first, so that a warning about data loss never
    /// crowds them out.
    /// </summary>
    public static string Explain(string output)
    {
        var lines = output.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        var relevant = lines.Where(line => RelevantLine().IsMatch(line) && !line.Contains("The executed script", StringComparison.Ordinal)).ToList();
        var chosen = relevant.Where(line => ErrorLine().IsMatch(line)).Concat(relevant.Where(line => !ErrorLine().IsMatch(line))).Take(3).ToList();
        return string.Join(" ", chosen.Count > 0 ? chosen : lines.TakeLast(3));
    }

    // Only when each SQL error is a lock on the new database, or the error that comes with one.
    private static bool IsRetryable(string output)
    {
        var errorLines = output.Split('\n').Select(line => line.Trim()).Where(line => line.StartsWith("Error SQL", StringComparison.Ordinal)).ToList();
        var numbers = new List<int>();
        foreach (var line in errorLines)
        {
            if (SqlClientError().Match(line) is { Success: true } match)
            {
                numbers.Add(int.Parse(match.Groups["number"].Value, System.Globalization.CultureInfo.InvariantCulture));
            }
            else if (!line.StartsWith("Error SQL72045:", StringComparison.Ordinal))
            {
                return false;
            }
        }

        return IsRetryable(numbers);
    }

    private static bool IsRetryable(IEnumerable<int> numbers)
    {
        var distinct = numbers.Distinct().ToList();
        return distinct.Any(s_lockErrors.Contains) && distinct.All(number => s_lockErrors.Contains(number) || s_lockCompanions.Contains(number));
    }

    private async Task RetryAfterAsync(int attempt, string what, CancellationToken cancellationToken)
    {
        await log.WriteLineAsync($"SQL Server held the new database while the check {what}. Trying again ({attempt + 1} of {Attempts}).".AsMemory(), cancellationToken).ConfigureAwait(false);
        await Task.Delay(TimeSpan.FromMilliseconds((1000 * attempt) + RandomNumberGenerator.GetInt32(0, 251)), cancellationToken).ConfigureAwait(false);
    }

    /// <summary>The database the name stands for now, or <see langword="null"/> when there is none.</summary>
    public async Task<DatabaseIdentity?> ReadIdentityAsync(CancellationToken cancellationToken)
    {
        var connection = await master.OpenConnectionAsync(cancellationToken).ConfigureAwait(false);
        await using (connection.ConfigureAwait(false))
        {
            return await ReadIdentityAsync(connection, database.Database, cancellationToken).ConfigureAwait(false);
        }
    }

    private static async Task<DatabaseIdentity?> ReadIdentityAsync(SqlConnection connection, string name, CancellationToken cancellationToken)
    {
        using var command = connection.CreateCommand();
        _ = command.Parameters.AddWithValue("@name", name);
        command.CommandText = "select database_id, create_date from sys.databases where name = @name;";
        var reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
        await using (reader.ConfigureAwait(false))
        {
            return await reader.ReadAsync(cancellationToken).ConfigureAwait(false) ? new DatabaseIdentity(reader.GetInt32(0), reader.GetDateTime(1)) : null;
        }
    }

    [SuppressMessage("Security", "CA2100:Review SQL queries for security vulnerabilities",
        Justification = "The name is bracketed, and the collation is held to a strict pattern.")]
    private async Task<DatabaseIdentity> RecreateAsync(string collation, CancellationToken cancellationToken)
    {
        var name = database.Database;
        if (name.Length >= MaximumNameLength)
        {
            throw new SqlDeploymentException($"'{name}' is {name.Length} characters long, and a database name must stay below {MaximumNameLength}.");
        }

        var connection = await master.OpenConnectionAsync(cancellationToken).ConfigureAwait(false);
        await using (connection.ConfigureAwait(false))
        {
            // Azure SQL Database has no single-user mode, gives db_id only for the current database, and wants the drop and
            // the create each in a batch of its own.
            List<string> statements = [$"create database {SqlModelName.Bracket(name)} collate {collation};"];
            if (await ReadIdentityAsync(connection, name, cancellationToken).ConfigureAwait(false) is { })
            {
                statements.InsertRange(0, await IsAzureSqlDatabaseAsync(connection, cancellationToken).ConfigureAwait(false)
                    ? [$"drop database {SqlModelName.Bracket(name)};"]
                    : [$"alter database {SqlModelName.Bracket(name)} set single_user with rollback immediate; drop database {SqlModelName.Bracket(name)};"]);
            }

            foreach (var statement in statements)
            {
                using var command = connection.CreateCommand();
                command.CommandTimeout = 300;
                command.CommandText = statement;
                _ = await command.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
            }

            await SettleAsync(connection, name, cancellationToken).ConfigureAwait(false);
            return await ReadIdentityAsync(connection, name, cancellationToken).ConfigureAwait(false)
                ?? throw new SqlDeploymentException($"{name} was gone as soon as it was created.");
        }
    }

    private static async Task<bool> IsAzureSqlDatabaseAsync(SqlConnection connection, CancellationToken cancellationToken)
    {
        using var command = connection.CreateCommand();
        command.CommandText = "select convert(int, serverproperty('EngineEdition'));";
        return await command.ExecuteScalarAsync(cancellationToken).ConfigureAwait(false) is 5;
    }

    // CREATE DATABASE starts tasks of SQL Server's own, such as Query Store, whose locks ROLLBACK IMMEDIATE cannot end.
    // They have finished once no other session has held a lock for half a second. An account that can create databases
    // may still not see locks. The install then starts at once, and is tried again if one of them stops it.
    private static async Task SettleAsync(SqlConnection connection, string name, CancellationToken cancellationToken)
    {
        using var probe = connection.CreateCommand();
        _ = probe.Parameters.AddWithValue("@name", name);
        probe.CommandText = """
            select count(*)
            from sys.dm_tran_locks
            where resource_type = N'DATABASE' and resource_database_id = db_id(@name) and request_session_id <> @@spid;
            """;
        var timer = Stopwatch.StartNew();
        TimeSpan? quietSince = null;
        while (true)
        {
            int holders;
            try
            {
                holders = (int)(await probe.ExecuteScalarAsync(cancellationToken).ConfigureAwait(false) ?? 0);
            }
            catch (SqlException exception) when (exception.Errors.Cast<SqlError>().Any(error => s_permissionErrors.Contains(error.Number)))
            {
                return;
            }

            if (holders > 0)
            {
                quietSince = null;
            }
            else if (quietSince is null)
            {
                quietSince = timer.Elapsed;
            }
            else if (timer.Elapsed - quietSince >= TimeSpan.FromMilliseconds(500))
            {
                return;
            }

            if (timer.Elapsed >= TimeSpan.FromSeconds(60))
            {
                throw new SqlDeploymentException($"{name} was still locked by {holders} other session(s) 60 seconds after it was created.");
            }

            await Task.Delay(100, cancellationToken).ConfigureAwait(false);
        }
    }

    [GeneratedRegex(@"^[A-Za-z0-9_]+\z", RegexOptions.CultureInvariant)]
    private static partial Regex CollationName();

    [GeneratedRegex(@"Error SQL\d+|Msg \d+|data loss|BlockOnPossibleDataLoss|Could not deploy|Rows were detected", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex RelevantLine();

    [GeneratedRegex(@"^(?:\*\*\* )?(?:Error SQL\d+|Msg \d+)", RegexOptions.CultureInvariant)]
    private static partial Regex ErrorLine();

    [GeneratedRegex(@"^Error SQL72014:.*\bMsg (?<number>\d+), Level \d+, State \d+, Line \d+", RegexOptions.CultureInvariant)]
    private static partial Regex SqlClientError();
}

/// <summary>
/// An application lock on the server that keeps two upgrade checks of one database apart. A session of its own holds it
/// until the check ends. Nothing else takes it, so the check also watches the database's identity.
/// </summary>
internal sealed class DatabaseLock : IAsyncDisposable
{
    private static readonly TimeSpan s_wait = TimeSpan.FromMinutes(10);

    private readonly SqlConnection _connection;
    private readonly string _resource;

    private DatabaseLock(SqlConnection connection, string resource)
    {
        _connection = connection;
        _resource = resource;
    }

    [SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope",
        Justification = "The connection passes to the lock, which disposes it; the finally disposes it on every other path.")]
    public static async Task<DatabaseLock> AcquireAsync(string name, SqlServerTarget master, string databaseName, CancellationToken cancellationToken)
    {
        var resource = $"{name}:{databaseName}";
        SqlConnection? connection = await master.OpenConnectionAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            using (var command = connection.CreateCommand())
            {
                command.CommandTimeout = (int)s_wait.TotalSeconds + 60;
                command.CommandText = """
                    declare @result int;
                    exec @result = sp_getapplock @Resource = @resource, @LockMode = 'Exclusive', @LockOwner = 'Session', @LockTimeout = @timeout;
                    select @result;
                    """;
                _ = command.Parameters.AddWithValue("@resource", resource);
                _ = command.Parameters.AddWithValue("@timeout", (int)s_wait.TotalMilliseconds);
                var result = (int)(await command.ExecuteScalarAsync(cancellationToken).ConfigureAwait(false))!;
                if (result < 0)
                {
                    throw new SqlDeploymentException(
                        $"Another upgrade check of {databaseName} on this server held its lock for {s_wait.TotalMinutes} minutes (sp_getapplock returned {result}).");
                }
            }

            var held = new DatabaseLock(connection, resource);
            connection = null;
            return held;
        }
        finally
        {
            if (connection is { })
            {
                await connection.DisposeAsync().ConfigureAwait(false);
            }
        }
    }

    [SuppressMessage("Design", "CA1031:Do not catch general exception types",
        Justification = "Closing the session releases the lock whatever the release call meets.")]
    public async ValueTask DisposeAsync()
    {
        try
        {
            using var command = _connection.CreateCommand();
            command.CommandText = "exec sp_releaseapplock @Resource = @resource, @LockOwner = 'Session';";
            _ = command.Parameters.AddWithValue("@resource", _resource);
            _ = await command.ExecuteNonQueryAsync(CancellationToken.None).ConfigureAwait(false);
        }
        catch (Exception)
        {
            // The session's end releases it.
        }

        await _connection.DisposeAsync().ConfigureAwait(false);
    }
}

/// <summary>
/// A lock across processes that lets one install run on a server at a time. A mutex belongs to the thread
/// that took it, so a thread of its own holds it while the caller awaits.
/// </summary>
internal sealed class ServerLock : IAsyncDisposable
{
    private readonly ManualResetEventSlim _release;
    private readonly Thread _thread;

    private ServerLock(ManualResetEventSlim release, Thread thread)
    {
        _release = release;
        _thread = thread;
    }

    [SuppressMessage("Design", "CA1031:Do not catch general exception types",
        Justification = "Whatever the holding thread meets is handed to the awaiting caller.")]
    public static async Task<ServerLock> AcquireAsync(string lockName, string server, CancellationToken cancellationToken)
    {
        var hash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(server.Trim().ToLowerInvariant())));
        var name = $"{lockName}-{hash}";
        var acquired = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new ManualResetEventSlim();
        var thread = new Thread(() =>
        {
            Mutex mutex;
            try
            {
                mutex = Open(name);
            }
            catch (Exception exception)
            {
                _ = acquired.TrySetException(exception);
                return;
            }

            using (mutex)
            {
                var timer = Stopwatch.StartNew();
                while (true)
                {
                    try
                    {
                        if (mutex.WaitOne(TimeSpan.FromSeconds(1)))
                        {
                            break;
                        }
                    }
                    catch (AbandonedMutexException)
                    {
                        // A holder that died without releasing it hands it over.
                        break;
                    }

                    if (cancellationToken.IsCancellationRequested)
                    {
                        _ = acquired.TrySetCanceled(cancellationToken);
                        return;
                    }

                    if (timer.Elapsed >= TimeSpan.FromMinutes(10))
                    {
                        _ = acquired.TrySetException(new SqlDeploymentException($"Timed out after 10 minutes waiting for another install on {server}."));
                        return;
                    }
                }

                _ = acquired.TrySetResult();
                release.Wait();
                mutex.ReleaseMutex();
            }
        })
        {
            IsBackground = true,
            Name = "axiotypic-sql server lock",
        };
        thread.Start();
        try
        {
            await acquired.Task.ConfigureAwait(false);
        }
        catch
        {
            release.Dispose();
            throw;
        }

        return new ServerLock(release, thread);
    }

    // Windows gives a mutex the rights of the account that made it, so another's machine-wide one can be closed to this
    // process. The session's own lock is then the most there is.
    private static Mutex Open(string name)
    {
        try
        {
            return new Mutex(false, name);
        }
        catch (UnauthorizedAccessException) when (name.StartsWith(UpgradeCheckSettings.MachineWide, StringComparison.Ordinal))
        {
            return new Mutex(false, name[UpgradeCheckSettings.MachineWide.Length..]);
        }
    }

    public ValueTask DisposeAsync()
    {
        _release.Set();
        _thread.Join();
        _release.Dispose();
        return ValueTask.CompletedTask;
    }
}
