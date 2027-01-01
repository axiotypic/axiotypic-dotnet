# Show progress from a loop, a method or several parts

Count the prime numbers up to a limit in three ways. All of them print the same result and show on standard error how
many numbers they have checked. The default limit is 10,000.

| Command | How the count changes |
| --- | --- |
| `loop` | An ordinary loop calls `Increment()` after each number. |
| `method` | A method that takes `IProgress<long>` calls `Report` with how many numbers it has checked since the start. |
| `halves` | Two tasks each have a counter. The display reads both and shows a row for each. |

From the repository root, run [CountProgress.cs](CountProgress.cs) or [CountProgress.fsx](CountProgress.fsx) with the
.NET SDK.

```shell
dotnet run --file commandline/samples/CountProgress/CountProgress.cs -c Release -- loop
dotnet fsi commandline/samples/CountProgress/CountProgress.fsx loop
```

Both write the same result to standard output.

```text
1229 primes
```

A run this short ends before the first update. Try a higher limit and save the result to a file. The counts still go to
the terminal through standard error.

```shell
dotnet run --file commandline/samples/CountProgress/CountProgress.cs -c Release -- halves 20000000 > primes.txt
```

Ctrl+C cancels `method` and `halves`, which pass on the token that their actions get. The action of `loop` is
synchronous and gets no token, so Ctrl+C ends the whole program at once. See
[Show progress](../../src/Axiotypic.CommandLine/README.md#show-progress) for log output and how to write a message
while the display is running.
