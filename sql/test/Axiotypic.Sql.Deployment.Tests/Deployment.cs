// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Diagnostics.CodeAnalysis;
using Axiotypic.Processes;

namespace Axiotypic.Sql.Deployment.Tests;

/// <summary>A database, a directory for bundles and output, and the requests that a test makes of them.</summary>
internal sealed class Deployment : IAsyncDisposable
{
    public const string Repository = "example/shop";
    public const string Commit = "0123456789abcdef0123456789abcdef01234567";
    public const string RunUrl = "https://example.com/runs/1";

    private readonly SqlProjects _projects;
    private readonly DirectoryInfo _directory = Directory.CreateTempSubdirectory("axiotypic-sql-test-");
    private readonly StringWriter _log = new();
    private int _outputs;

    private Deployment(SqlProjects projects, TestDatabase database)
    {
        _projects = projects;
        Database = database;
    }

    public TestDatabase Database { get; }

    public SqlDeploymentSettings Settings { get; set; } = new();

    /// <summary>Where the deployer logs, when not to <see cref="Log"/>.</summary>
    public TextWriter? LogTo { get; set; }

    /// <summary>What runs sqlpackage.</summary>
    public IProcessRunner Runner { get; set; } = new ProcessRunner();

    /// <summary>What the last request wrote, under its directory.</summary>
    public string Output { get; private set; } = "";

    public string Log => _log.ToString();

    [SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The deployment disposes of it.")]
    public static async Task<Deployment> CreateAsync(SqlProjects projects, string collation = SqlServer.Collation) =>
        new(projects, await TestDatabase.CreateAsync(collation));

    public static Deployment ForUpgradeCheck(SqlProjects projects) => new(projects, TestDatabase.ForUpgradeCheck());

    /// <summary>Creates a project's tables, for a test to start from.</summary>
    public async Task InstallAsync(string project)
    {
        foreach (var batch in SqlProjects.SchemaBatches(project))
        {
            await Database.ExecuteAsync(batch);
        }
    }

    /// <summary>Writes a release's bundle, which holds a project's DACPAC under the database's id.</summary>
    public Task<ReleaseRequest> BundleAsync(string project, string version, string repository = Repository, string commit = Commit) =>
        BundleFileAsync(_projects[project], version, repository, commit);

    /// <summary>Writes a release's bundle, which holds a DACPAC under the database's id.</summary>
    public async Task<ReleaseRequest> BundleFileAsync(string dacpac, string version, string repository = Repository, string commit = Commit)
    {
        var project = Path.GetFileNameWithoutExtension(dacpac);
        var bundle = _directory.CreateSubdirectory($"{repository.Replace('/', '-')}-{version}-{project}").FullName;
        File.Copy(dacpac, Path.Combine(bundle, $"{Database.Id}.dacpac"), overwrite: true);
        var manifest = await BundleManifest.CreateAsync(
            bundle, Settings.Bundle, repository, version, commit, new Dictionary<string, string> { [Database.Id] = $"src/{project}.sqlproj" }, TestContext.Current.CancellationToken);
        await manifest.WriteAsync(bundle, Settings.Bundle, TestContext.Current.CancellationToken);
        return new ReleaseRequest { BundleDirectory = bundle, Repository = repository, Tag = manifest.Tag, Commit = commit };
    }

    public Task<DeploymentVerdict> ReportAsync(string project, bool allowDestructive = false, bool allowDataLoss = false) =>
        ReportFileAsync(_projects[project], allowDestructive, allowDataLoss);

    public Task<DeploymentVerdict> ReportFileAsync(string dacpac, bool allowDestructive = false, bool allowDataLoss = false) => ReportAsync(new ReportRequest
    {
        DatabaseId = Database.Id,
        Environment = "test",
        Target = Database.Target,
        DacpacPath = dacpac,
        AllowDestructive = allowDestructive,
        AllowDataLoss = allowDataLoss,
        OutputDirectory = NextOutput(),
    });

    public Task<DeploymentVerdict> ReportAsync(ReleaseRequest release, bool allowDataLoss = false) => ReportAsync(new ReportRequest
    {
        DatabaseId = Database.Id,
        Environment = "test",
        Target = Database.Target,
        Release = release,
        AllowDataLoss = allowDataLoss,
        OutputDirectory = NextOutput(),
    });

    /// <summary>Publishes with the last report as the reviewed one.</summary>
    public Task<DeploymentVerdict> PublishAsync(
        ReleaseRequest release, bool allowDataLoss = false, string environment = "test", string? reviewed = null, CancellationToken? cancellationToken = null)
    {
        reviewed ??= Output;
        return Deployer().PublishAsync(
            new PublishRequest
            {
                DatabaseId = Database.Id,
                Environment = environment,
                Target = Database.Target,
                Release = release,
                ReviewedDirectory = reviewed,
                AllowDataLoss = allowDataLoss,
                RunUrl = RunUrl,
                OutputDirectory = NextOutput(),
            },
            cancellationToken ?? TestContext.Current.CancellationToken);
    }

    public async Task<DeploymentVerdict> ReportAndPublishAsync(ReleaseRequest release)
    {
        var report = await ReportAsync(release);
        Assert.True(report.Outcome is DeploymentOutcome.Permitted, report.ToJson());
        return await PublishAsync(release);
    }

    public Task<DeploymentVerdict> CheckUpgradeAsync(string? previous, string project, bool fixtures = true) => CheckUpgradeAsync(
        previous is null ? null : _projects[previous],
        _projects[project],
        fixtures && Directory.Exists(_projects.StepDirectory(project)) ? _projects.StepDirectory(project) : null);

    public Task<DeploymentVerdict> CheckUpgradeAsync(string? previousDacpac, string dacpac, string? stepDirectory) => Deployer().CheckUpgradeAsync(
        new UpgradeCheckRequest
        {
            DatabaseId = Database.Id,
            Environment = "test",
            Server = SqlServer.Name,
            SignIn = SqlServer.SignIn,
            DacpacPath = dacpac,
            PreviousDacpacPath = previousDacpac,
            StepDirectory = stepDirectory,
            OutputDirectory = NextOutput(),
        },
        TestContext.Current.CancellationToken);

    public Task<DatabaseStatus> StatusAsync() => Deployer().GetStatusAsync(Database.Target, TestContext.Current.CancellationToken);

    public async ValueTask DisposeAsync()
    {
        await Database.DisposeAsync();
        _directory.Delete(recursive: true);
        await _log.DisposeAsync();
    }

    private Task<DeploymentVerdict> ReportAsync(ReportRequest request) => Deployer().ReportAsync(request, TestContext.Current.CancellationToken);

    private SqlDeployer Deployer() => new(Settings, LogTo ?? _log, Runner);

    private string NextOutput() => Output = Path.Combine(_directory.FullName, $"output-{++_outputs}");
}

internal static class VerdictAssertions
{
    public static void AssertOutcome(this DeploymentVerdict verdict, DeploymentOutcome expected) =>
        Assert.True(verdict.Outcome == expected, $"Expected {expected}. {verdict.ToJson()}");

    /// <summary>Checks that this gate alone refused, and returns its message.</summary>
    public static string AssertRefusedBy(this DeploymentVerdict verdict, string gate)
    {
        verdict.AssertOutcome(DeploymentOutcome.Refused);
        var refused = verdict.Gates.Where(result => result.Outcome is GateOutcome.Refused).ToList();
        Assert.Equal([gate], refused.Select(result => result.Name));
        return refused[0].Message;
    }

    /// <summary>Checks that an upgrade check stopped at this stage, and returns its message.</summary>
    public static string AssertStoppedAt(this DeploymentVerdict verdict, string stage)
    {
        verdict.AssertOutcome(DeploymentOutcome.Refused);
        var last = verdict.UpgradeCheck!.Stages[^1];
        Assert.True((last.Name, last.Outcome) == (stage, DeploymentOutcome.Refused), verdict.ToJson());
        return last.Message;
    }
}
