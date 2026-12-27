// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Sql.Deployment;

/// <summary>Once-only steps, and the comment that declares a column's retirement.</summary>
public sealed record StepSettings
{
    /// <summary>The directory beside the SQL project that holds <c>pre/</c> and <c>post/</c>.</summary>
    public string Directory { get; init; } = "deploy-steps";

    /// <summary>Comment lines that open each step file, such as a copyright notice. Empty for none.</summary>
    public string FileHeader { get; init; } = "";

    /// <summary>The header comment of a step whose author wrote none. <c>{id}</c> and <c>{side}</c> are replaced.</summary>
    public string DefaultComment { get; init; } = "Once-only step {id} ({side}).";

    /// <summary>Comment lines that follow each step's header and state the rules for its body.</summary>
    public string Rules { get; init; } =
        """
        --
        -- The body must do nothing to an empty database. It and its journal row commit together, so a step
        -- without a row has not happened. The body must not return, or end the transaction that it runs in.
        -- Delete a step only when every database has journaled it, and add its id to retired.txt.
        """;

    /// <summary>Comment lines added to the rules of a step that runs before the schema changes.</summary>
    public string PreStepRules { get; init; } =
        """
        --
        -- This step runs before the schema changes, so on a new database no table exists yet. A batch that
        -- names a missing table fails. Test with object_id, and run the statement through sp_executesql.
        """;

    /// <summary>The comment above the hash in each generated step file.</summary>
    public string HashComment { get; init; } = "-- Generated, like the rest of this wrapper. Do not edit it by hand.";

    /// <summary>
    /// The start of the pre-deployment comment line that declares a column's retirement. A JSON object with the
    /// members <c>column</c> and <c>step</c> follows it.
    /// </summary>
    public string ColumnRetirementMarker { get; init; } = "-- column-retirement:";

    internal void Validate()
    {
        var directory = MsBuildProject.NormalizeRelativePath(Directory);
        SqlDeploymentSettings.Require(Directory.Length > 0 && !Path.IsPathRooted(directory) && !directory.Contains("..", StringComparison.Ordinal), $"the step directory '{Directory}' is not beneath the project.");
        SqlDeploymentSettings.Require(Rules.Length > 0, "the step rules are empty, and they mark where a step's header comment ends.");
        foreach (var (name, text) in ((string, string)[])[(nameof(FileHeader), FileHeader), (nameof(Rules), Rules), (nameof(PreStepRules), PreStepRules), (nameof(HashComment), HashComment)])
        {
            SqlDeploymentSettings.Require(
                text.Length is 0 || text.ReplaceLineEndings("\n").Split('\n').All(line => line.StartsWith("--", StringComparison.Ordinal)),
                $"every line of the steps' {name} must be a -- comment.");
        }

        SqlDeploymentSettings.Require(ColumnRetirementMarker.StartsWith("--", StringComparison.Ordinal) && ColumnRetirementMarker.Length > 4, "the column retirement marker must be a -- comment.");
    }
}
