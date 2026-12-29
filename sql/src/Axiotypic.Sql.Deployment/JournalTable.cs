// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Sql.Deployment;

/// <summary>Whether a DACPAC declares a journal's table in a form that its rows can be written to.</summary>
internal static class JournalTable
{
    /// <summary>
    /// Why a row could not be written, or <see langword="null"/>. It is asked before a publish, because one that lands
    /// and cannot be recorded needs a person.
    /// </summary>
    /// <param name="dacpac">The DACPAC.</param>
    /// <param name="table">The table, as <c>[schema].[table]</c>.</param>
    /// <param name="written">The columns that a row is written with.</param>
    /// <param name="read">Other columns that the journal's readers use.</param>
    /// <param name="recorded">What a row records, to say what could not be.</param>
    public static string? Problem(Dacpac dacpac, string table, IReadOnlyList<string> written, IReadOnlyList<string> read, string recorded)
    {
        if (dacpac.Columns(table) is not { } columns)
        {
            return $"{dacpac.FileName} declares no table {table}, so {recorded} could not be recorded. Add the journal's tables to the SQL project.";
        }

        var missing = written.Concat(read).Except(columns.Select(column => column.Name), StringComparer.Ordinal).ToList();
        if (missing.Count > 0)
        {
            return $"{dacpac.FileName} declares {table} without the column(s) {string.Join(", ", missing)}, so {recorded} could not be recorded.";
        }

        var generated = columns
            .Where(column => (column.Identity || column.Computed) && written.Contains(column.Name, StringComparer.Ordinal))
            .Select(column => column.Name)
            .ToList();
        if (generated.Count > 0)
        {
            return $"{dacpac.FileName} declares {table} with identity or computed column(s) {string.Join(", ", generated)}. The journal insert needs to write these columns.";
        }

        var required = columns
            .Where(column => !written.Contains(column.Name, StringComparer.Ordinal) && !column.Nullable && !column.Identity && !column.Computed &&
                !dacpac.HasDefault($"{table}.{SqlModelName.Bracket(column.Name)}"))
            .Select(column => column.Name)
            .ToList();
        return required.Count > 0
            ? $"{dacpac.FileName} declares {table} with NOT NULL column(s) that nothing writes and that have no default: {string.Join(", ", required)}. Give each a default."
            : null;
    }
}
