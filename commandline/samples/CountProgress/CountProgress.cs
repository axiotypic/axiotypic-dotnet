#!/usr/bin/env -S dotnet --
#:project ../../src/Axiotypic.CommandLine/Axiotypic.CommandLine.csproj
// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.CommandLine;
using Axiotypic.CommandLine;

var limit = new Option<int>("--limit")
{
    Description = "The last number to check, from 2 to 100000000.",
    DefaultValueFactory = _ => 10_000,
    Recursive = true,
};
limit.Validators.Add(result =>
{
    if (result.GetValueOrDefault<int>() is < 2 or > 100_000_000)
    {
        result.AddError("Choose a limit from 2 to 100000000.");
    }
});

// The loop finishes one number at a time, so it adds to the count.
var root = new RootCommand("Counts prime numbers in an ordinary loop and shows how far it is.") { limit };
root.SetAction(parsed =>
{
    var last = parsed.GetRequiredValue(limit);
    var numbers = new ProgressCounter("Numbers", last);
    var primes = 0;
    using (ProgressDisplay.StartCounter(parsed, numbers))
    {
        for (var number = 1; number <= last; number++)
        {
            primes += IsPrime(number) ? 1 : 0;
            numbers.Increment();
        }
    }

    parsed.InvocationConfiguration.Output.WriteLine($"{primes} primes");
    return 0;
});

// The method knows how many numbers it has checked, so it reports the whole count.
var method = new Command("method", "Count in a method that takes IProgress<long>.");
root.Add(method);
method.SetAction(async (parsed, cancellationToken) =>
{
    var last = parsed.GetRequiredValue(limit);
    var numbers = new ProgressCounter("Numbers", last);
    int primes;
    using (ProgressDisplay.StartCounter(parsed, numbers))
    {
        primes = CountPrimes(1, last, numbers, cancellationToken);
    }

    await parsed.InvocationConfiguration.Output.WriteLineAsync($"{primes} primes".AsMemory(), cancellationToken).ConfigureAwait(false);
});

// Each half has a counter and a row of its own. The display reads both at once.
var halves = new Command("halves", "Count in two halves at the same time.");
root.Add(halves);
halves.SetAction(async (parsed, cancellationToken) =>
{
    var last = parsed.GetRequiredValue(limit);
    var middle = last / 2;
    var low = new ProgressCounter("Lower half", middle);
    var high = new ProgressCounter("Upper half", last - middle);
    int[] primes;
    using (ProgressDisplay.Start(parsed, () => [low.Read(), high.Read()]))
    {
        primes = await Task.WhenAll(
            Task.Run(() => CountPrimes(1, middle, low, cancellationToken), cancellationToken),
            Task.Run(() => CountPrimes(middle + 1, last, high, cancellationToken), cancellationToken)).ConfigureAwait(false);
    }

    await parsed.InvocationConfiguration.Output.WriteLineAsync($"{primes.Sum()} primes".AsMemory(), cancellationToken).ConfigureAwait(false);
});

return await new CommandLineRunner(root)
{
    ParseErrorExitCode = 2,
    FailureExitCode = 3,
    CancellationExitCode = 4,
}.RunAsync(args).ConfigureAwait(false);

// This needs nothing from the package. Any caller can pass its own IProgress<long>, or none.
static int CountPrimes(int first, int last, IProgress<long>? progress, CancellationToken cancellationToken)
{
    var primes = 0;
    for (var number = first; number <= last; number++)
    {
        primes += IsPrime(number) ? 1 : 0;
        var checkedNumbers = number - first + 1;
        if (checkedNumbers % 1000 == 0 || number == last)
        {
            cancellationToken.ThrowIfCancellationRequested();
            progress?.Report(checkedNumbers);
        }
    }

    return primes;
}

static bool IsPrime(int number)
{
    for (var divisor = 2; divisor <= number / divisor; divisor++)
    {
        if (number % divisor == 0)
        {
            return false;
        }
    }

    return number > 1;
}
