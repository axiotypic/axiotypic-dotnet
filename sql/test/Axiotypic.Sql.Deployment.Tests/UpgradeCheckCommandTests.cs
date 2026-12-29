// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.CommandLine;
using Axiotypic.CommandLine;
using Axiotypic.Sql.Deployment.Tool;

namespace Axiotypic.Sql.Deployment.Tests;

/// <summary>Runs the command with a stand-in for the operation that touches the server.</summary>
public sealed class UpgradeCheckCommandTests
{
    private static readonly string[] s_arguments =
    [
        "upgrade-check", "--database", "shop", "--environment", "test", "--server", "localhost",
        "--dacpac", "shop.dacpac", "--azure-cli",
    ];

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task A_redirected_check_runs_without_a_question_even_without_yes(bool yes)
    {
        var server = new Server();
        using var output = new StringWriter();
        using var error = new StringWriter();
        var exitCode = await Tool(server).RunAsync(yes ? [.. s_arguments, "--yes"] : s_arguments,
            output, error, TestContext.Current.CancellationToken);

        Assert.Equal(0, exitCode);
        Assert.Equal(new VerdictTarget("localhost", "shop-upgrade-check"), Assert.Single(server.Targets));
        Assert.Empty(error.ToString());
        Assert.StartsWith("shop (test): upgrade-check permitted", output.ToString(), StringComparison.Ordinal);
        Assert.DoesNotContain("Drop and recreate", output.ToString(), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("--yes=false")]
    [InlineData("--yes", "false")]
    public async Task An_explicit_false_stops_a_redirected_check_without_touching_the_server(params string[] answer)
    {
        var server = new Server();
        using var output = new StringWriter();
        using var error = new StringWriter();

        Assert.Equal(2, await Tool(server).RunAsync([.. s_arguments, .. answer], output, error, TestContext.Current.CancellationToken));
        Assert.Empty(server.Targets);
        Assert.Empty(output.ToString());
        Assert.Empty(error.ToString());
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task The_question_names_the_server_and_the_database_with_the_configured_suffix(bool answer)
    {
        using var directory = new TestDirectory();
        var settings = await directory.WriteAsync("settings.json", """{ "upgradeCheck": { "databaseSuffix": "_scratch" } }""");
        var server = new Server();
        string? question = null;
        var tool = Tool(server, (text, _) =>
        {
            question = text;
            return Task.FromResult(answer);
        });
        using var output = new StringWriter();
        using var error = new StringWriter();
        var exitCode = await tool.RunAsync([.. s_arguments, "--settings", settings], output, error, TestContext.Current.CancellationToken);

        Assert.Equal("Drop and recreate database 'shop_scratch' on server 'localhost'?", question);
        Assert.Empty(error.ToString());
        if (answer)
        {
            Assert.Equal(0, exitCode);
            Assert.Equal(new VerdictTarget("localhost", "shop_scratch"), Assert.Single(server.Targets));
            Assert.DoesNotContain("Drop and recreate", output.ToString(), StringComparison.Ordinal);
        }
        else
        {
            Assert.Equal(2, exitCode);
            Assert.Empty(server.Targets);
            Assert.Empty(output.ToString());
        }
    }

    [Fact]
    public async Task Cancellation_takes_precedence_over_a_yes_that_arrives_at_the_same_time()
    {
        var server = new Server();
        using var cancellation = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        var tool = Tool(server, async (_, _) =>
        {
            await cancellation.CancelAsync();
            return true;
        });
        using var output = new StringWriter();
        using var error = new StringWriter();

        Assert.Equal(2, await tool.RunAsync(s_arguments, output, error, cancellation.Token));
        Assert.Empty(server.Targets);
        Assert.Empty(output.ToString());
        Assert.Contains("Canceled.", error.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Canceling_while_the_question_waits_exits_2_without_touching_the_server()
    {
        var server = new Server();
        using var cancellation = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        string? question = null;
        var tool = Tool(server, async (text, token) =>
        {
            question = text;
            // No answer ever arrives. Only the command's token should stop the wait.
            var answer = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            var waiting = answer.Task.WaitAsync(TimeSpan.FromSeconds(10), token);
            await cancellation.CancelAsync();
            return await waiting;
        });
        using var output = new StringWriter();
        using var error = new StringWriter();

        Assert.Equal(2, await tool.RunAsync(s_arguments, output, error, cancellation.Token));
        Assert.Equal("Drop and recreate database 'shop-upgrade-check' on server 'localhost'?", question);
        Assert.Empty(server.Targets);
        Assert.Empty(output.ToString());
        Assert.Contains("Canceled.", error.ToString(), StringComparison.Ordinal);
    }

    private static CommandLineRunner Tool(Server server, Func<string, CancellationToken, Task<bool>>? ask = null) =>
        new(new RootCommand { UpgradeCheckCommand.Create(server.CheckAsync, ask) })
        {
            ParseErrorExitCode = ExitCodes.Failed,
            FailureExitCode = ExitCodes.Failed,
            CancellationExitCode = ExitCodes.Failed,
        };

    private sealed class Server
    {
        public List<VerdictTarget> Targets { get; } = [];

        public Task<DeploymentVerdict> CheckAsync(SqlDeploymentSettings settings, UpgradeCheckRequest request, TextWriter log, CancellationToken token)
        {
            var target = new VerdictTarget(request.Server, request.Database + settings.UpgradeCheck.DatabaseSuffix);
            Targets.Add(target);
            return Task.FromResult(new DeploymentVerdict
            {
                Command = "upgrade-check",
                Outcome = DeploymentOutcome.Permitted,
                Database = request.Database,
                Environment = request.Environment,
                Target = target,
            });
        }
    }
}
