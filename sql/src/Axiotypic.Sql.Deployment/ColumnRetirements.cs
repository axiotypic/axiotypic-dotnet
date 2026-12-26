// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Text.Json;
using System.Text.RegularExpressions;

namespace Axiotypic.Sql.Deployment;

/// <summary>
/// The column retirements a DACPAC declares. Each is a pre-deployment comment line: the settings' marker, then
/// <c>{"column":"[schema].[table].[column]","step":"&lt;id&gt;"}</c>. The step must be a once-only step in the
/// post-deployment script. A declaration permits dropping that column's values and no more. It does not show that
/// nothing reads the column.
/// </summary>
internal static partial class ColumnRetirements
{
    public static IReadOnlySet<string> Read(Dacpac dacpac, string marker)
    {
        var steps = OnceOnlySteps.DeclaredIds(dacpac.PostDeployment, "the post-deployment script");
        var columns = new HashSet<string>(StringComparer.Ordinal);
        var state = default(SqlCmdLineState);
        using var reader = new StringReader(dacpac.PreDeployment.TrimStart('\ufeff'));
        while (reader.ReadLine() is { } line)
        {
            // Only a line that starts in code can be a comment line. Within a string or a block comment, the marker is text.
            var inCode = state.InCode;
            state = inCode && line.TrimStart() is [':', ..] ? state : state.After(line);
            if (!inCode || !line.StartsWith(marker, StringComparison.Ordinal))
            {
                continue;
            }

            var (column, step) = ParseDeclaration(line[marker.Length..]);
            if (column is null || step is null || !ColumnName().IsMatch(column) || !steps.Contains(step))
            {
                throw new SqlDeploymentException($"Invalid column retirement or missing post-deployment completion step: {line}");
            }

            if (!columns.Add(column))
            {
                throw new SqlDeploymentException($"Duplicate column retirement: {column}");
            }
        }

        return columns;
    }

    private static (string? Column, string? Step) ParseDeclaration(string json)
    {
        try
        {
            using var document = JsonDocument.Parse(json);
            var properties = document.RootElement.ValueKind is JsonValueKind.Object ? document.RootElement.EnumerateObject().ToList() : [];
            return properties.Count is 2 &&
                document.RootElement.TryGetProperty("column", out var column) && column.ValueKind is JsonValueKind.String &&
                document.RootElement.TryGetProperty("step", out var step) && step.ValueKind is JsonValueKind.String
                ? (column.GetString(), step.GetString())
                : (null, null);
        }
        catch (JsonException)
        {
            return (null, null);
        }
    }

    [GeneratedRegex(@"^\[(?:[^\]]|\]\])+\]\.\[(?:[^\]]|\]\])+\]\.\[(?:[^\]]|\]\])+\]\z", RegexOptions.CultureInvariant)]
    private static partial Regex ColumnName();
}
