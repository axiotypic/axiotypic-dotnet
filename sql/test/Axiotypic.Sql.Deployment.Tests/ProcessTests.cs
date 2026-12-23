// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.ComponentModel;
using System.Text;

namespace Axiotypic.Sql.Deployment.Tests;

/// <summary>How child processes are found, ended and logged, and what a run leaves behind.</summary>
public sealed class ProcessTests
{
    private const string Tool = "axiotypic-no-such-tool";

    [Fact]
    public async Task A_program_is_found_on_the_path_alone()
    {
        using var directory = new TestDirectory();
        var file = await directory.WriteAsync(OperatingSystem.IsWindows() ? $"{Tool}.exe" : Tool, "Not a program, and never started.");
        if (!OperatingSystem.IsWindows())
        {
            Assert.Throws<Win32Exception>(() => ProgramPath.Resolve(Tool, directory.FullName));
            File.SetUnixFileMode(file, UnixFileMode.UserRead | UnixFileMode.UserExecute);
        }

        var other = Path.GetTempPath();
        // Relative to the current directory, as an empty entry or a dot on the path would be.
        var relative = Path.GetRelativePath(Environment.CurrentDirectory, directory.FullName);

        Assert.Equal(file, ProgramPath.Resolve(Tool, string.Join(Path.PathSeparator, other, directory.FullName)));
        Assert.Throws<Win32Exception>(() => ProgramPath.Resolve(Tool, other));
        Assert.Throws<Win32Exception>(() => ProgramPath.Resolve(Tool, null));
        if (!Path.IsPathFullyQualified(relative))
        {
            Assert.Throws<Win32Exception>(() => ProgramPath.Resolve(Tool, relative));
        }

        Assert.Equal(file, ProgramPath.Resolve(file, null));
    }

    [Fact]
    [Trait("Tier", "Functional")]
    public async Task A_process_that_ended_well_before_it_was_canceled_is_not_canceled()
    {
        using var cancellation = new CancellationTokenSource();

        // The process has exited by the time its line is dealt with, but its output has not been read to the end.
        var (exitCode, output) = await ChildProcess.RunAsync(
            "dotnet", ["--version"], workingDirectory: null, line => line,
            _ =>
            {
                Thread.Sleep(TimeSpan.FromSeconds(3));
                cancellation.Cancel();
            },
            cancellation.Token);

        Assert.True(cancellation.IsCancellationRequested);
        Assert.Equal(0, exitCode);
        Assert.NotEmpty(output);
    }

    [Fact]
    [Trait("Tier", "Functional")]
    public async Task A_process_that_is_still_running_when_it_is_canceled_is_ended()
    {
        using var cancellation = new CancellationTokenSource();
        var (program, arguments) = OperatingSystem.IsWindows() ? ("ping", (string[])["-n", "60", "127.0.0.1"]) : ("ping", ["-c", "60", "127.0.0.1"]);

        var run = ChildProcess.RunAsync(program, arguments, workingDirectory: null, line => line, _ => cancellation.Cancel(), cancellation.Token);

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => run.WaitAsync(TimeSpan.FromSeconds(30), TestContext.Current.CancellationToken));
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
