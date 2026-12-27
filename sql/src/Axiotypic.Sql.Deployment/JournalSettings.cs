// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Text.RegularExpressions;

namespace Axiotypic.Sql.Deployment;

/// <summary>
/// Where a database keeps its two journals: one row for each release published to it, and one for each once-only
/// step it has run. The SQL project declares both tables.
/// </summary>
public sealed partial record JournalSettings
{
    /// <summary>The schema that holds both tables.</summary>
    public string Schema { get; init; } = "deploy";

    /// <summary>The table with a row for each release applied.</summary>
    public string ReleaseTable { get; init; } = "applied_schema";

    /// <summary>The table with a row for each once-only step applied.</summary>
    public string StepTable { get; init; } = "applied_step";

    /// <summary>
    /// The repository that a release row naming none came from. When it is <see langword="null"/>, such a row
    /// counts as the publishing repository's own.
    /// </summary>
    public string? RepositoryForUnnamedRows { get; init; }

    // Bracketed, as a model names them, because a name can be a reserved word.
    internal string Releases => $"[{Schema}].[{ReleaseTable}]";

    internal string Steps => $"[{Schema}].[{StepTable}]";

    /// <summary>
    /// The SQL files that declare the journal, for a SQL project to compile: the schema and its two tables, keyed
    /// by a file name for each.
    /// </summary>
    /// <exception cref="SqlDeploymentException">A name is not a regular identifier.</exception>
    public IReadOnlyDictionary<string, string> CreateModelScripts()
    {
        Validate();
        return new Dictionary<string, string>(StringComparer.Ordinal)
        {
            [$"{Schema}.sql"] = $"create schema [{Schema}];\n",
            [$"{Schema}.{ReleaseTable}.sql"] = $"""
                create table {Releases}
                (
                    [id] bigint identity(1, 1) not null constraint [pk_{ReleaseTable}] primary key,
                    [commit_sha] varchar(64) not null,
                    [applied_at] datetimeoffset not null,
                    [run_url] nvarchar(256) null,
                    [repository] varchar(140) null,
                    [release_tag] varchar(256) null,
                    [dacpac_sha256] varchar(64) null
                );

                """.ReplaceLineEndings("\n"),
            [$"{Schema}.{StepTable}.sql"] = $"""
                create table {Steps}
                (
                    [step_id] varchar(128) not null constraint [pk_{StepTable}] primary key,
                    [side] varchar(4) not null constraint [ck_{StepTable}_side] check ([side] = 'post' or [side] = 'pre'),
                    [applied_at] datetimeoffset not null constraint [df_{StepTable}_applied_at] default (sysutcdatetime()),
                    [applied_by] nvarchar(128) not null constraint [df_{StepTable}_applied_by] default (original_login()),
                    [dacpac_version] varchar(64) not null,
                    [script_hash] char(64) not null
                );

                """.ReplaceLineEndings("\n"),
        };
    }

    internal void Validate()
    {
        foreach (var name in (string[])[Schema, ReleaseTable, StepTable])
        {
            SqlDeploymentSettings.Require(Identifier().IsMatch(name), $"the journal name '{name}' is not a regular identifier: letters, digits and _, not starting with a digit.");
        }

        SqlDeploymentSettings.Require(!string.Equals(ReleaseTable, StepTable, StringComparison.OrdinalIgnoreCase), "the two journals need different tables.");
    }

    [GeneratedRegex(@"\A[A-Za-z_][A-Za-z0-9_]{0,99}\z", RegexOptions.CultureInvariant)]
    private static partial Regex Identifier();
}
