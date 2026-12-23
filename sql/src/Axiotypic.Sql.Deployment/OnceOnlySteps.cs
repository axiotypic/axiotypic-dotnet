// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Diagnostics.CodeAnalysis;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;
using Microsoft.SqlServer.TransactSql.ScriptDom;

namespace Axiotypic.Sql.Deployment;

/// <summary>When a once-only step runs.</summary>
[JsonConverter(typeof(JsonStringEnumConverter<StepSide>))]
public enum StepSide
{
    /// <summary>Before the schema changes, in the pre-deployment script.</summary>
    [JsonStringEnumMemberName("pre")]
    Pre,

    /// <summary>After the schema changes, in the post-deployment script.</summary>
    [JsonStringEnumMemberName("post")]
    Post,
}

/// <summary>A once-only step's file beside a SQL project, with its two fixtures.</summary>
internal sealed record ProjectStep(string Id, StepSide Side, string Path, string? SeedPath, string? AssertPath);

/// <summary>
/// Once-only steps: data changes that run once in each database. Each is a file in the project's step directory,
/// <c>&lt;side&gt;/&lt;id&gt;.sql</c>, that a deployment script includes. Its generated wrapper runs the body and
/// adds a journal row in one transaction. Beside it, <c>&lt;id&gt;.seed.sql</c> gives the step something to change
/// and <c>&lt;id&gt;.assert.sql</c> throws unless it changed. Only the upgrade check runs those two.
/// </summary>
internal static partial class OnceOnlySteps
{
    /// <summary>The width of the step journal's <c>step_id</c> column and of each wrapper's <c>@step_id</c>.</summary>
    public const int MaximumIdLength = 128;

    public const string IdRule = "a lower-case yyyymmdd_snake_case_name of at most 128 characters";
    public const string BodyBegin = "-- step-body-begin";
    public const string BodyEnd = "-- step-body-end";

    // What a step's wrapper writes. The journal gives the time and the login itself.
    private static readonly string[] s_writtenColumns = ["step_id", "side", "dacpac_version", "script_hash"];

    private const string SeedSuffix = ".seed.sql";
    private const string AssertSuffix = ".assert.sql";

    public static string Name(this StepSide side) => side is StepSide.Pre ? "pre" : "post";

    /// <summary>Whether an id has the form <see cref="IdRule"/> gives, so that the journal can hold it whole.</summary>
    public static bool IsValidId(string id) => id.Length <= MaximumIdLength && IdPattern().IsMatch(id);

    /// <summary>
    /// The steps a DACPAC carries, read from each wrapper's <c>@step_id</c> declaration, pre-deployment ones first.
    /// Each declaration must be a <c>varchar(128)</c> set to one literal that is a valid id. A shorter variable would
    /// cut an id short, and the step would then take another's journal row.
    /// </summary>
    /// <exception cref="SqlDeploymentException">A declaration breaks those rules, or a script does not parse.</exception>
    public static IReadOnlyList<(string Id, StepSide Side)> InDacpac(Dacpac dacpac)
    {
        var steps = new List<(string Id, StepSide Side)>();
        foreach (var (side, script, entry) in ((StepSide, string, string)[])[(StepSide.Pre, dacpac.PreDeployment, "predeploy.sql"), (StepSide.Post, dacpac.PostDeployment, "postdeploy.sql")])
        {
            var visitor = new StepIdVisitor(entry);
            foreach (var (startLine, fragment) in SqlCmdScript.Parse(script, $"{dacpac.FileName}'s {entry}"))
            {
                visitor.StartLine = startLine;
                fragment.Accept(visitor);
            }

            steps.AddRange(visitor.Ids.Order(StringComparer.Ordinal).Where(id => !steps.Any(step => step.Id == id)).Select(id => (id, side)));
        }

        return steps;
    }

    /// <summary>
    /// Why the steps that a DACPAC carries could not each run once and be recorded, or <see langword="null"/>. It is asked
    /// before a publish, because the schema has changed by the time a post-deployment step fails.
    /// </summary>
    /// <exception cref="SqlDeploymentException">A step breaks the rules of <see cref="InDacpac"/>.</exception>
    public static string? Problem(Dacpac dacpac, JournalSettings journal)
    {
        var steps = InDacpac(dacpac);
        if (steps.Count is 0)
        {
            return null;
        }

        var recorded = $"the once-only step(s) {string.Join(", ", steps.Select(step => step.Id))}";
        return JournalTable.Problem(dacpac, journal.Steps, s_writtenColumns, ["applied_at", "applied_by"], recorded) ??
            new[] { (dacpac.PreDeployment, "predeploy.sql"), (dacpac.PostDeployment, "postdeploy.sql") }
                .Select(part => EarlyReturn(part.Item1, $"{dacpac.FileName}'s {part.Item2}"))
                .FirstOrDefault(problem => problem is { });
    }

    /// <summary>
    /// Where a step's batch returns before its end, and why that is wrong, or <see langword="null"/>. A return in a batch
    /// that is no step's is left alone.
    /// </summary>
    /// <exception cref="SqlDeploymentException">The script does not parse.</exception>
    public static string? EarlyReturn(string script, string description)
    {
        foreach (var (startLine, fragment) in SqlCmdScript.Parse(script, description))
        {
            // A wrapper is one batch.
            var step = new StepIdVisitor(description) { StartLine = startLine };
            fragment.Accept(step);
            var returns = new ReturnVisitor();
            fragment.Accept(returns);
            if (step.Ids.Count > 0 && returns.Line is { } line)
            {
                return $"line {startLine + line - 1} of {description} returns from the step {string.Join(", ", step.Ids)}. A return leaves the step's transaction open, " +
                    "so the step and everything after it is rolled back without an error when the publish disconnects. Put what must not run in an if block.";
            }
        }

        return null;
    }

    /// <summary>The pre-deployment steps a DACPAC carries, each with the hash that its wrapper would journal.</summary>
    /// <exception cref="SqlDeploymentException">A step declares no hash, or breaks the rules of <see cref="InDacpac"/>.</exception>
    public static IReadOnlyList<(string Id, string Hash)> PreStepHashes(Dacpac dacpac)
    {
        var hashes = new Dictionary<string, string?>(StringComparer.Ordinal);
        foreach (var (startLine, fragment) in SqlCmdScript.Parse(dacpac.PreDeployment, $"{dacpac.FileName}'s predeploy.sql"))
        {
            // A wrapper is one batch.
            var visitor = new StepIdVisitor("predeploy.sql") { StartLine = startLine };
            fragment.Accept(visitor);
            foreach (var id in visitor.Ids)
            {
                hashes[id] = visitor.Hash ?? hashes.GetValueOrDefault(id);
            }
        }

        return
        [
            .. hashes.OrderBy(step => step.Key, StringComparer.Ordinal).Select(step => (step.Key, step.Value ?? throw new SqlDeploymentException(
                $"Step {step.Key} of {dacpac.FileName} declares no @step_hash of 64 hexadecimal digits, so it could not be recorded. Generate its file again."))),
        ];
    }

    /// <summary>The ids a step file declares, under the same rules as <see cref="InDacpac"/>.</summary>
    /// <exception cref="SqlDeploymentException">A declaration breaks the rules, or the file does not parse.</exception>
    public static IReadOnlySet<string> DeclaredIds(string script, string description)
    {
        var visitor = new StepIdVisitor(description);
        foreach (var (startLine, fragment) in SqlCmdScript.Parse(script, description))
        {
            visitor.StartLine = startLine;
            fragment.Accept(visitor);
        }

        return visitor.Ids;
    }

    /// <summary>
    /// The SHA-256, in lower-case hex, of the text between a step's body markers, with LF line endings. Its journal
    /// row records it.
    /// </summary>
    public static string BodyHash(string stepText, string description)
    {
        var text = stepText.Replace("\r\n", "\n", StringComparison.Ordinal);
        var begin = text.IndexOf(BodyBegin, StringComparison.Ordinal);
        var end = text.IndexOf(BodyEnd, StringComparison.Ordinal);
        if (begin < 0 || end < 0 || end <= begin)
        {
            throw new SqlDeploymentException($"{description} has no '{BodyBegin}' … '{BodyEnd}' markers to hash between.");
        }

        var bodyStart = begin + text.AsSpan(begin).IndexOf('\n') + 1;
        return Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(text[bodyStart..end])));
    }

    /// <summary>The steps in a step directory.</summary>
    public static IReadOnlyList<ProjectStep> Read(string stepDirectory)
    {
        var steps = new List<ProjectStep>();
        foreach (var side in (StepSide[])[StepSide.Pre, StepSide.Post])
        {
            var directory = Path.Combine(stepDirectory, side.Name());
            if (!Directory.Exists(directory))
            {
                continue;
            }

            foreach (var file in Directory.EnumerateFiles(directory, "*.sql").Order(StringComparer.Ordinal))
            {
                var name = Path.GetFileName(file);
                if (name.EndsWith(SeedSuffix, StringComparison.OrdinalIgnoreCase) || name.EndsWith(AssertSuffix, StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                var id = Path.GetFileNameWithoutExtension(name);
                var seed = Path.Combine(directory, id + SeedSuffix);
                var assert = Path.Combine(directory, id + AssertSuffix);
                steps.Add(new ProjectStep(id, side, file, File.Exists(seed) ? seed : null, File.Exists(assert) ? assert : null));
            }
        }

        return steps;
    }

    /// <summary>Runs a fixture batch by batch, split on <c>GO</c> lines. An error, such as an assert's <c>throw</c>, propagates.</summary>
    [SuppressMessage("Security", "CA2100:Review SQL queries for security vulnerabilities",
        Justification = "The caller supplies the fixture for the upgrade check to run as written.")]
    public static async Task RunFixtureAsync(SqlServerTarget target, string path, CancellationToken cancellationToken)
    {
        var connection = await target.OpenConnectionAsync(cancellationToken).ConfigureAwait(false);
        await using (connection.ConfigureAwait(false))
        {
            var script = await File.ReadAllTextAsync(path, cancellationToken).ConfigureAwait(false);
            foreach (var batch in SqlCmdScript.Batches(script, Path.GetFileName(path)))
            {
                using var command = connection.CreateCommand();
                command.CommandTimeout = 300;
                command.CommandText = batch;
                _ = await command.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
            }
        }
    }

    [GeneratedRegex(@"\A[0-9]{8}_[a-z0-9_]+\z", RegexOptions.CultureInvariant)]
    private static partial Regex IdPattern();

    private sealed class ReturnVisitor : TSqlFragmentVisitor
    {
        /// <summary>The first line of the batch with a <c>return</c>.</summary>
        public int? Line { get; private set; }

        public override void Visit(ReturnStatement node) => Line ??= node.StartLine;
    }

    private sealed class StepIdVisitor(string entry) : TSqlFragmentVisitor
    {
        public HashSet<string> Ids { get; } = new(StringComparer.Ordinal);

        /// <summary>The last <c>@step_hash</c> declared, when it is a SHA-256.</summary>
        public string? Hash { get; private set; }

        public int StartLine { get; set; }

        public override void Visit(DeclareVariableElement node)
        {
            if (node.VariableName.Value.Equals("@step_hash", StringComparison.OrdinalIgnoreCase))
            {
                Hash = node.Value is StringLiteral { Value: { Length: 64 } hash } && hash.All(char.IsAsciiHexDigit) ? hash : null;
                return;
            }

            if (!node.VariableName.Value.Equals("@step_id", StringComparison.OrdinalIgnoreCase))
            {
                return;
            }

            var line = StartLine + node.StartLine - 1;
            if (node.DataType is not SqlDataTypeReference { SqlDataTypeOption: SqlDataTypeOption.VarChar, Parameters: [Literal { Value: "128" }] })
            {
                throw new SqlDeploymentException(
                    $"Line {line} of {entry} declares @step_id as something other than varchar(128), so an id could be cut short and take another step's journal row.");
            }

            if (node.Value is not StringLiteral literal)
            {
                throw new SqlDeploymentException($"Line {line} of {entry} initializes @step_id with something other than one literal, so its id cannot be read.");
            }

            if (!IsValidId(literal.Value))
            {
                throw new SqlDeploymentException(
                    $"Line {line} of {entry} declares the step id '{literal.Value}', which is not {IdRule}.");
            }

            _ = Ids.Add(literal.Value);
        }
    }
}
