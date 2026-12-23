// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Text;
using Axiotypic.Processes;

namespace Axiotypic.Sql.Deployment.Tests;

/// <summary>What is said of a sqlpackage that is missing or does not stop, how a log fails, and what a run leaves behind.</summary>
public sealed class ProcessTests
{
    [Theory]
    [InlineData(true, "The publish was canceled. The run of sqlpackage was canceled.")]
    [InlineData(false, "The output broke. The run of sqlpackage had to be stopped,")]
    public async Task A_publish_says_when_sqlpackage_could_not_be_stopped(bool isCanceled, string start)
    {
        using var directory = new TestDirectory();
        using var cancellation = new CancellationTokenSource();
        await using var log = new StringWriter();
        var deployer = new SqlDeployer(new SqlDeploymentSettings(), log, new StandInRunner(async (command, token) =>
        {
            var result = new ProcessTextResult(command.Program, -1, []) { IsStopIncomplete = true };
            if (!isCanceled)
            {
                throw new ProcessStopException(result, new IOException("The output broke."));
            }

            await cancellation.CancelAsync();
            throw new ProcessCanceledException(result, token);
        }));

        var verdict = await deployer.PublishAsync(
            new PublishRequest
            {
                Database = "shop",
                Environment = "test",
                Target = new SqlServerTarget("nowhere.invalid", "shop", SqlSignIn.FromAccessToken("token")),
                Release = new ReleaseRequest { BundleDirectory = directory.FullName, Repository = Deployment.Repository, Tag = "v1.0.0", Commit = Deployment.Commit },
                ReviewedDirectory = Path.Combine(directory.FullName, "review"),
                OutputDirectory = Path.Combine(directory.FullName, "output"),
            },
            cancellation.Token);

        verdict.AssertOutcome(DeploymentOutcome.Failed);
        Assert.StartsWith(start, verdict.Failure, StringComparison.Ordinal);
        Assert.Contains("could not be stopped and may still be running. First check that it has ended.", verdict.Failure, StringComparison.Ordinal);
        Assert.Contains("could not be stopped", log.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_publish_that_ended_with_0_and_left_something_running_has_not_succeeded()
    {
        using var directory = new TestDirectory();
        await using var log = new StringWriter();
        var runner = new StandInRunner((command, _) => Task.FromResult(new ProcessTextResult(command.Program, 0, []) { IsStopIncomplete = true }));
        var sqlPackage = new SqlPackage(new SqlPackageSettings(), log, runner);
        var target = new SqlServerTarget("nowhere.invalid", "shop", SqlSignIn.FromAccessToken("token"));

        var exception = await Assert.ThrowsAsync<ProcessCanceledException>(() => sqlPackage.PublishAsync(
            "shop.dacpac", "test.publish.xml", target, [], Path.Combine(directory.FullName, "publish.log"), TestContext.Current.CancellationToken));

        Assert.True(SqlPackage.MayStillRun(exception));
        Assert.Contains("could not be stopped and may still be running", log.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_missing_sqlpackage_is_named_with_how_to_install_it()
    {
        var sqlPackage = new SqlPackage(new SqlPackageSettings { FileName = "axiotypic-no-such-program" }, TextWriter.Null, new ProcessRunner());

        var exception = await Assert.ThrowsAsync<SqlDeploymentException>(() => sqlPackage.GetVersionAsync(TestContext.Current.CancellationToken));

        Assert.StartsWith("'axiotypic-no-such-program' was not found in PATH. Install sqlpackage with 'dotnet tool install", exception.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_log_that_fails_is_left_alone_and_never_throws()
    {
        await using var inner = new FailingWriter("two");
        await using var log = BestEffortWriter.Over(inner);

        await log.WriteLineAsync("one".AsMemory(), TestContext.Current.CancellationToken);
        await log.WriteLineAsync("two".AsMemory(), TestContext.Current.CancellationToken);
        await log.WriteAsync("three".AsMemory(), TestContext.Current.CancellationToken);
        await log.FlushAsync(TestContext.Current.CancellationToken);

        Assert.Equal(1, inner.Failures);
        Assert.Equal("one", inner.ToString().Trim());
    }

    [Theory]
    [Trait("Tier", "Functional")]
    [InlineData(false)]
    [InlineData(true)]
    public async Task A_run_that_is_canceled_leaves_no_verdict_from_the_run_before_it(bool upgradeCheck)
    {
        using var directory = new TestDirectory();
        await directory.WriteAsync("verdict.json", "{}");
        await directory.WriteAsync("publish-script.sql", "print 'reviewed';");
        // It records a publish that landed, so only another publish may delete it.
        await directory.WriteAsync("journal-row.sql", "print 'record';");
        var deployer = new SqlDeployer(new SqlDeploymentSettings { SqlPackage = new SqlPackageSettings { FileName = "dotnet" } });
        var signIn = SqlSignIn.FromConnectionString("Integrated Security=true");

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => upgradeCheck
            ? deployer.CheckUpgradeAsync(
                new UpgradeCheckRequest { Database = "shop", Environment = "test", Server = "nowhere.invalid", SignIn = signIn, DacpacPath = "shop.dacpac", OutputDirectory = directory.FullName },
                new CancellationToken(canceled: true))
            : deployer.ReportAsync(
                new ReportRequest { Database = "shop", Environment = "test", Target = new SqlServerTarget("nowhere.invalid", "shop", signIn), DacpacPath = "shop.dacpac", OutputDirectory = directory.FullName },
                new CancellationToken(canceled: true)));

        Assert.Equal(["journal-row.sql"], Directory.EnumerateFiles(directory.FullName).Select(Path.GetFileName));
    }

    [Theory]
    [InlineData("""{ "publish": { "phase": "journaling" } }""", true)]
    [InlineData("""{ "publish": null }""", true)]
    [InlineData("{", true)]
    [InlineData(null, true)]
    [InlineData("""{ "publish": { "phase": "recorded" } }""", false)]
    public async Task A_publish_keeps_the_statement_of_an_earlier_one_that_was_not_recorded(string? verdict, bool kept)
    {
        using var directory = new TestDirectory();
        await directory.WriteAsync("journal-row.sql", "print 'record';");
        if (verdict is { })
        {
            await directory.WriteAsync("verdict.json", verdict);
        }

        var deployer = new SqlDeployer(new SqlDeploymentSettings { SqlPackage = new SqlPackageSettings { FileName = "axiotypic-no-such-program" } });
        var request = new PublishRequest
        {
            Database = "shop",
            Environment = "test",
            Target = new SqlServerTarget("nowhere.invalid", "shop", SqlSignIn.FromAccessToken("token")),
            Release = new ReleaseRequest { BundleDirectory = directory.FullName, Repository = Deployment.Repository, Tag = "v1.0.0", Commit = Deployment.Commit },
            ReviewedDirectory = Path.Combine(directory.FullName, "review"),
            OutputDirectory = directory.FullName,
        };

        (await deployer.PublishAsync(request, TestContext.Current.CancellationToken)).AssertOutcome(DeploymentOutcome.Failed);
        (await deployer.PublishAsync(request, TestContext.Current.CancellationToken)).AssertOutcome(DeploymentOutcome.Failed);

        var statement = Directory.EnumerateFiles(directory.FullName, "journal-row*.sql").ToList();
        Assert.Equal(kept ? ["print 'record';"] : [], await Task.WhenAll(statement.Select(file => File.ReadAllTextAsync(file, TestContext.Current.CancellationToken))));
        Assert.DoesNotContain("journal-row.sql", statement.Select(Path.GetFileName));
    }
}

/// <summary>Runs what a test gives in place of a program.</summary>
internal sealed class StandInRunner(Func<ProcessCommand, CancellationToken, Task<ProcessTextResult>> run) : IProcessRunner
{
    public string? Find(string program) => null;

    public Task<ProcessTextResult> RunAsync(ProcessCommand command, CancellationToken cancellationToken = default) => run(command, cancellationToken);

    public Task<ProcessBytesResult> RunForBytesAsync(ProcessCommand command, CancellationToken cancellationToken = default) => throw new NotSupportedException();

    public Task<ProcessResult> RunInTerminalAsync(ProcessCommand command, CancellationToken cancellationToken = default) => throw new NotSupportedException();
}

/// <summary>A writer that throws from the first line that holds a text, as one on a full disk or a closed stream does.</summary>
internal sealed class FailingWriter(string text) : TextWriter
{
    private readonly StringBuilder _written = new();

    public override Encoding Encoding => Encoding.UTF8;

    public int Failures { get; private set; }

    public override void Write(char value) => Write(value.ToString());

    public override void Write(char[] buffer, int index, int count) => Write(new string(buffer, index, count));

    public override void Write(string? value)
    {
        if (Failures > 0 || value?.Contains(text, StringComparison.Ordinal) is true)
        {
            Failures++;
            throw new IOException("There is not enough space on the disk.");
        }

        _ = _written.Append(value);
    }

    public override void WriteLine(string? value) => Write(value + Environment.NewLine);

    public override string ToString() => _written.ToString();
}
