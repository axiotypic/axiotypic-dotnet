// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Diagnostics.CodeAnalysis;
using System.Globalization;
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

/// <summary>Each step id and the hash declared in its batch, plus the first early return in a step.</summary>
internal sealed record StepDeclarations(IReadOnlyDictionary<string, string?> Hashes, string? EarlyReturn);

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

    public static string Name(this StepSide side) => side switch
    {
        StepSide.Pre => "pre",
        StepSide.Post => "post",
        _ => throw new ArgumentOutOfRangeException(nameof(side), side, "A step must run before or after the schema changes."),
    };

    /// <summary>Whether an id has the form <see cref="IdRule"/> gives, so that the journal can hold it whole.</summary>
    public static bool IsValidId(string id) => id.Length <= MaximumIdLength && IdPattern().IsMatch(id);

    /// <summary>
    /// The steps a DACPAC carries, read from each wrapper's <c>@step_id</c> declaration, pre-deployment ones first.
    /// Each declaration must be a <c>varchar(128)</c> set to one literal that is a valid id. A shorter variable would
    /// cut an id short, and the step would then take another's journal row. No two steps may share an id.
    /// </summary>
    /// <exception cref="SqlDeploymentException">A declaration breaks those rules, or a script does not parse.</exception>
    public static IReadOnlyList<(string Id, StepSide Side)> InDacpac(Dacpac dacpac)
    {
        var steps = new List<(string Id, StepSide Side)>();
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var (side, script) in ((StepSide, StepDeclarations)[])[(StepSide.Pre, dacpac.PreSteps), (StepSide.Post, dacpac.PostSteps)])
        {
            foreach (var id in script.Hashes.Keys.Order(StringComparer.Ordinal))
            {
                if (!seen.Add(id))
                {
                    throw DuplicateId(dacpac.FileName, id);
                }

                steps.Add((id, side));
            }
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
            dacpac.PreSteps.EarlyReturn ?? dacpac.PostSteps.EarlyReturn;
    }

    /// <summary>
    /// Reads one script, keeping each hash and return with its own batch. An id must be unique across all batches.
    /// </summary>
    /// <exception cref="SqlDeploymentException">A declaration is invalid or the script does not parse.</exception>
    public static StepDeclarations Analyze(string script, string description)
    {
        var hashes = new Dictionary<string, string?>(StringComparer.Ordinal);
        string? earlyReturn = null;
        foreach (var (startLine, fragment) in SqlCmdScript.Parse(script, description))
        {
            var step = new StepVisitor(description, startLine);
            fragment.Accept(step);
            if (step.Id is not { } id)
            {
                continue;
            }

            if (step.HashCount > 1)
            {
                throw new SqlDeploymentException($"The batch for step '{id}' in {description} declares @step_hash more than once.");
            }

            if (!hashes.TryAdd(id, step.Hash))
            {
                throw DuplicateId(description, id);
            }

            if (step.ReturnLine is { } line)
            {
                earlyReturn ??= $"line {line} of {description} returns from the step {id}. A return leaves the step's transaction open, " +
                    "so the step and everything after it is rolled back without an error when the publish disconnects. Put what must not run in an if block.";
            }
        }

        return new StepDeclarations(hashes, earlyReturn);
    }

    /// <summary>The pre-deployment steps a DACPAC carries, each with the hash that its wrapper would journal.</summary>
    /// <exception cref="SqlDeploymentException">A step declares no hash, or breaks the rules of <see cref="InDacpac"/>.</exception>
    public static IReadOnlyList<(string Id, string Hash)> PreStepHashes(Dacpac dacpac) =>
        [
            .. dacpac.PreSteps.Hashes.OrderBy(step => step.Key, StringComparer.Ordinal).Select(step => (step.Key, step.Value ?? throw new SqlDeploymentException(
                $"Step {step.Key} of {dacpac.FileName} declares no @step_hash of 64 hexadecimal digits, so it could not be recorded. Generate its file again."))),
        ];

    /// <summary>
    /// The SHA-256, in lower-case hex, of a step's indented body with LF line endings.
    /// </summary>
    public static string BodyHash(string body) => Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(body)));

    private static SqlDeploymentException DuplicateId(string entry, string id) =>
        new($"{entry} declares the step id '{id}' more than once. The first step would take the journal row and prevent the other from running.");

    /// <summary>The steps in a step directory.</summary>
    public static IReadOnlyList<ProjectStep> Read(string stepDirectory, CancellationToken cancellationToken)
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
                cancellationToken.ThrowIfCancellationRequested();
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

    private sealed class StepVisitor(string entry, int startLine) : TSqlFragmentVisitor
    {
        public string? Id { get; private set; }

        public int HashCount { get; private set; }

        /// <summary>The declared <c>@step_hash</c> when it is a SHA-256.</summary>
        public string? Hash { get; private set; }

        public int? ReturnLine { get; private set; }

        public override void Visit(ReturnStatement node) => ReturnLine ??= startLine + node.StartLine - 1;

        public override void Visit(DeclareVariableElement node)
        {
            if (node.VariableName.Value.Equals("@step_hash", StringComparison.OrdinalIgnoreCase))
            {
                HashCount++;
                // A skipped step records the literal. A running step records the variable, which may truncate it.
                Hash = node.Value is StringLiteral { Value: { Length: 64 } hash } && hash.All(char.IsAsciiHexDigit) && HoldsHash(node.DataType)
                    ? hash
                    : null;
                return;
            }

            if (!node.VariableName.Value.Equals("@step_id", StringComparison.OrdinalIgnoreCase))
            {
                return;
            }

            var line = startLine + node.StartLine - 1;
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

            if (Id is not null)
            {
                throw Id == literal.Value ? DuplicateId(entry, Id)
                    : new SqlDeploymentException($"Line {line} of {entry} declares a second @step_id. Each step needs its own batch.");
            }

            Id = literal.Value;
        }

        private static bool HoldsHash(DataTypeReference type) =>
            type is SqlDataTypeReference
            {
                SqlDataTypeOption: SqlDataTypeOption.Char or SqlDataTypeOption.VarChar or SqlDataTypeOption.NChar or SqlDataTypeOption.NVarChar,
                Parameters: var parameters,
            } && (parameters is [MaxLiteral] || (parameters is [IntegerLiteral length]
                && int.TryParse(length.Value, NumberStyles.None, CultureInfo.InvariantCulture, out var size) && size >= 64));
    }
}
