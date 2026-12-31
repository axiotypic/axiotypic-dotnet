// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Security.AccessControl;
using System.Security.Principal;
using System.Text;
using System.Text.Json;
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
                DatabaseId = "shop",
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

    [Theory]
    [InlineData(true, false)]
    [InlineData(false, false)]
    [InlineData(true, true)]
    [InlineData(false, true)]
    public async Task A_publish_that_stops_before_its_section_is_made_has_none(bool isCanceled, bool writeError)
    {
        using var directory = new TestDirectory();
        using var cancellation = new CancellationTokenSource();
        var bundle = Path.Combine(directory.FullName, "bundle");
        Directory.CreateDirectory(bundle);
        await DacpacFile.WriteAsync(bundle);
        var settings = new SqlDeploymentSettings();
        var manifest = await BundleManifest.CreateAsync(
            bundle, settings.Bundle, Deployment.Repository, "1.0.0", Deployment.Commit, new Dictionary<string, string> { ["shop"] = "src/Shop.sqlproj" }, TestContext.Current.CancellationToken);
        await manifest.WriteAsync(bundle, settings.Bundle, TestContext.Current.CancellationToken);
        var runs = new List<string>();
        var output = Directory.CreateDirectory(Path.Combine(directory.FullName, "output")).FullName;
        var review = Directory.CreateDirectory(Path.Combine(directory.FullName, "review")).FullName;
        var deployer = new SqlDeployer(settings, null, new StandInRunner(async (command, token) =>
        {
            runs.AddRange(command.Arguments);
            if (writeError)
            {
                Directory.CreateDirectory(Path.Combine(output, "verdict.json"));
            }

            if (isCanceled)
            {
                await cancellation.CancelAsync();
                token.ThrowIfCancellationRequested();
            }

            return new ProcessTextResult(command.Program, 0, [new("1.0", false)]);
        }));

        // The bundle is another release's, so a publish that is not canceled refuses it.
        var verdict = await deployer.PublishAsync(
            new PublishRequest
            {
                DatabaseId = "shop",
                Environment = "test",
                Target = new SqlServerTarget("nowhere.invalid", "shop", SqlSignIn.FromAccessToken("token")),
                Release = new ReleaseRequest { BundleDirectory = bundle, Repository = Deployment.Repository, Tag = "v1.1.0", Commit = Deployment.Commit },
                ReviewedDirectory = review,
                OutputDirectory = output,
            },
            cancellation.Token);

        verdict.AssertOutcome(isCanceled ? DeploymentOutcome.Failed : DeploymentOutcome.Refused);
        Assert.Null(verdict.Publish);
        Assert.Equal(isCanceled ? "The publish was canceled." : null, verdict.Failure);
        Assert.Equal(["/Version"], runs);
        if (writeError)
        {
            Assert.StartsWith("verdict.json could not be written", verdict.VerdictWriteError, StringComparison.Ordinal);
            return;
        }

        Assert.Null(verdict.VerdictWriteError);
        using var saved = JsonDocument.Parse(await File.ReadAllTextAsync(Path.Combine(output, "verdict.json"), TestContext.Current.CancellationToken));
        Assert.False(saved.RootElement.TryGetProperty("publish", out _));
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
    public async Task A_deployer_keeps_the_sqlpackage_arguments_it_validated()
    {
        using var directory = new TestDirectory();
        string[] arguments = ["sqlpackage"];
        string[] properties = ["/p:CommandTimeout=60"];
        var settings = new SqlDeploymentSettings { SqlPackage = new SqlPackageSettings { Arguments = arguments, Properties = properties } };
        IReadOnlyList<string>? script = null;
        var deployer = new SqlDeployer(settings, null, new StandInRunner((command, _) =>
        {
            if (command.Arguments.Contains("/Version"))
            {
                return Task.FromResult(new ProcessTextResult(command.Program, 0, [new("1.0", false)]));
            }

            script = command.Arguments;
            return Task.FromResult(new ProcessTextResult(command.Program, 1, []));
        }));
        arguments[0] = "another-tool";
        properties[0] = "/p:CreateNewDatabase=True";

        var verdict = await deployer.ReportAsync(new ReportRequest
        {
            DatabaseId = "shop",
            Environment = "test",
            Target = new SqlServerTarget("nowhere.invalid", "shop", SqlSignIn.FromAccessToken("token")),
            DacpacPath = await DacpacFile.WriteAsync(directory.FullName),
            OutputDirectory = Path.Combine(directory.FullName, "out"),
        }, TestContext.Current.CancellationToken);

        verdict.AssertOutcome(DeploymentOutcome.Failed);
        Assert.NotNull(script);
        Assert.Equal("sqlpackage", script[0]);
        Assert.Contains("/p:CommandTimeout=60", script);
        Assert.DoesNotContain("/p:CreateNewDatabase=True", script);
    }

    [Fact]
    public async Task The_response_file_is_private_and_removed_after_use()
    {
        using var directory = new TestDirectory();
        string? path = null;
        var runner = new StandInRunner(async (command, token) =>
        {
            path = ResponsePath(command);
            Assert.Contains("/AccessToken:token", await File.ReadAllTextAsync(path, token), StringComparison.Ordinal);
            if (OperatingSystem.IsWindows())
            {
                using var identity = WindowsIdentity.GetCurrent();
                var security = new FileInfo(path).GetAccessControl();
                Assert.True(security.AreAccessRulesProtected);
                var rule = Assert.Single(security.GetAccessRules(true, true, typeof(SecurityIdentifier)).Cast<FileSystemAccessRule>());
                Assert.Equal(identity.User, rule.IdentityReference);
            }
            else
            {
                Assert.Equal(UnixFileMode.UserRead | UnixFileMode.UserWrite, File.GetUnixFileMode(path));
            }

            return new ProcessTextResult(command.Program, 0, []);
        });
        var target = new SqlServerTarget("nowhere.invalid", "shop", SqlSignIn.FromAccessToken("token"));
        var sqlPackage = new SqlPackage(new SqlPackageSettings(), TextWriter.Null, runner);

        _ = await sqlPackage.PublishAsync("shop.dacpac", "test.publish.xml", target, [], Path.Combine(directory.FullName, "publish.log"), TestContext.Current.CancellationToken);

        Assert.NotNull(path);
        Assert.False(File.Exists(path));
    }

    [Fact]
    public async Task Two_publishes_that_share_a_sign_in_each_use_the_token_they_requested()
    {
        using var directory = new TestDirectory();
        var cancellationToken = TestContext.Current.CancellationToken;
        var tokens = new Queue<string>(["first-token", "second-token"]);
        var signIn = SqlSignIn.FromAccessTokenProvider(_ => Task.FromResult(tokens.Dequeue()));
        var target = new SqlServerTarget("nowhere.invalid", "one", signIn);
        var responses = new List<string>();
        var runner = new StandInRunner(async (command, token) =>
        {
            var path = ResponsePath(command);
            responses.Add(await File.ReadAllTextAsync(path, token));
            return new ProcessTextResult(command.Program, 0, []);
        });
        var second = new SqlPackage(new SqlPackageSettings(), TextWriter.Null, runner);
        // The second publish runs after the first has taken a token but before it starts sqlpackage.
        await using var log = new CallbackWriter(() => second.PublishAsync(
            "two.dacpac", "test.publish.xml", target.OnDatabase("two"), [], Path.Combine(directory.FullName, "two.log"), cancellationToken));
        var first = new SqlPackage(new SqlPackageSettings(), log, runner);

        _ = await first.PublishAsync("one.dacpac", "test.publish.xml", target, [], Path.Combine(directory.FullName, "one.log"), cancellationToken);

        Assert.Equal(2, responses.Count);
        Assert.Contains("/AccessToken:second-token", responses[0], StringComparison.Ordinal);
        Assert.Contains("/AccessToken:first-token", responses[1], StringComparison.Ordinal);
        Assert.Equal("*** ***", target.Redact("first-token second-token"));
    }

    [Fact]
    public async Task An_empty_token_from_a_provider_is_refused_before_sqlpackage_runs()
    {
        using var directory = new TestDirectory();
        var target = new SqlServerTarget("nowhere.invalid", "shop", SqlSignIn.FromAccessTokenProvider(_ => Task.FromResult(" ")));
        var sqlPackage = new SqlPackage(new SqlPackageSettings(), TextWriter.Null, new StandInRunner((_, _) => throw new InvalidOperationException()));

        var failure = await Assert.ThrowsAsync<SqlDeploymentException>(() => sqlPackage.PublishAsync(
            "shop.dacpac", "test.publish.xml", target, [], Path.Combine(directory.FullName, "publish.log"), TestContext.Current.CancellationToken));

        Assert.Contains("access token", failure.Message, StringComparison.Ordinal);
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
    [InlineData(false)]
    [InlineData(true)]
    public async Task A_run_canceled_after_it_starts_leaves_no_verdict_from_the_run_before_it(bool upgradeCheck)
    {
        using var directory = new TestDirectory();
        await directory.WriteAsync("verdict.json", "{}");
        await directory.WriteAsync("publish-script.sql", "print 'reviewed';");
        // It records a publish that landed, so only another publish may delete it.
        await directory.WriteAsync("journal-row.sql", "print 'record';");
        using var cancellation = new CancellationTokenSource();
        var deployer = new SqlDeployer(new SqlDeploymentSettings(), null, new StandInRunner(async (command, token) =>
        {
            await cancellation.CancelAsync();
            token.ThrowIfCancellationRequested();
            return new ProcessTextResult(command.Program, 0, []);
        }));
        var signIn = SqlSignIn.FromConnectionString("Integrated Security=true");

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => upgradeCheck
            ? deployer.CheckUpgradeAsync(
                new UpgradeCheckRequest { DatabaseId = "shop", Environment = "test", Server = "nowhere.invalid", SignIn = signIn, DacpacPath = "shop.dacpac", OutputDirectory = directory.FullName },
                cancellation.Token)
            : deployer.ReportAsync(
                new ReportRequest { DatabaseId = "shop", Environment = "test", Target = new SqlServerTarget("nowhere.invalid", "shop", signIn), DacpacPath = "shop.dacpac", OutputDirectory = directory.FullName },
                cancellation.Token));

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
            DatabaseId = "shop",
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

    private static string ResponsePath(ProcessCommand command) => command.Arguments.Single(argument => argument is ['@', ..])[1..];

    private sealed class CallbackWriter(Func<Task> callback) : StringWriter
    {
        public override Task WriteLineAsync(ReadOnlyMemory<char> buffer, CancellationToken cancellationToken = default) => callback();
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
