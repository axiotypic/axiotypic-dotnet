// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Text.RegularExpressions;

namespace Axiotypic.Sql.Deployment;

/// <summary>Whether the script a publish would run is the one that was reviewed.</summary>
/// <param name="Equal">Whether they are the same.</param>
/// <param name="RefreshRunsSorted">
/// Whether a run of module refreshes was out of name order in either script, so that both were compared with each
/// run sorted.
/// </param>
/// <param name="FirstDifference">Where they first differ.</param>
public sealed record ScriptComparison(bool Equal, bool RefreshRunsSorted, ScriptDifference? FirstDifference);

/// <summary>The first line at which two scripts differ.</summary>
/// <param name="Line">The line's number.</param>
/// <param name="Reviewed">The line in the reviewed script, or <see langword="null"/> past its end.</param>
/// <param name="Fresh">The line in the fresh script, or <see langword="null"/> past its end.</param>
public sealed record ScriptDifference(int Line, string? Reviewed, string? Fresh);

/// <summary>
/// Compares the script a publish would run with the one that was reviewed. sqlpackage plans again when it publishes,
/// and an approval can wait for hours, so a change to the database in between would otherwise be published unseen.
/// The script is compared rather than the report, because only the script holds the database options and the
/// post-deployment steps.
/// </summary>
internal static partial class PublishScripts
{
    /// <summary>
    /// Compares the whole text ordinally, with LF for CRLF and one reordering forgiven. sqlpackage can order a run of
    /// module refreshes differently for two sign-ins, so each run of two or more is compared in name order. Which
    /// modules a run refreshes must still match.
    /// </summary>
    public static ScriptComparison Compare(string reviewedText, string freshText)
    {
        var reviewedExact = reviewedText.Replace("\r\n", "\n", StringComparison.Ordinal);
        var freshExact = freshText.Replace("\r\n", "\n", StringComparison.Ordinal);
        if (string.Equals(reviewedExact, freshExact, StringComparison.Ordinal))
        {
            return new ScriptComparison(true, false, null);
        }

        var reviewed = SortRefreshRuns(reviewedExact);
        var fresh = SortRefreshRuns(freshExact);
        var sorted = !string.Equals(reviewed, reviewedExact, StringComparison.Ordinal) || !string.Equals(fresh, freshExact, StringComparison.Ordinal);
        return string.Equals(reviewed, fresh, StringComparison.Ordinal)
            ? new ScriptComparison(true, sorted, null)
            : new ScriptComparison(false, sorted, FirstDifference(reviewed, fresh));
    }

    // Each run is a permutation of its own units, and only a run is: a refresh that moves across any
    // other statement still changes the text, as does a run that gains, loses or changes a unit.
    private static string SortRefreshRuns(string text)
    {
        var state = default(SqlCmdLineState);
        var position = 0;
        return RefreshRun().Replace(text, run =>
        {
            // A script can contain the exact same lines inside a multi-line identifier, comment or string.
            // Carry the lexical state forward once, even when the previous match was inside such a token.
            while (position < run.Index)
            {
                var line = SqlCmdScript.ReadLine(text, ref position);
                if (!state.InCode || line.TrimStart() is not [':', ..])
                {
                    state = state.After(line);
                }
            }

            if (!state.InCode)
            {
                return run.Value;
            }

            var units = RefreshUnit().Matches(run.Value).Select(unit => unit.Value).ToArray();
            // By construction the units tile the run; if they ever did not, sorting would rewrite text
            // rather than reorder it, so the run is left for the exact comparison to judge.
            if (!string.Equals(string.Concat(units), run.Value, StringComparison.Ordinal))
            {
                return run.Value;
            }

            Array.Sort(units, StringComparer.Ordinal);
            return string.Concat(units);
        });
    }

    private static ScriptDifference FirstDifference(string reviewed, string fresh)
    {
        var reviewedLines = reviewed.Split('\n');
        var freshLines = fresh.Split('\n');
        var line = 0;
        while (line < reviewedLines.Length && line < freshLines.Length && reviewedLines[line] == freshLines[line])
        {
            line++;
        }

        return new ScriptDifference(
            line + 1,
            line < reviewedLines.Length ? reviewedLines[line] : null,
            line < freshLines.Length ? freshLines[line] : null);
    }

    // One DacFx refresh: the operation PRINT and the sp_refreshsqlmodule it announces, each its own
    // batch, naming the same module, with only empty lines between.
    private const string Unit = @"PRINT N'Refreshing [A-Za-z][A-Za-z -]* (?<module>\[(?:[^'\n]|'')+\])\.\.\.';\n+GO\n" +
        @"EXECUTE sp_refreshsqlmodule N'\k<module>';\n+GO\n";

    [GeneratedRegex(Unit, RegexOptions.CultureInvariant)]
    private static partial Regex RefreshUnit();

    [GeneratedRegex("^(?:" + Unit + "){2,}", RegexOptions.Multiline | RegexOptions.CultureInvariant)]
    private static partial Regex RefreshRun();
}
