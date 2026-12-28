# Cancellation and progress for long computations

A user changes a query while a chart is updating. The application needs to accept the change, stop the old
calculation and draw the latest result. Moving the calculation off the user interface thread solves only the first
problem. Even one prediction can take seconds.

Keep one synchronous implementation of each calculation. Give callers a `CancellationToken` where the work can
take a long time. Let the application decide where to run it. For progress, let a caller read the latest counts while
the calculation runs. The task that the application awaits tells it when the calculation has ended.

## What the caller controls

| Question | Who decides |
| --- | --- |
| Can the caller do other work while it waits? | An interactive application can queue the whole calculation and await its task. A command line program can call the same method directly. |
| How many workers can run at once? | The host limits concurrent jobs. Each job divides its worker limit among its parts. |
| When will a stop request take effect? | The caller requests cancellation. The calculation checks the token at points where it can stop safely. |
| How far has the work gone? | Workers publish counts of finished work. A reader can skip updates and still see the latest counts. |

[Microsoft's guidance for libraries][tap] favors synchronous methods for pure computation. A task still needs a
worker while it computes. Adding an `Async` version of every overload would also force the library to choose where
to schedule work and how long to hold the inputs.

### Await a sample today

These examples take a [compiled model][compiled], sampling options and the caller's token. Compiling a mutable
model first also fixes which model the worker will sample.

```csharp
static Task<Posterior> SampleAsync(CompiledModel model, NutsOptions options, CancellationToken ct) =>
    Task.Run(() => model.Sample(options, cancellationToken: ct), ct);
```

```fsharp
open System.Threading
open System.Threading.Tasks
open Axiotypic.Bayesian

let sampleAsync (model: CompiledModel) (options: NutsOptions) (ct: CancellationToken) =
    Task.Run<Posterior>((fun () -> model.Sample(options, cancellationToken = ct)), ct)
```

The two uses of `ct` serve different purposes. [Task.Run][run] can cancel a queued call before it starts.
`Sample` checks the token while it runs. [WaitAsync][wait] lets the caller stop waiting even if the worker
continues to read inputs or write outputs. Await the original task before reusing those buffers.

A trial at [6774d256][revision] used one chain, one worker, seed 1234, 100 warm-up transitions and 500 retained
draws. The target returned `-x² / 2` and gradient `-x`. It requested cancellation on its 50th evaluation. For the
wait-only case the worker paused there until the caller observed the canceled wait.

| Where the caller passed the token | Evaluations | Outcome |
| --- | ---: | --- |
| Both calls, canceled before launch | 0 | Task canceled |
| `Task.Run` alone | 2,633 | Sample completed |
| `WaitAsync` alone | 2,633 | Wait canceled, sample completed |
| `Task.Run` and `Sample` | 50 | Task canceled with the caller's token |

Both completed samples matched the synchronous run's draws and diagnostics. This measures work after a request.
The time for one evaluation depends on the model. With several workers, other evaluations can already be in flight.

### Share the workers

Schedule the outer call once. With eight available workers a service might admit two fits of four workers each.
Keep the [worker limit for nested validation][workers]. Parallel outer folds each run the inner fits with one
worker. In [sampling][rows], chains can share spare workers with blocks of observations. Keep random streams tied
to the chain, fold or replicate number and combine results in the same order across schedules.

Keep methods that borrow spans synchronous. A span cannot be captured by a task. For background work use an
array or tensor whose owner keeps it unchanged until completion. Construct spans inside the worker. Say when a
call copies its inputs and include any copies in the memory estimate.

## Where to check for cancellation

Measure the longest stretch of work between checks. A loop over queries might check often on ordinary inputs and
still take seconds to stop on a difficult input.

### Gaussian process predictions

In Learning, [fitting][fit] accepts a token. Prediction can spend longer than the fit on a single query.
When training rows carry nearly the same information, the model can need higher precision to calculate a small
predictive variance. The first such query can evaluate every pair of training rows. Later queries reuse cached values.

One trial used the [low-noise benchmark][noise] with 300 training rows and one query at 0.05. Use inputs `i / 300`
for `i` from 0 to 299, targets `sin(2πx)`, a squared exponential kernel of variance 1 and length scale 0.2, and noise
variance 0.000001. After runs with 32 and 100 rows, fit three fresh models in one process. On Arm64 with SDK 11.0.101
and Release JIT, the first `PredictLatent` call took 2.45 to 2.94 seconds per model. The next took 72 to 148 ms.
Each pair gave the same mean and variance. The [sampling trial](#await-a-sample-today) used the same build settings.

The [prediction overloads][predict] on `ExactGaussianProcessModel` take a token for latent, observation and
joint latent predictions. They check between query blocks, between pairs of queries and during the corrections
that refine one answer. [KernelProjection][projection] passes the token to [TrainingSystem.Subtract][subtract],
which checks each training row. A kernel evaluation or linear solve can still delay a stop.

Use the [fitted model directly][gp-cancel] to pass a token. A pre-canceled call leaves the output buffers unchanged.
After work starts, an `Into` method can write part of any buffer. Discard those contents on cancellation. Concurrent
readers and later retries can still use the model and its completed training covariances.

### Regression fits and refits

The count and [mixed-model solvers][mixed] check the token during the preliminary fit, before new trials of the
objective and between inner iterations. A factorization, linear solve or quadrature calculation can finish before
the next check. Canceling a fit throws with the caller's token. A solver that reaches its iteration limit still
reports a failure to converge.

A [mixed-model bootstrap][bootstrap] simulates a response and fits two models to it. Each worker passes the token to
both fits and checks again before starting the second. The same token reaches ordinary and recorded refits, including
pairs bootstrap and deletion of one row at a time. In [permutation tests][permutations], a Gaussian solve or a count
score calculation can delay a stop. Counting a canceled replicate as a failed one would change the reported bounds on
the probability. The call waits for active workers and throws without returning partial results.

### Search and rendering

- The search for [minimal adjustment sets][sets] checks the token while exploring branches, when checking existence
  at a limit of zero and when looking for one more set. Finding an extra set gives `IsComplete = false`. Cancellation
  throws even if some sets are ready. A check of an adjustment formula can finish before the search stops.
- [Figure layout][prepare] checks before preparation and while placing and drawing marks. Preparation runs to
  completion. In a [trial with 100,000 points][plot-trial], one worker took about 1 ms to prepare the figure. A stop
  1 ms into layout took a median of 21.5 ms to take effect with a check only at the end and 1.1 ms with checks inside
  layout. [Raster rendering][render] also checks the token.
- Give each plot request its own output. At display time, check that the result belongs to the current request.
  An earlier request can finish successfully just before cancellation. Wait for its worker before reusing its buffer.

## Measure the delay

A gap between checks and the time to stop answer different questions. A request just before a check can take effect
quickly even if the preceding gap was long. Record when the caller requests a stop, when the last worker exits and
when the caller observes the outcome. Count any additional work that starts after the request. An active worker can
pass its check just before a different worker requests a stop.

For a [low-noise prediction](#gaussian-process-predictions), separate a first query from a repeat on the same model.
For [boosted trees][trees], distinguish the time spent scanning a column, building a leaf, updating predictions and
running a caller's scoring function. For [regression refits](#regression-fits-and-refits), compare a request during a
solve with one between fits. A trial on one machine cannot set an upper bound for other workloads.

Before adding a token to another operation, measure how long work can continue between the proposed checks. Compare
the cost of checking with the work a stop would save. Avoid a task or a progress event per scalar.

### Posterior summaries

A [posterior summary][summary] can cover many quantities. Measure shared setup separately from the work for each
quantity. Compare many quantities with few draws each against a single quantity with enough draws to make ranking,
intervals or diagnostics expensive. A check between quantities would miss that delay.

### Hierarchical clustering

[Clustering][clustering] can spend time computing distances before it merges any clusters. With precomputed
distances it still copies and checks the input. Measure both paths. Within a merge, finding a pair of mutual nearest
neighbors can take several scans. Measure those scans as well as the work to update distances after a merge.

### Differential equation solvers

An [adaptive solver][ode] can reject a step and try again without advancing time. Compare checks after accepted
steps with checks on every attempt. Time the caller's derivative and event functions separately. A check between
calls cannot interrupt a long evaluation inside one of them.

## Progress while work runs

Use a fresh monitor for each call that supports polling. Publish an immutable snapshot at a phase change or after
a batch. A display timer can call `Read()` and skip updates. Keep only the latest state for each worker or logical
unit. Workers must never wait for the application to display an update or queue messages for a slow reader.
Counts from different workers can reflect slightly different times. Keep the last counts after a failure or
cancellation. They may lag the stop.

### Recorded Bayesian sampling

For [recorded sampling][recorded], pass a fresh [`SamplingProgress`][sampling-progress] to the synchronous
`NutsSampler.SampleRecorded` overload. The [comparison][comparison] showed that C# and F# callers can schedule
the fit, read progress and await their own task. The alternative run object stays internal. It makes the library
choose a scheduler, copy inputs before launch and handle cancellation if the queue skips the call.

The public monitor reports the status of the run and the phase and counts for each chain. Distinguish
chains waiting to start from those in warm-up or sampling. Count warm-up transitions separately from retained draws.
A count cannot establish convergence or predict a finish time. Keep draws, starting positions and the
[monitor's provisional statistics][monitor] out of the public snapshot. Keep progress out of saved settings and replay.

The application owns the inputs until completion. If the caller needs to reuse mutable starting positions sooner,
copy the outer array and each vector before queuing. Keep the target available until the last worker exits.

The [unmonitored example](#await-a-sample-today) lets the queue skip a canceled call. A monitor that relies on the
sampler to publish its final status would then stay in the waiting phase. The [monitored trial][comparison] instead
passes `CancellationToken.None` to the queue and the caller's token to the sampler. Even a pre-canceled fit then gets
to publish its status, though the caller may have to wait for a worker to start.

Publish the final status after all workers stop. A rejected start or worker failure can return a failed
`SamplingRun`. Caller cancellation throws with the original token and returns no draws.

### Validation, training and resampling

| Monitor and where to supply it | What a reader can see | Where a stop can be delayed |
| --- | --- | --- |
| [`ValidationProgress` on `ValidationScores.Progress`][validation] | Scored folds, the current candidate and inner folds for each search, and the winner's refit | A fit, prediction or scoring function |
| [`BoostingProgress` in `FitWithProgress`][trees] | The starting prediction, completed trees and the best round so far with early stopping | Sampling, a column scan, a leaf calculation or a custom score |
| [`ShapProgress` on `ShapLimits.Progress`][shap] | Prediction batches that passed the checks and pairs of orders evaluated in both directions | A prediction already in progress |
| [`ResamplingProgress` on seeded calls][replicates] | Completed replicates or permutations and whether interval calculation has started | The caller's statistic or the final interval calculation |

Report a total only when the operation knows it. With two groups of two observations, an exact permutation test
visits six assignments even if the caller budgets 100. A count of six still leaves the final calculation to do.
Only the call's outcome establishes success. A custom function can check the same token if its own work is expensive.

### Bayesian refits

A [batch of Bayesian refits][refits] can return a partial report on cancellation. Each attempt keeps its unit,
seed and outcome. An interrupted fit supplies no replacement for the original score. Distinguish a canceled fit
from one that never started.

The existing `Action<RefitProgress>` callback runs on a worker. Workers take turns invoking it, so a slow callback
can delay other workers. Keep that contract for callers that need every event. To assess a polling alternative,
compare a slow callback with a reader that misses updates. Check that the latest state per unit suffices to show
progress and that the final report keeps its original order.

## Completion and checks

- Check for cancellation before expensive setup and before starting more work. After a request, let active workers
  reach a safe point, join them and return rented buffers. When throwing for cancellation, include the caller's token.
  Once the operation has committed its result, a late request can leave it successful.
- Keep each operation's rule for a failure that races with cancellation. For example, [validation][folds] reports a
  failed fold even if another fold observes cancellation. Document possible partial writes to caller buffers.
  Never present an incomplete fit, interval or image as a finished result.
- Trigger tests at a known evaluation, fold or iteration. Cover a token canceled before launch, a stop inside one
  expensive unit, a slow reader, a worker failure and a late request. Verify that workers have stopped before the
  caller regains the buffers. Compare successful runs with progress on and off at fixed seeds, including diagnostics
  and saved records where available.
- In Release builds, measure time from request to the last worker stopping, work completed after the request,
  allocation and total time with and without observation. Separate queue delay from computation. Use one worker and
  a bounded parallel run. Keep elapsed time out of automated pass criteria.
- Preserve existing overloads. Compile old and new calls in both languages and record additions in the
  [public API baselines](../CONTRIBUTING.md#public-api-baselines).

[tap]: https://learn.microsoft.com/en-us/dotnet/standard/asynchronous-programming-patterns/implementing-the-task-based-asynchronous-pattern#workloads
[run]: https://learn.microsoft.com/en-us/dotnet/api/system.threading.tasks.task.run
[wait]: https://learn.microsoft.com/en-us/dotnet/api/system.threading.tasks.task.waitasync
[revision]: https://github.com/axiotypic/axiotypic-dotnet/tree/6774d2561ca9ab8b2f74be310e48f4084541bfbc8166f55d75b3f46c8c0d1add
[compiled]: ../bayesian/src/Axiotypic.Bayesian/CompiledModel.cs
[workers]: machine-learning-execution.md#parallel-execution
[rows]: ../bayesian/benchmarks/Row-blocks-performance.md
[fit]: ../learning/src/Axiotypic.Learning.GaussianProcesses/ExactGaussianProcessRegressor.cs
[predict]: ../learning/src/Axiotypic.Learning.GaussianProcesses/ExactGaussianProcessModel.cs
[gp-cancel]: ../learning/src/Axiotypic.Learning.GaussianProcesses/README.md#cancel-a-prediction
[noise]: ../learning/benchmarks/Learning-performance.md#little-noise
[subtract]: ../learning/src/Axiotypic.Learning.GaussianProcesses/TrainingSystem.cs
[projection]: ../learning/src/Axiotypic.Learning.GaussianProcesses/KernelProjection.cs
[bootstrap]: ../numerics/src/Axiotypic.Numerics.Regression/MixedBootstrap.cs
[mixed]: ../numerics/src/Axiotypic.Numerics.Regression/MixedModelSolver.cs
[permutations]: ../numerics/src/Axiotypic.Numerics.Regression/RegressionPermutationTest.cs
[sets]: ../causal/src/Axiotypic.Causal/TotalEffectQuestion.Sets.cs
[prepare]: ../plot/src/Axiotypic.Plot/Figure.cs
[render]: ../drawing/src/Axiotypic.Drawing.Raster/Rasterizer.cs
[plot-trial]: ../plot/benchmarks/Cancellation.md#interrupted-work
[summary]: ../bayesian/src/Axiotypic.Bayesian/DrawSet.cs
[clustering]: ../numerics/src/Axiotypic.Numerics/HierarchicalClustering.cs
[ode]: ../numerics/src/Axiotypic.Numerics/DifferentialEquations/Ode.cs
[comparison]: ../bayesian/benchmarks/NutsComparison/Completion.md
[monitor]: ../bayesian/benchmarks/NutsComparison/Progress.md
[recorded]: ../bayesian/src/Axiotypic.Bayesian/Sampling/NutsSampler.cs
[sampling-progress]: ../bayesian/src/Axiotypic.Bayesian/README.md#follow-a-recorded-fit
[validation]: ../learning/src/Axiotypic.Learning/README.md#follow-validation-progress
[trees]: ../learning/src/Axiotypic.Learning.Trees/README.md#follow-a-boosted-tree-fit
[shap]: ../learning/src/Axiotypic.Learning.Explainability/README.md#track-progress-and-cancel-a-call
[replicates]: ../numerics/Statistical-resampling.md#track-progress-and-cancel
[refits]: ../bayesian/src/Axiotypic.Bayesian/PredictiveScore.Refits.cs
[folds]: ../learning/src/Axiotypic.Learning/Validation.cs
