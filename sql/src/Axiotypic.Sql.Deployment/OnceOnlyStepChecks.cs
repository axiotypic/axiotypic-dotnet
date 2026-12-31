// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Text;
using System.Text.RegularExpressions;

namespace Axiotypic.Sql.Deployment;

/// <summary>
/// The check of a project's once-only steps. Each rule is against a mistake that a publish would not report:
/// <list type="bullet">
/// <item>An id that differs from the file's name is journaled under a name that no file has.</item>
/// <item>A changed wrapper may have lost its guard, its transaction or its hash. A body that returns leaves the transaction open.</item>
/// <item>A pre step that names the step journal directly does not compile on the publish that creates the journal.</item>
/// <item>A repeated id gives two steps one journal row. A retired id that is used again never runs where the old one did.</item>
/// <item>The build compiles a step that is not a <c>None</c> item. A step that no deployed script includes never runs.</item>
/// <item>A post step that is included before other data runs without that data.</item>
/// <item>Nothing tests a step without both fixtures, and a fixture in a deployment script runs in every database.</item>
/// </list>
/// </summary>
internal static partial class OnceOnlyStepChecks
{
    public static void Run(SqlDeploymentSettings settings, StepWrapper wrapper, string projectFile, List<SqlProjectProblem> problems, CancellationToken cancellationToken)
    {
        var projectDirectory = Path.GetDirectoryName(projectFile)!;
        var stepDirectory = MsBuildProject.NormalizeRelativePath(settings.Steps.Directory).TrimEnd('/');
        var directory = Path.Combine(projectDirectory, stepDirectory);
        // A project that is not well-formed is the refactor log check's to report.
        if (!Directory.Exists(directory) || MsBuildProject.ReadItems(projectFile, "None") is not { } none)
        {
            return;
        }

        var scripts = new Dictionary<StepSide, DeploymentScript>
        {
            [StepSide.Pre] = DeploymentScript.Read(projectFile, "PreDeploy", cancellationToken),
            [StepSide.Post] = DeploymentScript.Read(projectFile, "PostDeploy", cancellationToken),
        };
        var retiredPath = Path.Combine(directory, "retired.txt");
        var retired = File.Exists(retiredPath)
            ? File.ReadAllLines(retiredPath).Select(line => line.Trim()).Where(line => line.Length > 0 && line[0] != '#').ToList()
            : [];
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var step in OnceOnlySteps.Read(directory, cancellationToken))
        {
            cancellationToken.ThrowIfCancellationRequested();
            var side = $"{stepDirectory}/{step.Side.Name()}";
            var relative = $"{side}/{step.Id}.sql";
            void Add(string message) => problems.Add(new SqlProjectProblem(relative, message));
            if (!seen.Add(step.Id))
            {
                Add("the id appears more than once in this project.");
            }

            if (retired.Contains(step.Id, StringComparer.Ordinal))
            {
                Add("the id is in retired.txt but the file still exists. A retired id is never used again.");
            }

            CheckText(settings, wrapper, step, relative, Add);
            CheckWiring(none, scripts, stepDirectory, step, relative, Add);
            foreach (var (name, fixture) in ((string, string?)[])[($"{step.Id}.seed.sql", step.SeedPath), ($"{step.Id}.assert.sql", step.AssertPath)])
            {
                if (fixture is null)
                {
                    Add($"the step has no {name} beside it. The upgrade check needs both fixtures to show that the step does anything.");
                    continue;
                }

                if (!none.Contains($"{side}/{name}", StringComparer.OrdinalIgnoreCase))
                {
                    Add($"the fixture {side}/{name} is not a <None> item in the project, so the build compiles it into the model.");
                }

                if (scripts.Values.Any(script => script.Includes.ContainsKey($"{side}/{name}")))
                {
                    Add($"a deployment script includes the fixture {side}/{name}. Fixtures run only in the upgrade check.");
                }
            }
        }

        foreach (var id in retired.Where(id => !OnceOnlySteps.IsValidId(id)))
        {
            problems.Add(new SqlProjectProblem($"{stepDirectory}/retired.txt", $"'{id}' is not {OnceOnlySteps.IdRule}."));
        }
    }

    private static void CheckText(SqlDeploymentSettings settings, StepWrapper wrapper, ProjectStep step, string relative, Action<string> add)
    {
        var text = File.ReadAllText(step.Path);
        var validId = OnceOnlySteps.IsValidId(step.Id);
        if (!validId)
        {
            add($"the file name is not {OnceOnlySteps.IdRule}.");
        }

        try
        {
            if (OnceOnlySteps.Analyze(text, relative).EarlyReturn is { } problem)
            {
                add(problem);
            }
        }
        catch (SqlDeploymentException exception)
        {
            add(exception.Message);
        }

        if (!text.Contains($"declare @step_id varchar(128) = '{step.Id}';", StringComparison.OrdinalIgnoreCase))
        {
            add($"the step does not declare @step_id = '{step.Id}'. The id must match the file name.");
        }

        // A legitimate mention of the journal in a pre step is inside a string literal.
        if (step.Side is StepSide.Pre && JournalReference(settings.Journal).IsMatch(SqlCmdScript.StripCommentsAndStrings(text)))
        {
            add($"a pre step must reach {settings.Journal.Steps} only through sp_executesql. The table does not exist on the publish that creates it, " +
                "and a batch that names a missing table fails to compile.");
        }

        if (!validId)
        {
            return;
        }

        string generated;
        try
        {
            var (comment, body) = wrapper.ReadAuthored(text);
            generated = wrapper.Generate(step.Id, step.Side, body, comment);
        }
        catch (SqlDeploymentException exception)
        {
            add($"the wrapper is not the generated one: {exception.Message}");
            return;
        }

        if (text.Replace("\r\n", "\n", StringComparison.Ordinal) != generated)
        {
            add("the wrapper is not what is generated for this step's comment and body. Generate the file again, or move the change into the body.");
        }
    }

    private static void CheckWiring(
        IReadOnlyList<string> none, Dictionary<StepSide, DeploymentScript> scripts, string stepDirectory, ProjectStep step, string relative, Action<string> add)
    {
        if (!none.Contains(relative, StringComparer.OrdinalIgnoreCase))
        {
            add("the file is not a <None> item in the project, so the build compiles it into the model.");
        }

        var script = scripts[step.Side];
        var other = scripts[step.Side is StepSide.Pre ? StepSide.Post : StepSide.Pre];
        if (other.Includes.ContainsKey(relative))
        {
            add($"{other.Name} includes this {step.Side.Name()} step on the wrong side of the schema change.");
            return;
        }

        if (script.Name is null)
        {
            add($"the project has no <{script.Item}> item, so the step never runs.");
            return;
        }

        if (!script.Includes.TryGetValue(relative, out var count))
        {
            add($"{script.Name} does not include the step with :r, so it never runs.");
        }
        else if (count > 1)
        {
            add($"{script.Name} includes the step more than once. Include it exactly once.");
        }
        else if (step.Side is StepSide.Post &&
            script.Runs.SkipWhile(run => !run.IsIn(relative))
                .FirstOrDefault(run => !run.IsBeneath($"{stepDirectory}/") && !run.IsPartOf($"{stepDirectory}/{StepSide.Post.Name()}/")) is { File: var later })
        {
            add($"{script.Name} runs statements of '{later}' after this step. Post steps go last, so that they run over the data every other script writes. " +
                $"A statement that has to follow a step, such as one that cannot run in its transaction, goes in a file of its own in {stepDirectory}.");
        }
    }

    private static Regex JournalReference(JournalSettings journal) =>
        new($@"(?<!\w)\[?{journal.Schema}\]?\s*\.\s*\[?{journal.StepTable}\]?(?!\w)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    [GeneratedRegex(@"^\s*:r\s+(?:""(?<path>[^""]+)""|(?<path>\S+))", RegexOptions.CultureInvariant)]
    private static partial Regex IncludeLine();

    [GeneratedRegex(@"^\s*go(?![^\s/-])\s*\d*", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex GoLine();

    // The script a side's steps are included from. Includes has every file that the build puts in it, and Runs has the
    // file of each run of statements, in the order that they execute. A script that includes another has a run on either
    // side of it. Paths are relative to the project, and each run keeps those of the files that are open around it.
    private sealed record DeploymentScript(string Item, string? Name)
    {
        public Dictionary<string, int> Includes { get; } = new(StringComparer.OrdinalIgnoreCase);

        public List<Run> Runs { get; } = [];

        public static DeploymentScript Read(string projectFile, string item, CancellationToken cancellationToken)
        {
            var directory = Path.GetDirectoryName(projectFile)!;
            if (MsBuildProject.ReadItems(projectFile, item) is not [var name, ..])
            {
                return new DeploymentScript(item, null);
            }

            var script = new DeploymentScript(item, name);
            script.Follow(directory, Path.GetFullPath(name, directory), [], cancellationToken);
            return script;
        }

        /// <summary>Statements of <paramref name="File"/>, which <paramref name="Within"/> include, outermost first.</summary>
        public sealed record Run(string File, IReadOnlyList<string> Within)
        {
            public bool IsIn(string file) => Within.Append(File).Contains(file, StringComparer.OrdinalIgnoreCase);

            public bool IsBeneath(string directory) => File.StartsWith(directory, StringComparison.OrdinalIgnoreCase);

            /// <summary>Whether a file beneath the directory includes these statements, and so runs them as its own.</summary>
            public bool IsPartOf(string directory) => Within.Any(file => file.StartsWith(directory, StringComparison.OrdinalIgnoreCase));
        }

        // Adds what a script runs and includes. The build reads :r only where a line starts in code, and takes its path
        // from the including file.
        private void Follow(string directory, string path, IReadOnlyList<string> within, CancellationToken cancellationToken)
        {
            var relative = Path.GetRelativePath(directory, path).Replace('\\', '/');
            // The build refuses a file that includes itself, and one that is not there.
            if (!File.Exists(path) || within.Contains(relative, StringComparer.OrdinalIgnoreCase))
            {
                Runs.Add(new Run(relative, within));
                return;
            }

            var state = default(SqlCmdLineState);
            var own = new StringBuilder();
            foreach (var line in File.ReadLines(path))
            {
                cancellationToken.ThrowIfCancellationRequested();
                if (state.InCode && IncludeLine().Match(line) is { Success: true } include)
                {
                    var included = Path.GetFullPath(MsBuildProject.NormalizeRelativePath(include.Groups["path"].Value), Path.GetDirectoryName(path)!);
                    EndRun();
                    var file = Path.GetRelativePath(directory, included).Replace('\\', '/');
                    Includes[file] = Includes.GetValueOrDefault(file) + 1;
                    Follow(directory, included, [.. within, relative], cancellationToken);
                }
                else if (!state.InCode || line.TrimStart() is not [':', ..])
                {
                    _ = own.Append(state.InCode ? GoLine().Replace(line, "") : line).Append('\n');
                    state = state.After(line);
                }
            }

            EndRun();

            void EndRun()
            {
                if (!string.IsNullOrWhiteSpace(SqlCmdScript.StripCommentsAndStrings(own.ToString())))
                {
                    Runs.Add(new Run(relative, within));
                }

                _ = own.Clear();
            }
        }
    }
}
