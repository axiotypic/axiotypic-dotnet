# Following a batch of Bayesian refits

**Keep the callback and defer a public monitor.** A display that needs only the current state can use one slot
per scheduled unit. An audit log can keep every event. The [prototype](Latest.cs) lets a display stop reading
while the batch finishes. It needs no change to either refit API.

The publisher still takes the [callback lock](../../src/Axiotypic.Statistics.Bayesian/RefitJob.cs) on a worker. It stores
the immutable event in the unit's slot with `Volatile.Write`, replacing the previous reference. Only workers
compete for this lock. A reader uses `Volatile.Read` on each slot. It sees one consistent unit, seed and status
at a time. A copy can span several instants. Count the terminal states in that copy for display. Each event's
`Completed` already gives the exact batch count under the lock at publication. Never sum those counts.

A public monitor would save callers from preparing the schedule and could avoid the callback lock. Consider that
option if many workers contend for the lock even with a short callback, or if callers cannot reliably match units
to slots. These four-unit batches with up to two workers give little evidence about that case.

## Use from an application

For a progress display, take the warned units in score order. A unit key can be negative. Compute its seed
from its position in the original score, even when earlier units need no refit. The following sketch uses the
internal example types in this directory. The application refreshes its display about every 100 ms.

```csharp
var schedule = Enumerable.Range(0, score.Pointwise.Count)
    .Where(i => score.Pointwise[i].HasWarning)
    .Select(i => new UnitState(score.Pointwise[i].Unit, checked(options.Seed + (ulong)i)))
    .ToArray();
var latest = new Latest(schedule);
var batch = Task.Run(() => score.RefitFlagged(options, rebuild, workers,
    progress: latest.Publish, cancellationToken: token), CancellationToken.None);

while (!batch.IsCompleted)
{
    var snapshot = latest.Read();
    Show(snapshot.Count(s => s.Finished), snapshot.Length, snapshot);
    await Task.WhenAny(batch, Task.Delay(100));
}

var report = await batch;
ShowResults(report.Score, report.Attempts);
```

Pass the token to the refit so the caller can await a partial report even if it cancels before work starts.
For `Influence`, build the slots in requested key order and use each key's original row position for its seed.
For an audit log, pass a short callback such as `events.Add` and process the events after the batch returns.
The callbacks run one at a time. Avoid doing display work inside one. If a callback throws, it gets no more events and the
report keeps the exception in `ProgressFailure`.

Use the final report to decide which results to show. A finished attempt can have failed or been canceled.
Only `Succeeded` supplies a replacement or an omitted estimate. Check the failure on any interrupted attempt.
`NotStarted` has its assigned key and seed but contributes nothing to the finished count. A live display can
miss the last update, so refresh it from the report.

## Complete calls

The [complete runs](complete.csv) used the unmodified library. Times are median milliseconds per batch.
The last column counts batches out of ten where the polling thread saw at least one active unit.

| Method | Workers | None | Events | Slow | Latest | Poll | Saw active work |
| --- | ---: | ---: | ---: | ---: | ---: | ---: | ---: |
| RefitFlagged | 1 | 4.36 | 2.85 | 125.28 | 3.24 | 12.14 | 6 |
| RefitFlagged | 2 | 12.71 | 7.97 | 48.05 | 3.37 | 12.77 | 5 |
| Influence | 1 | 4.78 | 3.62 | 120.27 | 5.60 | 8.48 | 6 |
| Influence | 2 | 8.60 | 7.94 | 68.84 | 11.86 | 7.65 | 5 |

- None passes no callback. Events appends every event to a list.
- Slow also sleeps for 2 ms on each event while holding the callback lock. Four successes publish 12 events.
  Even with two workers the callbacks cannot overlap. Sleep can last longer than requested.
- Latest publishes to the monitor with no reader during the call. Poll also wakes a separate thread on the
  first event. That thread reads a copy and waits 2 ms between reads. No worker waits for the thread.

The reader saw active work in 22 of 40 timed batches. In a separate check, [IdleReader](Trial.cs) paused the first
builders until a reader saw `Running`. The reader then released the builders and waited for the batch to return before
reading again. For both methods and both worker limits, all 12 events arrived and all four fits finished. This would
stall if the publisher waited for the reader to consume each event.

Shared machine load adds variation. The slow callback holds the lock for every sleep by construction.
The differences between the other columns do not establish which is faster. In particular, this comparison
cannot isolate the cost of taking the lock from the cost of constructing and publishing the event.

### Allocation and storage

The table gives median managed bytes allocated across the process during each complete call. It includes
event objects, list growth and copies the reader makes during measurement. It excludes setup of the original
model, the schedule, the observers and the reader thread. It also excludes the final read and verification.

| Method | Workers | None | Events | Slow | Latest | Poll |
| --- | ---: | ---: | ---: | ---: | ---: | ---: |
| RefitFlagged | 1 | 343888 | 344664 | 344664 | 344368 | 344428 |
| RefitFlagged | 2 | 342792 | 343568 | 343528 | 343272 | 343392 |
| Influence | 1 | 494416 | 495192 | 495192 | 494896 | 495524 |
| Influence | 2 | 494352 | 495128 | 495088 | 494832 | 494952 |

Latest allocated 480 more bytes than None in each pair of medians. Separately, constructing the monitor from
an existing schedule allocated 472 bytes for 4 units, 12,120 for 400 and 113,280 for 4,000 on the calling thread.
These figures include the lookup table and reference array. They exclude the supplied schedule, which the
monitor retains. Each read allocates a copy with one entry per unit. The monitor keeps at most one event
per unit, even if a reader misses every update. It keeps no queue. The list in Events retains all publications.

## Cancellation

The [stop runs](stop.csv) used a [temporary patch](stop.patch) to request cancellation at a known point.
In the fit trials, the second sampler to reach its fourth retained draw in the first chain requested the stop.
In the score trials, the second refit to evaluate its fourth held-out draw requested it. Only `RefitFlagged`
scores held-out draws. `Influence` estimates a change in the posterior mean.

Each pair gives median microseconds from requesting cancellation to the last worker leaving its loop body
and to the caller getting the report, rounded separately. The [probe](StopProbe.cs) counts every loop body
on entry and exit. It also checks that none remain active at return. The timings include the probe itself.

| Method | Stop | Workers | None | Events | Slow | Latest | Poll |
| --- | --- | ---: | ---: | ---: | ---: | ---: | ---: |
| RefitFlagged | fit | 1 | 46 / 58 | 25 / 30 | 3296 / 3338 | 40 / 49 | 54 / 67 |
| RefitFlagged | fit | 2 | 53 / 57 | 28 / 52 | 10896 / 13233 | 61 / 85 | 51 / 83 |
| RefitFlagged | score | 1 | 21 / 32 | 16 / 24 | 3069 / 3110 | 19 / 27 | 16 / 28 |
| RefitFlagged | score | 2 | 105 / 9016 | 59 / 207 | 12357 / 13608 | 64 / 4871 | 48 / 5101 |
| Influence | fit | 1 | 42 / 44 | 31 / 33 | 3022 / 3029 | 38 / 40 | 35 / 37 |
| Influence | fit | 2 | 58 / 63 | 43 / 58 | 12020 / 12829 | 57 / 70 | 58 / 63 |

All 300 calls returned after worker exit. With a limit of two workers, 141 of 150 batches had overlapping loop
bodies. The set of interrupted units depends on scheduling. The largest delay to return was 171.56 ms in
a two-worker scoring trial with no callback. These samples give no upper bound. In particular, the caller
can wait after the last refit leaves its loop body.

With one worker the first fit succeeded, the second was canceled and two never started. The monitor showed
two finished attempts out of four. A stop during fitting returned no posterior from the interrupted sampler.
A stop during scoring followed a successful fit and sampling check. Neither interrupted attempt supplied a
replacement. For `Influence`, cancellation left the omitted estimate and change absent.

## Checks and reproduction

[Batch.cs](Batch.cs) builds two examples with two chains per refit. Each refit uses one worker. The grouped
score skips position 1, so the warned keys `31, -8, 77, 2` get seeds `100, 102, 103, 104`. The influence example
requests `c, a, d, b` with seeds `7152, 7150, 7153, 7151`. These short runs use permissive sampling checks
to exercise the schedule. They do not test convergence.

The driver compares ordered keys, seeds, stream ranges, options, outcomes and sampling check decisions
against serial runs without observation. It checks pointwise replacements, total score and standard error,
full and omitted estimates and changes. A second case gives the second scheduled fit a nonfinite log density.
The driver compares the failure type and message and verifies that other results survive. It checks the
scheduled and completed counts on each recorded event and the final status in every monitor slot.

For partial runs the driver compares each success with the uninterrupted run. It checks the caller's token and records
which samplers returned a posterior. It verifies that the interrupted sampler supplies no draws to the refit and that
unsuccessful units keep the original score or lack an omitted estimate.

The run used an Apple M3 Max with 48 GiB of memory, macOS 27.3.1 Arm64, .NET SDK 11.0.101 and runtime 11.0.1.
The Release JIT used its default settings. Each process discarded three rounds per case and recorded ten,
rotating the order of the five observers. The clock starts just before the synchronous batch call and stops
at return, before joining the reader. It excludes process launch, reader startup and any application queue.
The driver uses `GC.GetTotalAllocatedBytes` for the batch and `GC.GetAllocatedBytesForCurrentThread` for
monitor construction. It never asserts a time limit.

Run from the repository root in a POSIX shell. The patch only applies to the temporary stop trial.

```sh
study=bayesian/benchmarks/RefitProgress
tmp=$(mktemp -d)
for variant in complete stop; do
    mkdir -p "$tmp/$variant/$study"
    git archive e9f2a4123264 | tar -xf - -C "$tmp/$variant"
    git archive cb1e47fa "$study" | tar -xf - -C "$tmp/$variant"
done
(cd "$tmp/stop" && git apply -) < "$study/stop.patch" || exit 1
for variant in complete stop; do
    dotnet build "$tmp/$variant/$study/Run.cs" -c Release || exit 1
done
for variant in complete stop; do
    dotnet run --no-build --file "$tmp/$variant/$study/Run.cs" -c Release -- "$variant" "$tmp/$variant.csv" || exit 1
done
```
