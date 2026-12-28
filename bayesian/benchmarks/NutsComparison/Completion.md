# Await recorded sampling and inspect progress

**Offer a separate monitor on the synchronous recorded call.** Both C# and F# callers can schedule the fit, read
progress while it runs and await the task they already own. A run object saves the caller a few lines but commits
the library to a scheduler, a policy for copying inputs and a second way to report a stop before the work starts.
The [public monitor](../../Sampling.md#follow-a-recorded-fit) reports phases and counts.
The alternative run object remains internal.

## What the application owns

The application creates one `SamplingProgress` per fit. It passes a token to the sampler and keeps the
cancellation source until the task ends. A display timer can call `read` as often as needed. The application can
use its own worker queue or call the sampler directly if it already runs on a worker.

In C#, the [scheduling helper](CompletionTrial.cs) copies the starts before it queues the synchronous call.

```csharp
var monitor = new SamplingProgress(options.Chains);
var completion = CompletionTrial.Schedule(target, options, monitor, starts, token);
Func<SamplingSnapshot> read = monitor.Read;
SamplingRun result = await completion;
```

The [F# trial](../../test/Axiotypic.Statistics.Bayesian.FSharp.Tests/SamplingOperationTests.fs) does the same in a task expression.

```fsharp
let monitor = SamplingProgress(options.Chains)
let owned = Array.map Array.copy starts
let sample () = NutsSampler.SampleRecorded(target, options, owned, monitor, token)
let completion = task { return! Task.Run(sample, CancellationToken.None) }
let read = monitor.Read
let! result = completion
```

The sampler copies starting positions on entry. If the caller can change them while the job waits, the application
must first copy the outer array and every vector. Both examples do so before returning the task. The caller can then
reuse the originals. Keep the target available until completion. It must support concurrent calls with several workers.

The examples pass `CancellationToken.None` to the queue so the sampler always gets to set the final status. They pass
the caller's token to the sampler. If the caller cancels while the job waits, the task can stay pending until a worker
picks it up. Passing the token only to the queue can leave a monitor waiting forever or let a running fit continue.

The alternative [run object](../../src/Axiotypic.Statistics.Bayesian/Sampling/SamplingOperation.cs) owns those choices.
In both languages, call `SamplingOperation.Start(target, options, starts, token)`, poll `ReadProgress()` and await
`Completion`. It returns a canceled task immediately for an already canceled token. Otherwise it copies the starts,
passes the token to both queue and sampler and sets the final status itself if the queue skips the delegate.

## What completion means

Each chain starts in `Waiting`. A worker reports completed warm-up transitions and retained draws separately.
It publishes on phase changes, every 32 transitions by default and at [other checkpoints](Progress.md#what-a-reader-sees).
A reader gets the latest immutable value for each chain. It can miss updates, and two chains can advance between
reads. The sampler never queues missed updates. Progress contains no starting values or draws and stays out of replay.

Wait for completion before releasing the target or any other input still in use. A cancellation request alone gives
no such guarantee. The sampler waits for all workers before publishing a final status.

| Outcome | What the caller gets | Last snapshot |
| --- | --- | --- |
| Success | A successful `SamplingRun` | `Completed` with all warm-up and retained counts |
| Rejected start | A failed run with the attempted start and no sample | `Failed` with chains still waiting |
| Worker failure | A failed run with the error and record, without a sample | `Failed` with the last published counts |
| Cancellation | `OperationCanceledException` with the caller's token and no run | `Canceled` with the last published counts |

Counts can lag a stop. In the [C# tests](../../test/Axiotypic.Statistics.Bayesian.Tests/Sampling/SamplingOperationTests.cs),
a stop during transition 33 leaves 32 warm-up transitions visible. A stop during transition 45 leaves 40 warm-up
transitions and four retained draws. The other chain still waits for the sole worker.

With two workers, a test holds a target evaluation open while the caller cancels. The monitor stays in `Running`
and the task stays incomplete until the test releases that evaluation. The tests check that no evaluation remains
active on return, including when the target throws.

A count predicts neither time left nor convergence. Only the [internal trial](Progress.md#provisional-agreement)
computes provisional agreement statistics. The public monitor does not inspect draw values.

## Reproduce the comparison

Run from the repository root with the default Release JIT settings.

```shell
dotnet run --file bayesian/benchmarks/NutsComparison/Run.cs -c Release -- --completion
```

The [measurements](completion-counts.jsonl) used .NET SDK 11.0.101, runtime 11.0.1 and macOS on Arm64 with 16 logical
processors. We fit [two independent normals and a pooled radon regression](Targets.cs). Each fit used two chains,
zero starting vectors, 500 warm-up transitions and 1,000 retained draws per chain, with target acceptance 0.8.
We limited each fit to one or two workers. For each model and limit, we warmed all four paths with seeds 84599 and
84600. We then rotated which path ran first over seeds 84601 through 84608.

The control calls `SampleRecorded`. Direct adds the monitor to the synchronous call. Scheduled uses the C# helper.
Operation uses the run object. Each group of four matched on positions, diagnostics, tuning and every saved record
byte. None of the 128 measured fits had a retained divergence or reached the depth limit. The C# tests also compare
slow polling and no polling with the control at both worker limits.

### Cost of the public monitor

The table compares the original synchronous call with the same call given a fresh monitor. Each time is a median
over eight seeds. The extra bytes are the median paired difference in process allocation. Timings include monitor
creation and exclude the final read. Separate runs requested cancellation on target evaluation 64. The stop time
includes all active workers returning and the caller catching the exception.

| Target | Workers | Control (ms) | Monitor (ms) | Extra bytes | Control stop (µs) | Monitor stop (µs) |
| --- | ---: | ---: | ---: | ---: | ---: | ---: |
| Independent | 1 | 11.98 | 11.86 | 7,888 | 18.9 | 18.9 |
| Independent | 2 | 3.26 | 3.45 | 7,888 | 25.5 | 35.6 |
| Pooled radon | 1 | 239.85 | 225.54 | 7,888 | 28.9 | 26.0 |
| Pooled radon | 2 | 110.99 | 90.59 | 7,824 | 75.7 | 56.2 |

The machine ran other work. These timings do not establish a speed difference. With two workers the longest stop
for the pooled model took about 10 ms with either call. In six monitored stops and seven control stops a second
worker entered at least one evaluation after the request. With one worker no later evaluation started.

### Original comparison with the internal monitor

The [original measurements](completion.jsonl) used the same targets and settings with the internal monitor that
also tracked agreement. To repeat that version, use the [original driver and sampler][original]. The current
driver uses the public monitor and measures stops for all four paths.

#### Time and allocation

Median elapsed time in milliseconds includes monitor setup, any copies, dispatch and the wait for completion.
We checked results and read the final snapshot outside the timed section.

| Target | Workers | Control | Direct | Scheduled | Operation |
| --- | ---: | ---: | ---: | ---: | ---: |
| Independent | 1 | 7.92 | 7.65 | 49.16 | 32.18 |
| Independent | 2 | 16.68 | 13.92 | 15.55 | 14.22 |
| Pooled radon | 1 | 529.76 | 653.80 | 572.36 | 618.30 |
| Pooled radon | 2 | 308.73 | 330.75 | 282.32 | 295.12 |

The machine also ran other work. For the independent normals with one worker, Scheduled ranged from 6.92 to
150.30 ms and Operation from 6.85 to 57.21 ms. Eight trials with that spread give little basis for ranking the two.

For each seed, subtract the control's allocated bytes from each other fit. The table gives the median difference
in bytes. `GC.GetTotalAllocatedBytes(precise: true)` counts the whole process, so these differences include other
runtime activity. Both queued designs added about 12 KB per fit, most of which the direct monitor also incurred.

| Target | Workers | Direct | Scheduled | Operation |
| --- | ---: | ---: | ---: | ---: |
| Independent | 1 | 11136 | 12120 | 11896 |
| Independent | 2 | 11112 | 11984 | 11976 |
| Pooled radon | 1 | 11064 | 11896 | 11752 |
| Pooled radon | 2 | 11128 | 12032 | 11836 |

#### Time to start and stop

We ran two more fits per group, one per queued design, and alternated their order. A wrapper around the target
requested cancellation on evaluation 64. We measured these runs separately because the wrapper can change how
the sampler assigns spare workers. Each row combines 16 trials across the two targets.

Launch time runs from the call to the first request for the target's dimension. It includes copying and dispatch.
Stop time runs from the cancellation request until the caller observes the exception. It includes waiting for
workers and resuming the caller. All times below are in microseconds.

| Design | Workers | Median launch | Median stop | Longest stop |
| --- | ---: | ---: | ---: | ---: |
| Scheduled | 1 | 9.50 | 59.05 | 4780.1 |
| Scheduled | 2 | 10.75 | 89.95 | 10285.0 |
| Operation | 1 | 11.15 | 66.25 | 9247.6 |
| Operation | 2 | 10.80 | 100.25 | 10389.1 |

In one of 64 stops, a second worker entered an evaluation with the token already canceled. A worker can pass its
check just before another requests a stop. The sampler must wait for an evaluation already in progress. These
observations give no upper bound on how long that can take for a caller's target.

[original]: https://github.com/axiotypic/axiotypic-dotnet/tree/9fc88894841cccd28246f797591e1f524793cbdf9cf4ce950b4b49bacdcc662d/bayesian/benchmarks/NutsComparison
