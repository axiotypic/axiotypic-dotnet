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
open Axiotypic.Statistics.Bayesian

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

In MachineLearning, [fitting][fit] accepts a token. Prediction can spend longer than the fit on a single query.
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
which checks each training row and each training pair. A kernel evaluation or linear solve can still delay a stop.

Keep the checks between pairs. In the [single-query study][prediction-study], the canceled reader finished
pair 20,000 and stopped before the next pair. A second reader sharing the model finished its prediction.
The longest gap on a fresh model was 110.56 ms, but the prediction thread used only 0.055 ms of CPU time in
that interval. A check inside the kernel would do little to shorten that wait.

Use the [fitted model directly][gp-cancel] to pass a token. A pre-canceled call leaves the output buffers unchanged.
After work starts, an `Into` method can write part of any buffer. Discard those contents on cancellation. Concurrent
readers and later retries can still use the model and its completed training covariances.

### Boosted tree preparation

Before fitting the first tree, the trainer sorts sampled values to choose cut points for each column. It then encodes
blocks of rows using those cut points. [BinnedColumn][bins] can run either loop serially, even when the caller
allows several workers.

The serial loops check the token before each column sort and each chunk of rows. In [fits on 65,536 rows][tree-study]
with one worker, a request during the first sort spared the remaining 11 sorts. A separate request in the first
chunk spared the remaining 19 chunks. These checks also apply when a small input makes the trainer use one
worker despite a higher limit.

A sort or chunk already in progress can finish. In a parallel loop, another worker may already have started
the next one. The trainer also waits for a caller's scoring function to return.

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

In the [refit study][refit-study], one Gaussian permutation worker took a median 15.1 microseconds to exit after
a request just before evaluation and 2.11 ms after a request inside the solve. The [least-squares solver][least-squares]
first solves with the QR factors, then uses the errors in the fit to refine the coefficients. In a
[second trial][refinement], the worker requested cancellation immediately after the initial solve. Adding
a check there cut the median wait for that worker to exit from 2.10 ms to 0.019 ms. A request just inside
refinement still had to wait for refinement and evaluation of the fitted rows.

Keep the shared solver unchanged until we know how often applications wait at this point and what the check
costs on uninterrupted solves. The count statistic reuses a fitted model. It took a median 0.33 ms to stop
during scoring with one worker. Consider checks within the score only if larger inputs show a material delay.

#### Preparing permutation blocks

A [regression permutation][permutations] can restrict swaps to rows in the same block. Before any worker starts,
`Compare` checks the token and calls `Partition` to group rows by label. For response permutations, `Partition`
also checks that the predictors in the reduced model have the same values within each block. It compares offsets
and trial counts where applicable. Residual permutations skip these comparisons.

`Partition` currently runs to completion after a stop request. In the [block preparation study][block-study],
a Gaussian test grouped 262,144 rows into pairs. A request after the first row left 262,143 labels to read and
131,072 groups to copy. With the trial checks, the call read 255 more labels and copied no groups. The median
time from the request until the caller caught the exception fell from 40.53 ms to 0.015 ms in this case.

Pass the caller's token into `Partition`. Check before grouping the first row and every 256 rows thereafter.
Start a new count for validation and check at the same interval. Count rows in the order visited across all blocks.
Check before examining each group's size and before returning the blocks. If preparation observes cancellation,
throw `OperationCanceledException` with the caller's token before fitting the observed model or computing its score.
A copy in progress can finish, even for a single large block.

Keep groups in order of first appearance and rows in their original order within each group. Both orders affect
seeded shuffles and exact enumeration. All 1,584 uninterrupted calls in the study reproduced the original results.
The trial checks added 72 bytes per call in the six-row case with one worker. The timings on the shared machine
could not isolate the cost of a check.

#### Shuffling within blocks

Each worker counts swaps across all blocks in one permutation. It checks the token before every 256th swap
and before computing the statistic. A block of 256 rows takes 255 swaps, so restarting the count at each block
could let a worker shuffle every block without checking.

The [shuffle study][shuffle-study] used one worker, seed 17 and 65,536 rows in 256 blocks of 256. When the test
requested a stop after the first swap, the worker made 254 more swaps with a count per permutation and 65,279
with a count per block. Neither run started the statistic. These counts do not predict the time to stop.
Uninterrupted calls kept the same ordered statistics and probability bounds for sampled and exact permutations.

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

For example, the longest [pairs bootstrap][refit-study] wait was 69.18 ms from request to catch. In that same
call, the last loop body exited after 0.18 ms. More checks inside the fit cannot shorten the time after that
exit. Report time spent waiting for a worker to start separately. Where possible, compare elapsed time with
thread CPU time. The difference can include time blocked, runtime pauses and time waiting to run.

## Cancellation overloads

These synchronous overloads share the calculation with the original calls. They check the caller's token
before expensive setup and before returning a result. A stop throws `OperationCanceledException` with that
token. The measurements below apply to the inputs in each study.

### Posterior summaries

[`DrawSet.Summary`][summary] and [`VariableDraws.Summaries`][variables] accept a token for the
[whole table][summary-calls]. They check before shared setup and between quantities. In the
[summary study][summary-study], stopping in the first of 128 quantities spared the other 127.
With the same number of draws in one quantity, waiting for the next row saved no work.

Within a quantity the calculation checks after copying draws and after the first chain diagnostics, around the rank
sort, between the tail, score and folded calculations and before intervals. In the trial, a request as the first chain
diagnostics began took a median 23.21 ms to reach the caller with row checks alone and 0.88 ms with checks inside the
row. For weighted draws the calculation checks after computing effective sample size and around the interval sort. A
sort already in progress can finish. The caller gets the complete table or an exception.

#### Selected quantities and single elements

[`Summary` on a sequence of selected quantities][selected] and [`VariableDraws.Summary`][variables] for one element
accept a token. Both check within each quantity and before returning. For one element, supply the element index
and interval level along with the token. The [caller guide][summary-calls] shows both calls in C# and F#.

A selection keeps the caller's order and repetitions. Each source supplies its own chain lengths and weights.
The calculation checks before it opens the iterator, before it requests another item and before it prepares
buffers for a different source. An iterator call already in progress can finish. On cancellation the calculation
disposes the iterator and discards the unfinished table.

In the [selection and single-element study][selection-study], all 108 requests stopped the calculation before
the next phase. Each exception carried the caller's token. A stop during the first chain diagnostics in a
selection of 128 quantities spared the other 127.

#### Bayesian logistic comparisons

[`SampleLogistic`][logistic] uses the caller's token for sampling and for the [posterior estimates][cancel-logistic].
After sampling, it checks the token and passes it to the single-element summary of the paired probability difference
between the two interventions. The summary uses a central 95% credible interval. The method checks again before
computing each intervention's mean probability and before returning the result.

A sort or mean already in progress can finish. If a check observes cancellation, the method throws
`OperationCanceledException` with the caller's token and returns no partial estimates or draws. An extra predictor
outside the checked model still gives an unverified report without sampling.

### Hierarchical clustering

[`HierarchicalClustering.Fit`][clustering] checks before allocating distances and between blocks of pairs. The scalar
loop limits each block by the number of values in a row. For each pair, call the earlier row the left row. The
vectorized loop also checks every 128 left rows within a block of right rows. In the [clustering study][cluster-study],
this cut the median wait during distance construction from 30.00 ms to 0.46 ms on 2,048 rows with 64 features.
`FromDistances` works on a private copy. It checks every 262,144 doubles (2 MiB) during copying and validation.

Both calls check before each merge, after every 32 unsuccessful scans for mutual nearest neighbors and
before ordering the leaves. In the [comparison of the overloads][cluster-comparison], one search needed
2,048 scans before its first merge. A request just before scan 33 spared 1,984 scans and every merge.
A merge update already in progress can finish. Neither call returns a partial tree.

### Differential equation solvers

Both scalar and vector [`Ode.Solve`][ode] calls check after every attempt, including a rejected step.
An adaptive solver can retry without advancing time. In the [RK45 trial][ode-study], a request in the first
retry allowed 23 more derivative calls with checks only after acceptance. Checking after each attempt allowed
five. Checking before each evaluation prevented all later calls.

The solver checks before the initial derivative and each later derivative or event call, including calls that
locate a crossing within a step. In the [comparison of the public overloads][ode-comparison], no later
callback started after a request. A function already running can [check the same token][ode-calls] itself.
The solver reports numerical failures and exhausted limits through its usual statuses.

## Progress while work runs

Use a fresh monitor for each call that supports polling. Publish an immutable snapshot at a phase change or after
a batch. A display timer can call `Read()` and skip updates. Keep only the latest state for each worker or logical
unit. Workers must never wait for the application to display an update or queue messages for a slow reader.
Counts from different workers can reflect slightly different times. Keep the last counts after a failure or
cancellation. They may lag the stop.

For a command line tool, read the counts independently of the workers and write progress to standard error.
Keep standard output for the result. Clear the display before reporting an error or acknowledging Ctrl+C.
If the command takes time to stop, tell the user it is stopping. Distinguish a command that stopped from one
that was still running when the wait ended.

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
| [`BoostingProgress` in `FitWithProgress`][trees] | The starting prediction, completed trees and the best round so far with early stopping | [Preparing columns](#boosted-tree-preparation), sampling, a column scan, a leaf calculation or a custom score |
| [`ShapProgress` on `ShapLimits.Progress`][shap] | Prediction batches that passed the checks and pairs of orders evaluated in both directions | A prediction already in progress |
| [`ResamplingProgress` on seeded calls][replicates] | Completed replicates or permutations and whether interval calculation has started | The caller's statistic or the final interval calculation |

Report a total only when the operation knows it. With two groups of two observations, an exact permutation test
visits six assignments even if the caller budgets 100. A count of six still leaves the final calculation to do.
Only the call's outcome establishes success. A custom function can check the same token if its own work is expensive.

### Bayesian refits

A [batch of Bayesian refits][refits] can return a partial report on cancellation. Each attempt keeps its unit,
seed and outcome. An interrupted fit supplies no replacement for the original score. Distinguish a canceled fit
from one that never started.

Keep the synchronous `Action<RefitProgress>` callback on `RefitFlagged` and `Influence`. Workers take turns
invoking it. A caller that needs every event can collect them in order. A display can instead use the
[refit example][refit-progress] to store the latest event for each scheduled unit and read those slots on a
timer. In the trial, all four refits finished while the reader was idle. A slow callback held up other workers.

Keep the original unit keys and seeds. A reader can see slots from different instants. Count finished units
in that copy, then use the returned report for the final outcomes. A canceled attempt counts as finished.
An attempt that never started does not. Only a success supplies a replacement score or an omitted estimate.
Pass the token to the refit and let the queued call start even after cancellation if the caller needs the report.

Defer a separate public monitor. Reconsider it if short callbacks still delay workers under contention or
callers cannot reliably map units to slots. The trial covered four units with at most two workers.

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
[compiled]: ../bayesian/src/Axiotypic.Statistics.Bayesian/CompiledModel.cs
[workers]: machine-learning-execution.md#parallel-execution
[rows]: ../bayesian/benchmarks/Row-blocks-performance.md
[fit]: ../learning/src/Axiotypic.MachineLearning.GaussianProcesses/ExactGaussianProcessRegressor.cs
[predict]: ../learning/src/Axiotypic.MachineLearning.GaussianProcesses/ExactGaussianProcessModel.cs
[gp-cancel]: ../learning/src/Axiotypic.MachineLearning.GaussianProcesses/README.md#cancel-a-prediction
[noise]: ../learning/benchmarks/Learning-performance.md#little-noise
[subtract]: ../learning/src/Axiotypic.MachineLearning.GaussianProcesses/TrainingSystem.cs
[prediction-study]: ../learning/benchmarks/Cancellation/README.md#a-single-low-noise-prediction
[bins]: ../learning/src/Axiotypic.MachineLearning.Trees/BinnedColumn.cs
[tree-study]: ../learning/benchmarks/Cancellation/Preparation.md#work-after-a-request
[projection]: ../learning/src/Axiotypic.MachineLearning.GaussianProcesses/KernelProjection.cs
[bootstrap]: ../numerics/src/Axiotypic.Statistics.Regression/MixedBootstrap.cs
[mixed]: ../numerics/src/Axiotypic.Statistics.Regression/MixedModelSolver.cs
[permutations]: ../numerics/src/Axiotypic.Statistics.Regression/RegressionPermutationTest.cs
[refit-study]: ../numerics/benchmarks/RefitCancellation/README.md#time-from-the-request
[refinement]: ../numerics/benchmarks/RefitCancellation/Refinement.md
[block-study]: ../numerics/benchmarks/RefitCancellation/Preparation.md
[shuffle-study]: ../numerics/benchmarks/RefitCancellation/README.md#shuffling-within-small-blocks
[least-squares]: ../numerics/src/Axiotypic.Numerics/LinearAlgebra/LeastSquares.cs
[sets]: ../causal/src/Axiotypic.Causal/TotalEffectQuestion.Sets.cs
[prepare]: ../plot/src/Axiotypic.Plot/Figure.cs
[render]: ../drawing/src/Axiotypic.Drawing.Raster/Rasterizer.cs
[plot-trial]: ../plot/benchmarks/Cancellation.md#interrupted-work
[summary]: ../bayesian/src/Axiotypic.Statistics.Bayesian/DrawSet.cs
[variables]: ../bayesian/src/Axiotypic.Statistics.Bayesian/VariableDraws.cs
[summary-calls]: ../bayesian/Posterior-draws.md#cancel-a-summary-table
[selected]: ../bayesian/src/Axiotypic.Statistics.Bayesian/SummaryExtensions.cs
[summary-study]: ../bayesian/benchmarks/PosteriorSummaries/README.md
[selection-study]: ../bayesian/benchmarks/PosteriorSummaries/README.md#selected-quantities-and-individual-elements
[logistic]: ../causal/src/Axiotypic.Causal.Bayesian/LogisticEstimation.cs
[cancel-logistic]: ../causal/src/Axiotypic.Causal.Bayesian/README.md#cancel-a-comparison
[clustering]: ../numerics/src/Axiotypic.Statistics/HierarchicalClustering.cs
[cluster-study]: ../numerics/benchmarks/Clustering-performance.md#cancellation-during-clustering
[cluster-comparison]: ../numerics/benchmarks/Clustering-performance.md#work-after-a-request
[ode]: ../numerics/src/Axiotypic.Numerics/DifferentialEquations/Ode.cs
[ode-calls]: ../numerics/Differential-equations.md#cancel-a-solve
[ode-comparison]: ../numerics/benchmarks/Differential-equations-performance.md#public-token-overloads
[ode-study]: ../numerics/benchmarks/Differential-equations-performance.md#cancellation-during-a-solve
[comparison]: ../bayesian/benchmarks/NutsComparison/Completion.md
[monitor]: ../bayesian/benchmarks/NutsComparison/Progress.md
[recorded]: ../bayesian/src/Axiotypic.Statistics.Bayesian/Sampling/NutsSampler.cs
[sampling-progress]: ../bayesian/Sampling.md#follow-a-recorded-fit
[validation]: ../learning/src/Axiotypic.MachineLearning/README.md#follow-validation-progress
[trees]: ../learning/src/Axiotypic.MachineLearning.Trees/README.md#follow-a-boosted-tree-fit
[shap]: ../learning/src/Axiotypic.MachineLearning.Explainability/README.md#track-progress-and-cancel-a-call
[replicates]: ../numerics/Statistical-resampling.md#track-progress-and-cancel
[refits]: ../bayesian/src/Axiotypic.Statistics.Bayesian/PredictiveScore.Refits.cs
[refit-progress]: ../bayesian/benchmarks/RefitProgress/README.md#use-from-an-application
[folds]: ../learning/src/Axiotypic.MachineLearning/Validation.cs
