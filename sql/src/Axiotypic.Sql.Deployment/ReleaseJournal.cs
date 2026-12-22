// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Data;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;

namespace Axiotypic.Sql.Deployment;

/// <summary>A release that a database's journal says was applied to it.</summary>
/// <param name="Repository">The repository it came from, or <see langword="null"/> when the row names none.</param>
/// <param name="Release">Its tag, or <see langword="null"/> when the row names none.</param>
/// <param name="Commit">Its commit.</param>
/// <param name="DacpacSha256">The SHA-256 of the file, or <see langword="null"/> when the row names none.</param>
/// <param name="AppliedAt">When it was applied.</param>
/// <param name="RunUrl">The run that applied it, or <see langword="null"/> when the row names none.</param>
public sealed record AppliedRelease(string? Repository, string? Release, string? Commit, string? DacpacSha256, DateTimeOffset AppliedAt, string? RunUrl);

/// <summary>
/// The release journal: one row for each publish that was confirmed. Rows are only ever added. The SQL project
/// declares the table, because a table the model lacks would be reported as drift.
/// </summary>
[SuppressMessage("Security", "CA2100:Review SQL queries for security vulnerabilities",
    Justification = "Only the journal's names reach the text, and the settings hold them to regular identifiers.")]
internal sealed class ReleaseJournal(JournalSettings settings)
{
    private static readonly (string Name, string Type)[] s_read =
    [
        ("repository", "varchar(140)"), ("release_tag", "varchar(256)"), ("commit_sha", "varchar(64)"), ("dacpac_sha256", "varchar(64)"), ("run_url", "nvarchar(256)"),
    ];

    private static readonly string[] s_columns = ["commit_sha", "applied_at", "run_url", "repository", "release_tag", "dacpac_sha256"];

    /// <summary>Whether the database has the journal, and its rows, newest first.</summary>
    public async Task<(bool Exists, IReadOnlyList<AppliedRelease> Rows)> ReadAsync(SqlServerTarget target, CancellationToken cancellationToken)
    {
        // A column the table lacks reads as null, so a journal made before a column was added can still be read.
        var columns = string.Join("\n        + N', ' + ", s_read.Select(column =>
            $"case when col_length(N'{settings.Releases}', N'{column.Name}') is null then N'cast(null as {column.Type})' else N'{column.Name}' end"));
        var connection = await target.OpenConnectionAsync(cancellationToken).ConfigureAwait(false);
        await using (connection.ConfigureAwait(false))
        {
            using var command = connection.CreateCommand();
            command.CommandText = $"""
                set nocount on;
                if object_id(N'{settings.Releases}', N'U') is null
                    select cast(0 as bit);
                else
                begin
                    select cast(1 as bit);
                    declare @read nvarchar(max) = N'select ' + {columns}
                        + N', applied_at from {settings.Releases} order by id desc;';
                    exec sp_executesql @read;
                end
                """;
            var reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
            await using (reader.ConfigureAwait(false))
            {
                if (!await reader.ReadAsync(cancellationToken).ConfigureAwait(false) || !reader.GetBoolean(0))
                {
                    return (false, []);
                }

                var rows = new List<AppliedRelease>();
                if (await reader.NextResultAsync(cancellationToken).ConfigureAwait(false))
                {
                    while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
                    {
                        string? Text(int ordinal) => reader.IsDBNull(ordinal) || string.IsNullOrWhiteSpace(reader.GetString(ordinal)) ? null : reader.GetString(ordinal);
                        rows.Add(new AppliedRelease(Text(0), Text(1), Text(2), Text(3), reader.GetDateTimeOffset(5), Text(4)));
                    }
                }

                return (true, rows);
            }
        }
    }

    /// <summary>Adds a publish's row.</summary>
    public async Task InsertAsync(SqlServerTarget target, AppliedRelease applied, CancellationToken cancellationToken)
    {
        var connection = await target.OpenConnectionAsync(cancellationToken).ConfigureAwait(false);
        await using (connection.ConfigureAwait(false))
        {
            using var command = connection.CreateCommand();
            command.CommandText = $"""
                insert into {settings.Releases} ({string.Join(", ", s_columns)})
                values ({string.Join(", ", s_columns.Select(column => "@" + column))});
                """;
            _ = command.Parameters.Add("@commit_sha", SqlDbType.VarChar, 64).Value = applied.Commit;
            _ = command.Parameters.Add("@applied_at", SqlDbType.DateTimeOffset).Value = applied.AppliedAt;
            _ = command.Parameters.Add("@run_url", SqlDbType.NVarChar, 256).Value = (object?)applied.RunUrl ?? DBNull.Value;
            _ = command.Parameters.Add("@repository", SqlDbType.VarChar, 140).Value = applied.Repository;
            _ = command.Parameters.Add("@release_tag", SqlDbType.VarChar, 256).Value = applied.Release;
            _ = command.Parameters.Add("@dacpac_sha256", SqlDbType.VarChar, 64).Value = applied.DacpacSha256;
            _ = await command.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
        }
    }

    /// <summary>
    /// The same insert for a person to run. It is written before anything after the publish can fail.
    /// </summary>
    public string InsertStatement(AppliedRelease applied) =>
        $"""
        set nocount on;
        insert into {settings.Releases} ({string.Join(", ", s_columns)})
        values ({Literal(applied.Commit)}, {Literal(Instant(applied.AppliedAt))}, {Literal(applied.RunUrl)}, {Literal(applied.Repository)}, {Literal(applied.Release)}, {Literal(applied.DacpacSha256)});

        """.ReplaceLineEndings("\n");

    /// <summary>
    /// Why a publish of a DACPAC could not record itself, or <see langword="null"/>. It is asked before anything is
    /// written, because a publish that lands and cannot write its row needs a person.
    /// </summary>
    public string? Problem(Dacpac dacpac)
    {
        if (dacpac.Columns(settings.ReleasesInModel) is not { } columns)
        {
            return $"{dacpac.FileName} declares no table {settings.ReleasesInModel}, so a publish of it could not be recorded. Add the journal's tables to the SQL project.";
        }

        var missing = s_columns.Append("id").Except(columns.Select(column => column.Name), StringComparer.Ordinal).ToList();
        if (missing.Count > 0)
        {
            return $"{dacpac.FileName} declares {settings.ReleasesInModel} without the column(s) {string.Join(", ", missing)}, so a publish of it could not be recorded.";
        }

        var required = columns
            .Where(column => !s_columns.Contains(column.Name, StringComparer.Ordinal) && !column.Nullable && !column.Identity && !column.Computed &&
                !dacpac.HasDefault($"{settings.ReleasesInModel}.{SqlModelName.Bracket(column.Name)}"))
            .Select(column => column.Name)
            .ToList();
        return required.Count > 0
            ? $"{dacpac.FileName} declares {settings.ReleasesInModel} with NOT NULL column(s) that a publish does not write and that have no default: {string.Join(", ", required)}. Give each a default."
            : null;
    }

    /// <summary>An instant as the journal's statements and messages write it: ISO 8601 in UTC.</summary>
    public static string Instant(DateTimeOffset value) => value.UtcDateTime.ToString("o", CultureInfo.InvariantCulture);

    private static string Literal(string? value) => value is null ? "null" : "N'" + value.Replace("'", "''", StringComparison.Ordinal) + "'";
}
