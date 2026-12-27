// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Diagnostics.CodeAnalysis;
using System.Text.RegularExpressions;
using Microsoft.Data.SqlClient;

namespace Axiotypic.Sql.Deployment;

/// <summary>
/// One upgrade check. The stages for a database that an earlier release carried are:
/// <list type="number">
/// <item><c>read</c>: both DACPACs.</item>
/// <item><c>previous</c>: the previous DACPAC, published to an empty database.</item>
/// <item><c>report</c>: the gates over the new DACPAC, with every allowance given. They refuse only what nothing can
/// allow, and the verdict names what needs an allowance.</item>
/// <item><c>seed</c>: a row in each table the publish changes, then each new step's <c>.seed.sql</c>.</item>
/// <item><c>publish</c>: the new DACPAC over the previous one.</item>
/// <item><c>steps</c>: each step journaled once, and each new step's <c>.assert.sql</c>.</item>
/// <item><c>convergence</c>: a report under the report profile, which must be empty.</item>
/// <item><c>repeat</c>: the new DACPAC again, which must change neither the step journal nor the data.</item>
/// </list>
/// A new database has <c>read</c>, <c>install</c>, <c>steps</c>, <c>convergence</c> and <c>repeat</c>. The check stops
/// at the first stage that refuses or fails.
/// </summary>
internal sealed partial class UpgradeCheck(
    SqlDeploymentSettings settings,
    SqlPackage sqlPackage,
    TextWriter log,
    UpgradeCheckRequest request,
    SqlServerTarget database,
    string output,
    PublishProfile publishProfile,
    PublishProfile reportProfile,
    string scratch)
{
    private const string PreviousLogFile = "previous.log";
    private const string InstallLogFile = "install.log";
    private const string PublishLogFile = "publish.log";
    private const string ConvergenceReportFile = "convergence-report.xml";
    private const string RepeatLogFile = "repeat.log";

    /// <summary>What a check writes, beside its verdict.</summary>
    public static readonly IReadOnlyList<string> OutputFiles =
        [PreviousLogFile, InstallLogFile, PublishLogFile, ConvergenceReportFile, RepeatLogFile, DeploymentGates.ScriptFile, DeploymentGates.ReportFile];

    // How many times the previous release may be installed again, each time without the seeded row that broke a new
    // constraint.
    private const int MaximumWithheld = 3;

    private readonly SqlServerTarget _master = database.OnDatabase("master");
    private readonly ThrowawayDatabase _throwaway = new(settings.UpgradeCheck, sqlPackage, log, database.OnDatabase("master"), database);
    private readonly List<UpgradeStage> _stages = [];
    private readonly List<SeededTable> _seed = [];
    private readonly List<CheckedStep> _steps = [];
    private readonly List<string> _notes = [];
    private readonly Dictionary<string, string> _artifacts = new(StringComparer.Ordinal);
    // Each table left empty because its seeded row broke a new constraint, with the constraint.
    private readonly Dictionary<string, string> _withheld = new(StringComparer.Ordinal);
    private int _reinstalls;
    private IReadOnlySet<string> _inserted = new HashSet<string>();
    private IReadOnlySet<(string Table, string Column)> _madeRequired = new HashSet<(string, string)>();
    private IReadOnlyList<GateResult> _gates = [];
    private ReportSection? _report;
    private Dacpac? _candidate;
    private Dacpac? _previous;
    private IReadOnlyDictionary<string, string>? _previousNames;
    private IReadOnlyList<ProjectStep> _candidateSteps = [];
    private StepPlan? _plan;
    // The step journal as the publish finds it.
    private StepJournal _journal = new(false, new Dictionary<string, IReadOnlyDictionary<string, string?>>());
    private DatabaseLock? _lock;
    private DatabaseIdentity? _identity;
    private string _current = "read";

    public async Task<DeploymentVerdict> RunAsync(DeploymentVerdict verdict, Func<Exception, Task<string>> describe, CancellationToken cancellationToken)
    {
        var outcome = DeploymentOutcome.Permitted;
        string? failure = null;
        try
        {
            if (database.Database.Length >= ThrowawayDatabase.MaximumNameLength)
            {
                throw new SqlDeploymentException($"'{database.Database}' is too long for a database name. Use a shorter id or suffix.");
            }

            await StageAsync("read", () => ReadAsync(cancellationToken)).ConfigureAwait(false);
            await EnableContainedAuthenticationAsync(cancellationToken).ConfigureAwait(false);
            if (_previous is null)
            {
                await CheckNewAsync(cancellationToken).ConfigureAwait(false);
            }
            else
            {
                await CheckUpgradeAsync(cancellationToken).ConfigureAwait(false);
            }

            await VerifyIdentityAsync(cancellationToken).ConfigureAwait(false);
        }
        catch (Refusal refusal)
        {
            // A database that something else dropped also fails the stage, but says nothing about the change.
            failure = await RecreatedSinceAsync(cancellationToken).ConfigureAwait(false);
            outcome = failure is null ? DeploymentOutcome.Refused : DeploymentOutcome.Failed;
            _stages.Add(new UpgradeStage(_current, outcome, failure ?? database.Redact(refusal.Message)));
        }
        catch (Exception exception) when (!cancellationToken.IsCancellationRequested)
        {
            failure = await RecreatedSinceAsync(cancellationToken).ConfigureAwait(false) ?? await describe(exception).ConfigureAwait(false);
            outcome = DeploymentOutcome.Failed;
            _stages.Add(new UpgradeStage(_current, outcome, failure));
        }
        finally
        {
            if (_lock is { })
            {
                await _lock.DisposeAsync().ConfigureAwait(false);
            }
        }

        return verdict with
        {
            Outcome = outcome,
            Gates = _gates,
            Failure = failure,
            Artifacts = _artifacts.Where(artifact => File.Exists(Path.Combine(output, artifact.Value))).ToDictionary(StringComparer.Ordinal),
            Report = _report,
            UpgradeCheck = new UpgradeCheckSection
            {
                Variant = request.PreviousDacpacPath is null ? UpgradeVariant.New : UpgradeVariant.Upgrade,
                Previous = _previous?.Summary,
                Candidate = _candidate?.Summary,
                Stages = _stages,
                Seed = _seed,
                Steps = _steps,
                Notes =
                [
                    .. _seed.Where(table => table.Outcome is SeedOutcome.Unseeded)
                        .Select(table => $"{table.Table} could not be given a row, so the publish ran over it empty: {table.Message}"),
                    .. _notes,
                ],
            },
        };
    }

    private async Task EnableContainedAuthenticationAsync(CancellationToken cancellationToken)
    {
        if (!settings.UpgradeCheck.EnableContainedAuthentication)
        {
            return;
        }

        try
        {
            if (await ContainedAuthentication.EnsureOnAsync(_master, cancellationToken).ConfigureAwait(false))
            {
                await log.WriteLineAsync($"Turned on '{ContainedAuthentication.Option}' on {database.Server}.".AsMemory(), cancellationToken).ConfigureAwait(false);
            }
        }
        catch (SqlDeploymentException exception)
        {
            // Only a partially contained database needs it, and its install then fails and says so.
            _notes.Add(database.Redact(exception.Message));
        }
    }

    private async Task CheckUpgradeAsync(CancellationToken cancellationToken)
    {
        var candidate = _candidate!;
        await StageAsync("previous", () => InstallPreviousAsync(cancellationToken)).ConfigureAwait(false);

        await StageAsync("report", async () =>
        {
            var result = await DeploymentGates.RunAsync(
                settings, sqlPackage, candidate, database, publishProfile, allowDestructive: true, allowDataLoss: true, output, cancellationToken)
                .ConfigureAwait(false);
            _report = result.Report;
            _gates = result.Gates;
            // A column made NOT NULL may still hold a NULL where the table has rows, whatever its default.
            _madeRequired = result.NotNullWrites
                .SelectMany(write => write.InDatabase)
                .Select(name => (SqlModelName.Format([name.Schema, name.Table]), name.Column))
                .ToHashSet();
            foreach (var (key, file) in DeploymentGates.Artifacts())
            {
                _artifacts[key] = file;
            }

            var refused = _gates.Where(gate => gate.Outcome is GateOutcome.Refused).ToList();
            if (refused.Count > 0)
            {
                throw new Refusal($"A gate refuses what nothing can allow. {string.Join(" ", refused.Select(gate => $"{gate.Name}: {gate.Message}"))}");
            }

            var allowed = _gates.Where(gate => gate.Message.Length > 0).ToList();
            return allowed.Count is 0
                ? "Every gate passed."
                : $"Every gate passed, but a publish needs an allowance: {string.Join(" ", allowed.Select(gate => $"{gate.Name}: {gate.Message}"))}";
        }).ConfigureAwait(false);

        await StageAsync("seed", async () =>
        {
            _plan = PlanSteps(await ReadJournalAsync(cancellationToken).ConfigureAwait(false));
            return await SeedAsync(cancellationToken).ConfigureAwait(false);
        }).ConfigureAwait(false);

        await StageAsync("publish", async () =>
        {
            // sqlpackage blocks a dropped column, or one made NOT NULL, over any row at all. A declared retirement and
            // a NOT NULL after a backfill are safe, so they publish as they would with the allowance: SQL Server still
            // refuses a NULL that the backfill missed. Any other data loss, such as a new type, keeps the block.
            // The block never stops a new type that only this library reports.
            var blocked = _report!.DataLoss
                .Where(issue => issue.Classification is DataLossKind.NullabilityChange || _report.Alerts.Any(alert => alert.Issues.Contains(issue.Text)))
                .ToList();
            var unguarded = blocked.Count > 0 && blocked.All(issue => issue.DeclaredRetirement || issue.Classification is DataLossKind.NullabilityChange);
            while (true)
            {
                var result = await PublishAsync("publish", PublishLogFile, unguarded, cancellationToken).ConfigureAwait(false);
                if (result.Succeeded)
                {
                    return unguarded
                        ? "Published, with BlockOnPossibleDataLoss off because all that it blocks is a declared column retirement or a column made NOT NULL."
                        : "Published.";
                }

                // The generated row met only the previous release's constraints, so a new one can reject it where real
                // rows would pass. Only that, in a table the seed wrote to, is worth another install with the table
                // left empty. Any other failure refuses the change.
                if (NewConstraintRejectingSeed(result.Output) is not { } conflict || !_inserted.Contains(conflict.Table) ||
                    _reinstalls >= MaximumWithheld)
                {
                    throw new Refusal($"The DACPAC did not publish over the previous release: {SqlPackage.Explain(result.Output)}");
                }

                await log.WriteLineAsync(
                    $"The row that the seed gave {conflict.Table} broke the new constraint {conflict.Constraint}. Installing the previous release again without it.".AsMemory(),
                    cancellationToken).ConfigureAwait(false);
                _withheld[conflict.Table] = conflict.Constraint;
                _reinstalls++;
                _ = await InstallPreviousAsync(cancellationToken).ConfigureAwait(false);
                var seeded = await SeedAsync(cancellationToken).ConfigureAwait(false);
                var index = _stages.FindLastIndex(stage => stage.Name is "seed");
                _stages[index] = _stages[index] with
                {
                    Message = $"{seeded} The previous release was installed again {_reinstalls} time(s), leaving empty each table whose seeded row " +
                        $"broke a new or changed constraint: {string.Join("; ", _withheld.Select(table => $"{table.Key} ({table.Value})"))}.",
                };
            }
        }).ConfigureAwait(false);

        await StageAsync("steps", () => CheckJournaledAsync(_plan!, cancellationToken)).ConfigureAwait(false);
        await StageAsync("convergence", () => ConvergeAsync(cancellationToken)).ConfigureAwait(false);
        await StageAsync("repeat", () => RepeatAsync(cancellationToken)).ConfigureAwait(false);
    }

    private async Task CheckNewAsync(CancellationToken cancellationToken)
    {
        var candidate = _candidate!;
        await StageAsync("install", async () =>
        {
            var result = await InstallAsync(candidate, Artifact("install", InstallLogFile), cancellationToken).ConfigureAwait(false);
            return result.Succeeded
                ? "Published the DACPAC to an empty database."
                : throw new Refusal($"The DACPAC did not publish to an empty database: {ExplainInstall(result.Output)}");
        }).ConfigureAwait(false);

        await StageAsync("steps", async () =>
        {
            var journal = await ReadJournalAsync(cancellationToken).ConfigureAwait(false);
            foreach (var step in _candidateSteps)
            {
                _steps.Add(new CheckedStep(step.Id, step.Side, StepPlanKind.Carried));
                ThrowIfWrong(step, journal.Rows.GetValueOrDefault(step.Id)
                    ?? throw new Refusal($"The DACPAC carries step {step.Id} ({step.Side.Name()}), but the install left no journal row for it."));
            }

            if (_steps.Count > 0)
            {
                _notes.Add($"A new database has nothing for a once-only step to change, so no fixture ran for {string.Join(", ", _steps.Select(step => step.Id))}.");
            }

            return $"{_steps.Count} step(s) journaled by the install.";
        }).ConfigureAwait(false);

        await StageAsync("convergence", () => ConvergeAsync(cancellationToken)).ConfigureAwait(false);
        await StageAsync("repeat", () => RepeatAsync(cancellationToken)).ConfigureAwait(false);
    }

    private async Task<string> InstallPreviousAsync(CancellationToken cancellationToken)
    {
        var result = await InstallAsync(_previous!, Artifact("previousPublish", PreviousLogFile), cancellationToken).ConfigureAwait(false);
        return result.Succeeded
            ? "Published the previous release's DACPAC to an empty database."
            : throw new SqlDeploymentException($"The previous release's DACPAC did not publish to an empty database, so the upgrade was not tested: {ExplainInstall(result.Output)}");
    }

    // The first install takes the lock that keeps another check of this database away until this one ends.
    private async Task<PublishRunResult> InstallAsync(Dacpac dacpac, string logPath, CancellationToken cancellationToken)
    {
        _lock ??= await DatabaseLock.AcquireAsync(settings.UpgradeCheck.DatabaseLock, _master, database.Database, cancellationToken).ConfigureAwait(false);
        // It drops the database that an earlier install created, which is then no sign of anyone else.
        _identity = null;
        var result = await _throwaway.InstallAsync(dacpac, publishProfile.Path, logPath, cancellationToken).ConfigureAwait(false);
        _identity = result.Created;
        if (result.Succeeded)
        {
            // As a publish to an empty database does.
            await SkippedSteps.OnEmptyDatabase(settings.Journal, dacpac).RecordAsync(database, cancellationToken).ConfigureAwait(false);
        }

        return result;
    }

    private Task<PublishRunResult> PublishAsync(string artifact, string file, bool allowDataLoss, CancellationToken cancellationToken) =>
        sqlPackage.PublishAsync(
            _candidate!.Path, publishProfile.Path, database, sqlPackage.Overrides(_candidate, allowDataLoss), Artifact(artifact, file), cancellationToken);

    private static string ExplainInstall(string text) =>
        SqlPackage.Explain(text) + (text.Contains("Msg 12824", StringComparison.Ordinal)
            ? $" The database is partially contained, which needs the server's '{ContainedAuthentication.Option}' option. Turn it on, or set upgradeCheck.enableContainedAuthentication in the settings."
            : "");

    // Something that does not take the lock may have recreated the database.
    private async Task VerifyIdentityAsync(CancellationToken cancellationToken)
    {
        if (_identity is { } && await _throwaway.ReadIdentityAsync(cancellationToken).ConfigureAwait(false) != _identity)
        {
            throw new SqlDeploymentException(RecreatedMessage);
        }
    }

    [SuppressMessage("Design", "CA1031:Do not catch general exception types",
        Justification = "The stage's own failure is reported when the database cannot be read.")]
    private async Task<string?> RecreatedSinceAsync(CancellationToken cancellationToken)
    {
        try
        {
            return _identity is { } && await _throwaway.ReadIdentityAsync(cancellationToken).ConfigureAwait(false) != _identity
                ? RecreatedMessage
                : null;
        }
        catch (Exception) when (!cancellationToken.IsCancellationRequested)
        {
            return null;
        }
    }

    private string RecreatedMessage =>
        $"{database.Database} is no longer the database this check created. Something else dropped or recreated it, so the stages did not test this " +
        "upgrade. Run the check again.";

    private async Task<string> SeedAsync(CancellationToken cancellationToken)
    {
        var checks = _candidate!.CheckExpressions().ToLookup(check => PreviousName(check.Table), check => check.Expression, StringComparer.Ordinal);
        var withheld = _withheld.ToDictionary(
            table => table.Key,
            table => $"is left empty, because the generated row broke the new or changed constraint {table.Value}. Real rows may meet it.",
            StringComparer.Ordinal);
        var outcome = await MinimalSeed.SeedAsync(
            database, ChangedTables(_report!).Select(PreviousName), checks, withheld, _madeRequired, settings.UpgradeCheck.ValidationFunctions, cancellationToken).ConfigureAwait(false);
        _seed.Clear();
        _seed.AddRange(outcome.Tables);
        _inserted = outcome.Inserted;
        foreach (var step in _plan!.New.Where(step => step.SeedPath is { }))
        {
            await RunFixtureAsync(step, step.SeedPath!, "the step had nothing to change", cancellationToken).ConfigureAwait(false);
        }

        // After each install, because an install writes the rows again.
        _journal = await ReadJournalAsync(cancellationToken).ConfigureAwait(false);
        return $"{_seed.Count(table => table.Outcome is SeedOutcome.Seeded)} of {_seed.Count} changed table(s) given a row. " +
            $"{_plan.New.Count(step => step.SeedPath is { })} step seed fixture(s) run.";
    }

    // The table and constraint, when a publish failed because a row broke a new or changed CHECK or foreign key. The
    // model says whose constraint it is, because a foreign key's error names the table it references.
    private (string Table, string Constraint)? NewConstraintRejectingSeed(string output)
    {
        if (ExistingRowsConflict().Match(output) is not { Success: true } match)
        {
            return null;
        }

        var constraint = match.Groups["name"].Value;
        var type = match.Groups["kind"].Value is "CHECK" ? "SqlCheckConstraint" : "SqlForeignKeyConstraint";
        var suffix = "." + SqlModelName.Bracket(constraint);
        var candidate = _candidate!.ConstraintDefinitions().Where(pair => pair.Key.Type == type && pair.Key.Name.EndsWith(suffix, StringComparison.Ordinal)).ToList();
        if (candidate is not [var (key, definition)])
        {
            return null;
        }

        if (_previous!.ConstraintDefinitions().TryGetValue(key, out var previous) && previous == definition)
        {
            return null;
        }

        return _candidate.TableBoundObjects().TryGetValue(key, out var table) ? (PreviousName(table), constraint) : null;
    }

    // Every later stage reads the copies, so a build that replaces a DACPAC meanwhile changes nothing here.
    private async Task<string> ReadAsync(CancellationToken cancellationToken)
    {
        _candidate = await Dacpac.OpenAsync(Path.GetFullPath(request.DacpacPath), cancellationToken, copyTo: Path.Combine(scratch, "candidate")).ConfigureAwait(false);
        if (request.PreviousDacpacPath is { } previous)
        {
            _previous = await Dacpac.OpenAsync(Path.GetFullPath(previous), cancellationToken, copyTo: Path.Combine(scratch, "previous")).ConfigureAwait(false);
        }

        if (OnceOnlySteps.Problem(_candidate, settings.Journal) is { } problem)
        {
            throw new Refusal(problem);
        }

        _candidateSteps = WithFixtures(OnceOnlySteps.InDacpac(_candidate));
        return _previous is null ? "Read the DACPAC. With no previous one, the database is new." : "Read both DACPACs.";
    }

    // The DACPAC says which steps there are, and the step directory has their fixtures.
    private IReadOnlyList<ProjectStep> WithFixtures(IReadOnlyList<(string Id, StepSide Side)> carried)
    {
        if (request.StepDirectory is not { } directory)
        {
            if (carried.Count > 0)
            {
                _notes.Add($"No step directory was given, so no fixture ran for {string.Join(", ", carried.Select(step => step.Id))}. The check tests only that each step runs once.");
            }

            return [.. carried.Select(step => new ProjectStep(step.Id, step.Side, "", null, null))];
        }

        if (!Directory.Exists(directory))
        {
            throw new SqlDeploymentException($"No step directory at {Path.GetFullPath(directory)}.");
        }

        var files = OnceOnlySteps.Read(directory);
        var unused = files.Where(file => !carried.Contains((file.Id, file.Side))).ToList();
        if (unused.Count > 0)
        {
            throw new Refusal(
                $"The step directory has {string.Join(", ", unused.Select(file => $"{file.Side.Name()}/{file.Id}"))}, which the DACPAC does not carry on that side, so a publish " +
                "never runs it. Include it from its side's deployment script.");
        }

        var missing = carried.Where(step => !files.Any(file => file.Id == step.Id && file.SeedPath is { } && file.AssertPath is { })).Select(step => step.Id).ToList();
        if (missing.Count > 0)
        {
            _notes.Add($"The step directory does not have both fixtures of {string.Join(", ", missing)}, so nothing shows what the step does.");
        }

        return [.. carried.Select(step => files.FirstOrDefault(file => file.Id == step.Id) ?? new ProjectStep(step.Id, step.Side, "", null, null))];
    }

    // Sorts the steps by what the check does with each around the publish:
    //  - Journaled already: it must not run again.
    //  - New: its seed runs before the publish and its assert after, and it must be journaled once.
    //  - Carried by the previous DACPAC and not journaled: the database already has the schema its fixtures were written
    //    for, so neither runs, but it must be journaled.
    // A real database has rows, so a pre step needs the previous release to have the journal.
    private StepPlan PlanSteps(StepJournal journal)
    {
        var unrecordable = _candidateSteps.Where(step => !journal.Exists && step.Side is StepSide.Pre).Select(step => step.Id).ToList();
        if (unrecordable.Count > 0)
        {
            throw new Refusal(SkippedSteps.Explain(settings.Journal, string.Join(", ", unrecordable), "the previous release"));
        }

        var published = OnceOnlySteps.InDacpac(_previous!).Select(step => step.Id).ToHashSet(StringComparer.Ordinal);
        var unjournaled = _candidateSteps.Where(step => !journal.Rows.ContainsKey(step.Id)).ToList();
        var carried = unjournaled.Where(step => published.Contains(step.Id)).ToList();
        var added = unjournaled.Where(step => !published.Contains(step.Id)).ToList();
        _steps.AddRange(_candidateSteps.Select(step => new CheckedStep(
            step.Id, step.Side,
            journal.Rows.ContainsKey(step.Id) ? StepPlanKind.Journaled : published.Contains(step.Id) ? StepPlanKind.Carried : StepPlanKind.New)));
        if (carried.Count > 0)
        {
            _notes.Add($"The previous release already carries {string.Join(", ", carried.Select(step => step.Id))}, so no fixture ran for it.");
        }

        return new StepPlan(added, carried);
    }

    private async Task<string> CheckJournaledAsync(StepPlan plan, CancellationToken cancellationToken)
    {
        var journal = await ReadJournalAsync(cancellationToken).ConfigureAwait(false);
        ThrowIfRewritten(_journal, journal, "The publish");
        foreach (var step in plan.New.Concat(plan.Carried))
        {
            ThrowIfWrong(step, journal.Rows.GetValueOrDefault(step.Id)
                ?? throw new Refusal($"The DACPAC carries step {step.Id} ({step.Side.Name()}), but its publish left no journal row for it."));
        }

        foreach (var step in plan.New.Where(step => step.AssertPath is { }))
        {
            await RunFixtureAsync(step, step.AssertPath!, "the step did not do what it claims", cancellationToken).ConfigureAwait(false);
        }

        return $"{plan.New.Count + plan.Carried.Count} step(s) journaled once. {plan.New.Count(step => step.AssertPath is { })} assert fixture(s) passed.";
    }

    private async Task<string> ConvergeAsync(CancellationToken cancellationToken)
    {
        var path = Artifact("convergenceReport", ConvergenceReportFile);
        await sqlPackage.RunActionAsync(
            "DeployReport", _candidate!.Path, reportProfile.Path, database, sqlPackage.Overrides(_candidate, allowDataLoss: false), path, cancellationToken)
            .ConfigureAwait(false);
        var report = DeploymentReport.Load(path, _candidate);
        if (report.Operations.Count is 0 && report.Alerts.Count is 0)
        {
            return "The database matches the DACPAC's model.";
        }

        var items = report.Operations.Select(operation =>
            $"{operation.Name} ({operation.Items.Count}): {string.Join(", ", operation.Items.Take(12).Select(item => $"{item.Value} ({item.Type})"))}{(operation.Items.Count > 12 ? " …" : "")}");
        var alerts = report.Alerts.Select(alert => $"alert {alert.Name}: {string.Join(" ", alert.Issues)}");
        throw new Refusal(
            $"The database does not match the DACPAC's model: {string.Join("; ", items.Concat(alerts))}. A Drop is an object that the previous release has and " +
            "this one does not, which a publish leaves in place. If it was renamed, record the rename in the refactor log. If it was removed, drop it in a once-only step. " +
            "Anything else is a definition that SQL Server stores in another form than the project writes it.");
    }

    private async Task<string> RepeatAsync(CancellationToken cancellationToken)
    {
        var before = await DataDigest.ReadAsync(database, settings, cancellationToken).ConfigureAwait(false);
        var result = await PublishAsync("repeatPublish", RepeatLogFile, allowDataLoss: false, cancellationToken).ConfigureAwait(false);
        if (!result.Succeeded)
        {
            throw new Refusal($"The DACPAC did not publish a second time: {SqlPackage.Explain(result.Output)}");
        }

        var after = await DataDigest.ReadAsync(database, settings, cancellationToken).ConfigureAwait(false);
        ThrowIfRewritten(before.Journal, after.Journal, "Publishing the DACPAC again");
        if (after.Journal.Rows.Keys.FirstOrDefault(id => !before.Journal.Rows.ContainsKey(id)) is { } added)
        {
            throw new Refusal($"Publishing the DACPAC again journaled step {added}, which the publish before it did not.");
        }

        var differences = DataDigest.Differences(before, after, settings.Journal);
        return differences.Count is 0
            ? $"Publishing the DACPAC again changed no data."
            : throw new Refusal(
                $"Publishing the DACPAC again changed data in {differences.Count} table(s), so a deployment script or once-only step does not leave " +
                $"existing rows alone: {string.Join("; ", differences.Take(8))}{(differences.Count > 8 ? " …" : "")}.");
    }

    // A journal row says what has happened to the database, so no publish may remove or change one. A release can add a
    // column to the journal, so only the columns that a row had are compared.
    private static void ThrowIfRewritten(StepJournal before, StepJournal after, string publish)
    {
        foreach (var (id, row) in before.Rows)
        {
            if (!after.Rows.TryGetValue(id, out var now))
            {
                throw new Refusal($"{publish} removed step {id} from the journal, whose rows must stay.");
            }

            if (row.FirstOrDefault(column => column.Value != now.GetValueOrDefault(column.Key)).Key is { } changed)
            {
                throw new Refusal($"{publish} changed the {changed} of step {id} in the journal. Either the step ran again, because its guard does not hold, or a script rewrote its row.");
            }
        }
    }

    // A step's journal row must name its own side and the DACPAC's version.
    private void ThrowIfWrong(ProjectStep step, IReadOnlyDictionary<string, string?> row)
    {
        var side = row.GetValueOrDefault("side");
        if (side != step.Side.Name())
        {
            throw new Refusal($"Step {step.Id} was journaled with side '{side}', but the DACPAC runs it on side '{step.Side.Name()}'.");
        }

        var expected = SqlPackage.JournaledVersion(_candidate!);
        var journaled = row.GetValueOrDefault("dacpac_version");
        if (journaled != expected)
        {
            throw new Refusal($"Step {step.Id} was journaled with dacpac_version '{journaled}', not '{expected}'.");
        }
    }

    private async Task RunFixtureAsync(ProjectStep step, string path, string meaning, CancellationToken cancellationToken)
    {
        try
        {
            await OnceOnlySteps.RunFixtureAsync(database, path, cancellationToken).ConfigureAwait(false);
        }
        catch (SqlException exception) when (!cancellationToken.IsCancellationRequested)
        {
            throw new Refusal($"The fixture {Path.GetFileName(path)} failed, so {meaning}: {exception.Message}");
        }
    }

    private async Task<StepJournal> ReadJournalAsync(CancellationToken cancellationToken)
    {
        var connection = await database.OpenConnectionAsync(cancellationToken).ConfigureAwait(false);
        await using (connection.ConfigureAwait(false))
        {
            return await new StepJournalReader(settings.Journal).ReadAsync(connection, cancellationToken).ConfigureAwait(false);
        }
    }

    // The report and the candidate give a renamed table its new name, and the database still has the old one.
    private string PreviousName(string table)
    {
        _previousNames ??= RefactorLogs.PreviousTableNames(_previous!, _candidate!);
        return _previousNames.GetValueOrDefault(table, table);
    }

    // A new table has no rows to give. A new constraint or index alone is left out, because a generated row can break
    // a constraint that real rows meet.
    private static IEnumerable<string> ChangedTables(ReportSection report) =>
        report.Operations
            .Where(operation => operation.Name is not "Create")
            .SelectMany(operation => operation.Items)
            .Where(item => item.Type is "SqlTable")
            .Select(item => item.Value);

    private async Task StageAsync(string name, Func<Task<string>> body)
    {
        _current = name;
        await VerifyIdentityAsync(CancellationToken.None).ConfigureAwait(false);
        var message = await body().ConfigureAwait(false);
        _stages.Add(new UpgradeStage(name, DeploymentOutcome.Permitted, message));
    }

    private string Artifact(string key, string file)
    {
        _artifacts[key] = file;
        return Path.Combine(output, file);
    }

    private sealed record StepPlan(IReadOnlyList<ProjectStep> New, IReadOnlyList<ProjectStep> Carried);

    // A publish adds a constraint unchecked, then checks the rows it finds with an ALTER TABLE. Only that statement's
    // conflict can be the generated row's fault.
    [GeneratedRegex("The ALTER TABLE statement conflicted with the (?<kind>CHECK|FOREIGN KEY)(?: SAME TABLE)? constraint \"(?<name>[^\"]+)\"", RegexOptions.CultureInvariant)]
    private static partial Regex ExistingRowsConflict();

    /// <summary>The change fails the check at the current stage.</summary>
    [SuppressMessage("Design", "CA1064:Exceptions should be public", Justification = "Control flow inside one check, never thrown out of it.")]
    private sealed class Refusal(string message) : Exception(message);
}
