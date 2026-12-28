#!/usr/bin/env -S dotnet --
#:project ../../src/Axiotypic.CommandLine/Axiotypic.CommandLine.csproj
// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.CommandLine;
using Axiotypic.CommandLine;

var file = new Argument<string>("file") { Description = "The file to read." };
var counter = new ResultWriter<long> { Content = (lines, options) => options.GetContent(lines) };
var output = counter.CreateOption(OutputFormat.Text);
var count = new Command("count", "Count the lines of a file.") { file, output };
count.SetAction(async (parsed, cancellationToken) =>
{
    var input = File.ReadLinesAsync(parsed.GetRequiredValue(file), cancellationToken);
    var lines = await input.LongCountAsync(cancellationToken).ConfigureAwait(false);
    await counter.WriteAsync(lines, parsed.GetRequiredValue(output), parsed.InvocationConfiguration.Output, cancellationToken).ConfigureAwait(false);
    return lines > 0 ? 0 : 1;
});

var trace = new Option<bool>("--trace") { Description = "Show the stack trace of an unexpected error.", Recursive = true };
return await new CommandLineRunner(new RootCommand("Counts what is in files.") { count, trace })
{
    ParseErrorExitCode = 2,
    FailureExitCode = 3,
    CancellationExitCode = 4,
    IsExpected = exception => exception is FileNotFoundException,
    ShowsStackTrace = parsed => parsed.GetValue(trace),
}.RunAsync(args).ConfigureAwait(false);
