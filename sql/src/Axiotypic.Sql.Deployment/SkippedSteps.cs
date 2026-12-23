// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Diagnostics.CodeAnalysis;
using System.Text;

namespace Axiotypic.Sql.Deployment;

/// <summary>
/// The pre-deployment steps of a DACPAC that is published to a database without a step journal. The publish creates the
/// journal after they run, so none could be recorded, and a later publish would run each again over new rows. So a
/// step's wrapper refuses such a database when it has rows. When it has none, there is nothing for the step to change.
/// The wrapper then skips the step, and the publish records it here once the journal is there.
/// </summary>
[SuppressMessage("Security", "CA2100:Review SQL queries for security vulnerabilities",
    Justification = "The journal's names and the ids are held to strict patterns, and each other value is a quoted literal.")]
internal sealed class SkippedSteps
{
    public const string GateName = "stepJournal";

    /// <summary>
    /// The condition that a database has rows. The catalog does not count a memory-optimized table's, so one of those
    /// counts as having some.
    /// </summary>
    public const string HasRows =
        "exists (select 1 from sys.tables t join sys.partitions p on p.object_id = t.object_id " +
        "where t.is_ms_shipped = 0 and t.name <> '__RefactorLog' and (p.rows > 0 or t.is_memory_optimized = 1))";

    private readonly JournalSettings _journal;
    private readonly IReadOnlyList<(string Id, string Hash)> _steps;
    private readonly string _version;

    private SkippedSteps(JournalSettings journal, IReadOnlyList<(string Id, string Hash)> steps, string version)
    {
        _journal = journal;
        _steps = steps;
        _version = version;
    }

    /// <summary>The steps that a publish of <paramref name="dacpac"/> to an empty database skips.</summary>
    /// <exception cref="SqlDeploymentException">A step does not declare its hash, so it could not be recorded.</exception>
    public static SkippedSteps OnEmptyDatabase(JournalSettings journal, Dacpac dacpac) =>
        new(journal, OnceOnlySteps.PreStepHashes(dacpac), SqlPackage.JournaledVersion(dacpac));

    /// <summary>The steps that a publish of <paramref name="dacpac"/> to <paramref name="target"/> would skip now.</summary>
    public static async Task<SkippedSteps> FindAsync(JournalSettings journal, Dacpac dacpac, SqlServerTarget target, CancellationToken cancellationToken)
    {
        var recordable = !OnceOnlySteps.InDacpac(dacpac).Any(step => step.Side is StepSide.Pre) ||
            await IsAsync(target, $"object_id(N'{journal.Steps}', N'U') is not null", cancellationToken).ConfigureAwait(false);
        return recordable ? new SkippedSteps(journal, [], "") : OnEmptyDatabase(journal, dacpac);
    }

    /// <summary>The <c>stepJournal</c> gate: whether each pre-deployment step that a publish runs can be recorded.</summary>
    public static async Task<GateResult> GateAsync(JournalSettings journal, Dacpac dacpac, SqlServerTarget target, CancellationToken cancellationToken)
    {
        var skipped = await FindAsync(journal, dacpac, target, cancellationToken).ConfigureAwait(false);
        return skipped._steps.Count > 0 && await IsAsync(target, HasRows, cancellationToken).ConfigureAwait(false)
            ? GateResult.Refuse(GateName, Explain(journal, string.Join(", ", skipped._steps.Select(step => step.Id)), "the database"))
            : GateResult.Pass(GateName);
    }

    public static string Explain(JournalSettings journal, string steps, string where) =>
        $"{steps} would run before the schema changes, and {where} has no {journal.Steps} to record that in, so a later publish would run it again. " +
        "Publish a release that adds the journal first, and the step in a release after it.";

    /// <summary>The statements that record the steps. They do nothing when the journal is missing or has the step already.</summary>
    public string InsertStatements()
    {
        var text = new StringBuilder();
        foreach (var (id, hash) in _steps)
        {
            _ = text.Append(
                $"""
                if object_id(N'{_journal.Steps}', N'U') is not null
                    exec sp_executesql
                        N'insert into {_journal.Steps} (step_id, side, dacpac_version, script_hash)
                          select @id, ''pre'', @version, @hash where not exists (select 1 from {_journal.Steps} where step_id = @id);',
                        N'@id varchar(128), @version varchar(64), @hash char(64)',
                        @id = '{id}', @version = '{_version.Replace("'", "''", StringComparison.Ordinal)}', @hash = '{hash}';

                """.ReplaceLineEndings("\n"));
        }

        return text.ToString();
    }

    public async Task RecordAsync(SqlServerTarget target, CancellationToken cancellationToken)
    {
        if (_steps.Count is 0)
        {
            return;
        }

        var connection = await target.OpenConnectionAsync(cancellationToken).ConfigureAwait(false);
        await using (connection.ConfigureAwait(false))
        {
            using var command = connection.CreateCommand();
            command.CommandText = InsertStatements();
            _ = await command.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
        }
    }

    private static async Task<bool> IsAsync(SqlServerTarget target, string condition, CancellationToken cancellationToken)
    {
        var connection = await target.OpenConnectionAsync(cancellationToken).ConfigureAwait(false);
        await using (connection.ConfigureAwait(false))
        {
            using var command = connection.CreateCommand();
            command.CommandText = $"select case when {condition} then 1 else 0 end;";
            return await command.ExecuteScalarAsync(cancellationToken).ConfigureAwait(false) is 1;
        }
    }
}
