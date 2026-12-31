// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Text.RegularExpressions;

namespace Axiotypic.Sql.Deployment;

/// <summary>
/// The data-loss gate. It reads what sqlpackage's DataIssue alerts say will happen, and decides which of them the
/// allowance covers. A text that matches nothing here is refused, and matching is case-sensitive for the same
/// reason. sqlpackage raises no alert for a new collation, a column made NOT NULL or many of the types that hold less
/// than the old one. <see cref="CollationChanges"/>, <see cref="NullabilityChanges"/> and <see cref="TypeChanges"/>
/// find those in the script.
/// </summary>
internal static partial class DataLoss
{
    private static readonly (DataLossKind Classification, Regex Pattern, bool CanBeAuthorized)[] s_shapes =
    [
        (DataLossKind.ColumnDrop, ColumnDropPattern(), false),
        // Before TypeChange, which matches it too.
        (DataLossKind.NonUtf8TypeChange, NonUtf8TypeChangePattern(), false),
        (DataLossKind.TypeChange, TypeChangePattern(), true),
        (DataLossKind.ObjectDrop, ObjectDropPattern(), false),
    ];

    /// <param name="report">The report taken under the publish profile.</param>
    /// <param name="readRetiredColumns">
    /// Reads the declared retirements. Called only when a column is dropped, so a declaration is
    /// checked exactly when it could authorize something.
    /// </param>
    public static IReadOnlyList<DataLossIssue> Classify(DeploymentReport report, Func<IReadOnlySet<string>> readRetiredColumns)
    {
        var retiredColumns = new Lazy<IReadOnlySet<string>>(readRetiredColumns);
        return report.DataIssueTexts.Select(text => Classify(text, retiredColumns)).ToList();
    }

    private static DataLossIssue Classify(string text, Lazy<IReadOnlySet<string>> retiredColumns)
    {
        var (classification, match, authorizable) = s_shapes
            .Select(shape => (shape.Classification, Match: shape.Pattern.Match(text), shape.CanBeAuthorized))
            .FirstOrDefault(shape => shape.Match.Success);
        var issue = new DataLossIssue
        {
            Classification = classification,
            CanBeAuthorized = authorizable,
            DeclaredRetirement = false,
            Text = text,
        };

        if (classification is DataLossKind.ColumnDrop)
        {
            var declared = retiredColumns.Value.Contains(match.Groups["name"].Value);
            return issue with
            {
                CanBeAuthorized = declared,
                DeclaredRetirement = declared,
                Table = match.Groups["table"].Value,
                Column = match.Groups["column"].Value,
            };
        }

        // Display only, separate from the shapes so that nothing about presentation can move a gate.
        if (TypeChangeDetail().Match(text) is { Success: true } type)
        {
            return issue with
            {
                Table = type.Groups["table"].Value,
                Column = type.Groups["column"].Value,
                CurrentType = type.Groups["from"].Value,
                NewType = type.Groups["to"].Value,
            };
        }

        return ObjectDropDetail().Match(text) is { Success: true } table ? issue with { Table = table.Groups["table"].Value } : issue;
    }

    public static GateResult Gate(IReadOnlyList<DataLossIssue> issues, bool allowed)
    {
        var unauthorizable = issues.Where(issue => !issue.CanBeAuthorized).ToList();
        if (unauthorizable.Count > 0)
        {
            return GateResult.Refuse("dataLoss",
                "Data loss can be allowed only for a new column type, a nullable column made NOT NULL and a declared column retirement. These do not qualify: " +
                $"{Describe(unauthorizable)}. A renamed column needs a refactor log, or it is dropped and created. A dropped table needs a once-only step. " +
                "A column retirement needs a pre-deployment declaration and a completion step. A NonUtf8TypeChange or NonUtf8CollationChange converts to a " +
                "collation that silently substitutes '?' for characters its code page cannot hold. An Unclassified text is one this library does not know.");
        }

        if (issues.Count is 0)
        {
            return GateResult.Pass("dataLoss");
        }

        return allowed
            ? GateResult.Pass("dataLoss", $"Allowed by the request: {Describe(issues)}.")
            : GateResult.Refuse("dataLoss", $"The plan can lose data: {Describe(issues)}. Allow data loss if every one is intended.");
    }

    private static string Describe(IEnumerable<DataLossIssue> issues) =>
        string.Join("; ", issues.Select(issue => $"`{issue.Classification}`: {issue.Text}"));

    [GeneratedRegex(@"^The column (?<name>(?<table>\[(?:[^\]]|\]\])+\]\.\[(?:[^\]]|\]\])+\])\.(?<column>\[(?:[^\]]|\]\])+\])) is being dropped, data loss could occur\.\z", RegexOptions.CultureInvariant)]
    private static partial Regex ColumnDropPattern();

    // A Unicode type stores UTF-16 whatever its collation, so no code page can fail to hold its characters.
    [GeneratedRegex(@"^The type for column .+ in table .+ is currently .+ but is being changed to(?!\s+(?:NCHAR|NVARCHAR|NTEXT)\b) .+COLLATE (?!\S*_UTF8\b)\S+", RegexOptions.CultureInvariant)]
    private static partial Regex NonUtf8TypeChangePattern();

    [GeneratedRegex(@"^The type for column .+ in table .+ is currently .+ but is being changed to .+", RegexOptions.CultureInvariant)]
    private static partial Regex TypeChangePattern();

    [GeneratedRegex(@"^The table .+ is being dropped, data loss could occur", RegexOptions.CultureInvariant)]
    private static partial Regex ObjectDropPattern();

    // The new type runs to the end of the sentence, not the first period: a schema-qualified type has its own.
    [GeneratedRegex(@"^The type for column (?<column>\[(?:[^\]]|\]\])+\]|\S+) in table (?<table>\[(?:[^\]]|\]\])+\]\.\[(?:[^\]]|\]\])+\]|\S+) is currently\s+(?<from>.+?)\s+but is being changed to\s+(?<to>.+?)\.(?:\s|$)", RegexOptions.CultureInvariant)]
    private static partial Regex TypeChangeDetail();

    [GeneratedRegex(@"^The table (?<table>\[(?:[^\]]|\]\])+\]\.\[(?:[^\]]|\]\])+\]|\S+) is being dropped", RegexOptions.CultureInvariant)]
    private static partial Regex ObjectDropDetail();
}
