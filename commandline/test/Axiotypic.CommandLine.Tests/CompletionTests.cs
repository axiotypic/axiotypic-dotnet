// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.CommandLine;
using System.CommandLine.Completions;
using Axiotypic.Content;

namespace Axiotypic.CommandLine.Tests;

public sealed class CompletionTests
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Completion_offers_commands_options_and_values_without_running_the_command(bool allowsResponseFiles)
    {
        var ran = false;
        var writer = new ResultWriter<string> { Content = (text, _) => RichContent.Create(new ParagraphBlock(text)) };
        var city = new Option<string>("--city");
        city.CompletionSources.Add(_ => [new CompletionItem("Austin"), new CompletionItem("Albany")]);
        var work = new Command("work") { writer.CreateOption(OutputFormat.Text), city };
        work.SetAction(_ => ran = true);
        var runner = new CommandLineRunner(new RootCommand { work })
        {
            ParseErrorExitCode = 64,
            FailureExitCode = 70,
            CancellationExitCode = 75,
            AllowsResponseFiles = allowsResponseFiles,
        };

        Assert.Equal(["work"], await CompleteAsync("wo"));
        Assert.Equal(["--output"], await CompleteAsync("work --ou"));
        Assert.Equal(["html", "markdown", "text"], await CompleteAsync("work --output "));
        Assert.Equal(["markdown"], await CompleteAsync("work --output ma"));
        Assert.Equal(["Albany", "Austin"], await CompleteAsync("work --city A"));
        Assert.False(ran);

        async Task<string[]> CompleteAsync(string line)
        {
            using var output = new StringWriter();
            using var error = new StringWriter();
            // The shell passes the cursor position and the entire line after the executable as one argument.
            string[] args = [FormattableString.Invariant($"[suggest:{line.Length}]"), line];
            Assert.Equal(0, await runner.RunAsync(args, output, error, TestContext.Current.CancellationToken));
            Assert.Empty(error.ToString());
            return output.ToString().Split(Environment.NewLine, StringSplitOptions.RemoveEmptyEntries);
        }
    }
}
