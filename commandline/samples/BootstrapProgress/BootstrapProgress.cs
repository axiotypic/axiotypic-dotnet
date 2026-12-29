#!/usr/bin/env -S dotnet --
#:project ../../src/Axiotypic.CommandLine/Axiotypic.CommandLine.csproj
#:project ../../../numerics/src/Axiotypic.Statistics/Axiotypic.Statistics.csproj
// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.CommandLine;
using Axiotypic.CommandLine;
using Axiotypic.Statistics;

var iterations = new Argument<int>("iterations")
{
    Description = "Number of bootstrap replicates, from 2 to 1000000.",
    DefaultValueFactory = _ => 99,
};
var writer = new ResultWriter<BootstrapResult>
{
    Content = (result, options) =>
        options.GetContent(options.Text($"Mean {result.Estimate}. 95% interval [{result.Lower}, {result.Upper}].")),
};
var root = new RootCommand("Find a bootstrap interval for the mean of the numbers 1 to 1000.") { iterations };
root.SetAction(async (parsed, cancellationToken) =>
{
    var count = parsed.GetRequiredValue(iterations);
    if (count is < 2 or > 1_000_000)
    {
        throw new ArgumentException("Choose from 2 to 1000000 replicates.");
    }

    var sample = Enumerable.Range(1, 1000).Select(i => (double)i).ToArray();
    var progress = new ResamplingProgress();
    var display = ProgressDisplay.Start(parsed, () =>
    {
        var counts = progress.Read();
        return [new ProgressStep("Replicates", counts.CompletedReplicates, counts.TotalReplicates)];
    });
    await using (display.ConfigureAwait(false))
    {
        var result = Bootstrap.ConfidenceInterval(sample, Stats.Mean, progress, count, seed: 811,
            maxDegreeOfParallelism: -1, cancellationToken: cancellationToken);
        await writer.WriteAsync(result, OutputFormat.Text, parsed.InvocationConfiguration.Output, cancellationToken).ConfigureAwait(false);
    }
});

return await new CommandLineRunner(root)
{
    ParseErrorExitCode = 2,
    FailureExitCode = 3,
    CancellationExitCode = 4,
    IsExpected = exception => exception is ArgumentException,
}.RunAsync(args).ConfigureAwait(false);
