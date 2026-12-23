// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System;
using System.CommandLine;
using System.IO;
using System.Runtime.CompilerServices;
using System.Threading;
using System.Threading.Tasks;
using Axiotypic.CommandLine;

if (RuntimeFeature.IsDynamicCodeSupported)
{
    throw new InvalidOperationException("The program was not published with Native AOT.");
}

// The tool in the package's README, with a command that waits.
var file = new Argument<string>("file") { Description = "The file to read." };
var count = new Command("count", "Count the lines of a file.") { file };
count.SetAction(async (parsed, cancellationToken) =>
{
    var lines = 0;
    await foreach (var _ in File.ReadLinesAsync(parsed.GetRequiredValue(file), cancellationToken))
    {
        lines++;
    }

    await parsed.InvocationConfiguration.Output.WriteLineAsync($"{lines}");
    return lines > 0 ? 0 : 1;
});
var wait = new Command("wait", "Wait until it is canceled.");
wait.SetAction((_, cancellationToken) => Task.Delay(Timeout.InfiniteTimeSpan, cancellationToken));

var trace = new Option<bool>("--trace") { Description = "Show the stack trace of an unexpected error.", Recursive = true };
var root = new RootCommand("Counts what is in files.") { count, wait, trace };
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
}
finally
{
    File.Delete(path);
}

await RequireAsync(["count", path], 3, "", $"Could not find file '{path}'.");
await RequireAsync(["count"], 2, "", "Required argument 'file' missing for command: 'count'.");
await RequireAsync(["count", "@file"], 3, "", $"Could not find file '{Path.GetFullPath("@file")}'.");
await RequireAsync(["count", ""], 3, "", "counter failed: ArgumentException: *");
await RequireAsync(["count", "", "--trace"], 3, "", "counter failed: System.ArgumentException: *");
await RequireAsync(["--help"], 0, "*Counts what is in files.*", "");

using var cancellation = new CancellationTokenSource(TimeSpan.FromMilliseconds(100));
await RequireAsync(["wait"], 4, "", "Canceled.", cancellation.Token);

if (await tool.RunAsync(["--version"]) != 0)
{
    throw new InvalidOperationException("Expected the version on the console.");
}

async Task RequireAsync(string[] arguments, int exitCode, string output, string error, CancellationToken cancellationToken = default)
{
    using var outputWriter = new StringWriter();
    using var errorWriter = new StringWriter();
    var actual = await tool.RunAsync(arguments, outputWriter, errorWriter, cancellationToken);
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
