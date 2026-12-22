// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.SqlServer.TransactSql.ScriptDom;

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
        var steps = StepIds(dacpac.PostDeployment);
        var columns = new HashSet<string>(StringComparer.Ordinal);
        var state = default(SqlCmdLineState);
        foreach (var line in dacpac.PreDeployment.TrimStart('\ufeff').Split('\n').Select(line => line.TrimEnd('\r')))
        {
            // Only a line that starts in code can be a comment line. Within a string or a block comment, the marker is text.
            var inCode = state.InCode;
            state = inCode && line.TrimStart() is [':', ..] ? state : state.After(line);
            if (!inCode || !line.StartsWith(marker, StringComparison.Ordinal))
            {
                continue;
            }

            var (column, step) = ParseDeclaration(line[marker.Length..]);
            if (column is null || step is null || !ColumnName().IsMatch(column) || !steps.TryGetValue(step, out var declaredAsVarChar128))
            {
                throw new SqlDeploymentException($"Invalid column retirement or missing post-deployment completion step: {line}");
            }

            if (!declaredAsVarChar128 || !OnceOnlySteps.IsValidId(step))
            {
                throw new SqlDeploymentException(
                    $"The completion step of the column retirement of {column} has an invalid identity: declare @step_id varchar(128) " +
                    $"as a yyyymmdd_snake_case_name in lowercase ASCII, at most {OnceOnlySteps.MaximumIdLength} characters. {line}");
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

    // A step's wrapper declares its identity as @step_id. Only a literal establishes it; an
    // expression cannot be read statically, so it fails closed. Each id maps to whether every
    // declaration of it is varchar(128), which keeps an identity from truncating or aliasing.
    internal static Dictionary<string, bool> StepIds(string script)
    {
        var visitor = new StepIdVisitor();
        foreach (var (_, fragment) in SqlCmdScript.Parse(script, "the post-deployment script"))
        {
            fragment.Accept(visitor);
        }

        return visitor.Ids;
    }

    [GeneratedRegex(@"^\[[A-Za-z_][A-Za-z0-9_]*\]\.\[[A-Za-z_][A-Za-z0-9_]*\]\.\[[A-Za-z_][A-Za-z0-9_]*\]\z", RegexOptions.CultureInvariant)]
    private static partial Regex ColumnName();

    private sealed class StepIdVisitor : TSqlFragmentVisitor
    {
        public Dictionary<string, bool> Ids { get; } = new(StringComparer.Ordinal);

        public override void Visit(DeclareVariableElement node)
        {
            if (!node.VariableName.Value.Equals("@step_id", StringComparison.OrdinalIgnoreCase))
            {
                return;
            }

            var id = node.Value is StringLiteral literal
                ? literal.Value
                : throw new SqlDeploymentException("A once-only step declares @step_id with something other than a literal, so its identity cannot be read.");
            var varChar128 = node.DataType is SqlDataTypeReference { SqlDataTypeOption: SqlDataTypeOption.VarChar, Parameters: [Literal { Value: "128" }] };
            Ids[id] = varChar128 && Ids.GetValueOrDefault(id, true);
        }
    }
}
