// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System;
using System.CommandLine;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Threading;
using System.Threading.Tasks;
using Axiotypic.CommandLine;
using Axiotypic.Content;

if (RuntimeFeature.IsDynamicCodeSupported)
{
    throw new InvalidOperationException("The program was not published with Native AOT.");
}

// The two tools in the package's README as one, with a command that waits.
var file = new Argument<string>("file") { Description = "The file to read." };
var counter = new ResultWriter<long> { Content = (lines, options) => options.GetContent(lines) };
var output = counter.CreateOption(OutputFormat.Text);
var count = new Command("count", "Count the lines of a file.") { file, output };
count.SetAction(async (parsed, cancellationToken) =>
{
    var input = File.ReadLinesAsync(parsed.GetRequiredValue(file), cancellationToken);
    var lines = await input.LongCountAsync(cancellationToken);
    await counter.WriteAsync(lines, parsed.GetRequiredValue(output), parsed.InvocationConfiguration.Output, cancellationToken);
    return lines > 0 ? 0 : 1;
});

var results = new ResultWriter<FileCount[]>
{
    Content = (counts, options) => RichContent.Create(new TableBlock(
        TableBlock.Create(options, counts, new("File", count => count.File), new("Lines", count => count.Lines)))
    {
        Notes = [options.Text($"{counts.Sum(count => count.Lines)} lines in all")],
        EmptyText = "There are no files.",
    }),
    Json = CounterJson.Default.FileCountArray,
    Files = SavedFiles.Never,
};
var sentences = new ResultWriter<FileCount[]>
{
    Content = (counts, options) => ResultContent.Lines(
        counts.Select(count => options.Text($"{count.File} has {count.Lines} lines"))),
    Json = results.Json,
};

var files = new Argument<string[]>("files") { Description = "The files to read." };
var asLines = new Option<bool>("--sentences") { Description = "Write one sentence per file." };
var format = results.CreateOption(OutputFormat.Text);
var list = new Command("list", "List files and how many lines they have.") { files, asLines, format };
list.SetAction(async (parsed, cancellationToken) =>
{
    var paths = parsed.GetRequiredValue(files);
    var counts = new FileCount[paths.Length];
    for (var i = 0; i < paths.Length; i++)
    {
        var input = File.ReadLinesAsync(paths[i], cancellationToken);
        counts[i] = new FileCount(paths[i], await input.LongCountAsync(cancellationToken));
    }

    var writer = parsed.GetValue(asLines) ? sentences : results;
    await writer.WriteAsync(counts, parsed.GetRequiredValue(format), parsed.InvocationConfiguration.Output, cancellationToken);
});

var wait = new Command("wait", "Wait until it is canceled.");
wait.SetAction((_, cancellationToken) => Task.Delay(Timeout.InfiniteTimeSpan, cancellationToken));

var progress = new Command("progress");
progress.SetAction(async (parsed, _) =>
{
    await using var display = ProgressDisplay.Start(parsed, () => [new ProgressStep("Files", 1, 2)], writeToLog: false);
    display.WriteLine("One file left.");
});

var copy = new Command("copy");
copy.SetAction(parsed =>
{
    var counter = new ProgressCounter("Files", 2);
    using (var display = ProgressDisplay.StartCounter(parsed, counter, writeToLog: false))
    {
        counter.Increment();
        ((IProgress<long>)counter).Report(2);
        display.WriteLine("Copied the files.");
    }

    parsed.InvocationConfiguration.Output.WriteLine(counter.Read().Completed);
});

var yes = new Option<bool>("--yes");
var clean = new Command("clean") { yes };
clean.SetAction(async (parsed, token) =>
{
    if (!await Confirmation.AskAsync(parsed, "Delete the cache?", yes, cancellationToken: token))
    {
        return 2;
    }

    return 0;
});

// Each call form of the two overloads, from the package.
var policy = new Option<NonInteractiveConfirmationHandling?>("--policy");
var allow = new Option<bool>("--allow");
var ask = new Command("ask") { yes, policy, allow };
ask.SetAction(async (parsed, token) => await (parsed.GetValue(policy) is { } chosen
    ? Confirmation.AskAsync(parsed, "Proceed?", yes, nonInteractive: chosen, cancellationToken: token)
    : parsed.GetValue(allow) ? Confirmation.AskAsync(parsed, "Proceed?", yes, allowNonInteractive: true, token)
    : Confirmation.AskAsync(parsed, "Proceed?", yes, default, token)) ? 0 : 2);

var trace = new Option<bool>("--trace") { Description = "Show the stack trace of an unexpected error.", Recursive = true };
var root = new RootCommand("Counts what is in files.") { count, list, wait, trace, progress, copy, clean, ask };
root.HelpName = "counter";
var tool = new CommandLineRunner(root)
{
    ParseErrorExitCode = 2,
    FailureExitCode = 3,
    CancellationExitCode = 4,
    IsExpected = exception => exception is FileNotFoundException,
    ShowsStackTrace = parsed => parsed.GetValue(trace),
};

var path = Path.GetTempFileName();
try
{
    await RequireAsync(["count", path], 1, "0", "");
    await File.WriteAllTextAsync(path, "one\ntwo\n");
    await RequireAsync(["count", path], 0, "2", "");
    await RequireAsync(["count", path, "-o", "markdown"], 0, "2", "");
    await RequireAsync(["count", path, "--output", "html"], 0, "*<p>2</p>*", "");
    await RequireAsync(["list", path, "--sentences", "--output", "text"], 0, $"{path} has 2 lines", "");
    await RequireAsync(["list", path, "-o", "json"], 0, $$"""[{"file":{{JsonSerializer.Serialize(path, CounterJson.Default.String)}},"lines":2}]""", "");
    await RequireAsync(["list", path], 0, string.Join(
        Environment.NewLine, $"{"File".PadRight(path.Length)}  Lines", $"{new string('-', path.Length)}  -----", $"{path}      2", "", "2 lines in all"), "");
}
finally
{
    File.Delete(path);
}

await RequireAsync(["progress"], 0, "", "One file left.");
await RequireAsync(["copy"], 0, "2", "Copied the files.");
await RequireAsync(["clean", "--yes"], 0, "", "");
const string CannotAsk = "Cannot ask for confirmation without a terminal. Pass --yes to proceed.";
await RequireAsync(["ask"], 3, "", CannotAsk);
await RequireAsync(["ask", "--allow"], 0, "", "");
await RequireAsync(["ask", "--policy", "RequireExplicitYes"], 3, "", CannotAsk);
await RequireAsync(["ask", "--policy", "Decline"], 2, "", "");
await RequireAsync(["ask", "--policy", "AssumeYes"], 0, "", "");
await RequireAsync(["ask", "--policy", "AssumeYes"], 2, "", "Proceed? [y/N]", answers: "no\n");
await RequireAsync(["clean"], 0, "", "Delete the cache? [y/N]", answers: "yes\n");
await RequireAsync(["list"], 0, "There are no files.*", "");
await RequireAsync(["list", "-o", "csv"], 2, "", "Argument 'csv' not recognized. Must be one of:*");
await RequireAsync(["count", path], 3, "", $"Could not find file '{path}'.");
await RequireAsync(["count"], 2, "", "Required argument 'file' missing for command: 'count'.");
await RequireAsync(["count", "@file"], 3, "", $"Could not find file '{Path.GetFullPath("@file")}'.");
await RequireAsync(["count", ""], 3, "", "counter failed: ArgumentException: *");
await RequireAsync(["count", "", "--trace"], 3, "", "counter failed: System.ArgumentException: *");
await RequireAsync(["--help"], 0, "*Counts what is in files.*", "");

using var cancellation = new CancellationTokenSource(TimeSpan.FromMilliseconds(100));
await RequireAsync(["wait"], 4, "", "Canceled.", cancellation.Token);

// The same tool on the console, without a token and with one.
if (await tool.RunAsync(["--version"]) != 0
    || await tool.RunAsync(["--version"], CancellationToken.None) != 0
    || await tool.RunAsync(["wait"], cancellationToken: cancellation.Token) != 4)
{
    throw new InvalidOperationException("Expected the version on the console twice, and then a cancellation.");
}

async Task RequireAsync(string[] arguments, int exitCode, string output, string error, CancellationToken cancellationToken = default, string? answers = null)
{
    using var outputWriter = new StringWriter();
    using var errorWriter = new StringWriter();
    using var input = answers is null ? null : new StringReader(answers);
    var actual = await (input is null ? tool.RunAsync(arguments, outputWriter, errorWriter, cancellationToken)
        : tool.RunAsync(arguments, input, outputWriter, errorWriter, cancellationToken));
    if (actual != exitCode || !Matches(outputWriter, output) || !Matches(errorWriter, error))
    {
        throw new InvalidOperationException(
            $"'{string.Join(' ', arguments)}' gave {actual}, the output '{outputWriter}' and the error '{errorWriter}'. Expected {exitCode}, '{output}' and '{error}'.");
    }
}

static bool Matches(StringWriter writer, string pattern)
{
    var text = writer.ToString().Trim();
    var expected = pattern.Trim('*');
    return pattern.StartsWith('*') ? text.Contains(expected, StringComparison.Ordinal)
        : pattern.EndsWith('*') ? text.StartsWith(expected, StringComparison.Ordinal)
        : text == expected;
}

internal sealed record FileCount(string File, long Lines);

[JsonSourceGenerationOptions(JsonSerializerDefaults.Web)]
[JsonSerializable(typeof(FileCount[]))]
internal sealed partial class CounterJson : JsonSerializerContext;
