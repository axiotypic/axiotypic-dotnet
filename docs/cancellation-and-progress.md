# Cancellation and progress for long computations

A user changes a query while a chart is updating. The application needs to accept the change, stop the old
calculation and draw the latest result. Moving the calculation off the user interface thread solves only the first
problem. Even one prediction can take seconds.

Keep one synchronous implementation of each calculation. Give callers a `CancellationToken` where the work can
take a long time. Let the application decide where to run it. Try an awaitable operation for recorded Bayesian
sampling, where a caller also wants to read progress while several chains run.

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

In Learning, [fitting][fit] accepts a token. [Prediction][predict] can spend longer than the fit on a single query.
When training rows carry nearly the same information, the model can need higher precision to calculate a small
predictive variance. The first such query can evaluate every pair of training rows. Later queries reuse cached values.

One trial used the [low-noise benchmark][noise] with 300 training rows and one query at 0.05. Use inputs `i / 300`
for `i` from 0 to 299, targets `sin(2πx)`, a squared exponential kernel of variance 1 and length scale 0.2, and noise
variance 0.000001. After runs with 32 and 100 rows, fit three fresh models in one process. On Arm64 with SDK 11.0.101
and Release JIT, the first `PredictLatent` call took 2.45 to 2.94 seconds per model. The next took 72 to 148 ms.
Each pair gave the same mean and variance. The [sampling trial](#await-a-sample-today) used the same build settings.

Add token overloads for latent, observation and joint predictions. Include mean refinement and the synchronous
methods that write into caller buffers. Check between query blocks, pairs of queries and corrections within a
query. [TrainingSystem.Subtract][subtract] already checks each training row. [KernelProjection][projection] calls
it without the token. Pass the token through and measure whether one long row needs more checks. A canceled query
must leave the fitted model usable by a concurrent reader.

### Regression fits and refits

A [mixed-model bootstrap][bootstrap] simulates a response and fits two models to it. The parallel loop receives a
token, but a worker can finish both fits before it stops. Pass the token through the preliminary fit, the
[optimizer and inner solve][mixed], and recorded and ordinary refits. Check before each new trial of the objective,
between inner iterations and before fitting the second model. Apply the same rule to pairs bootstrap, deletion of
one row at a time and permutation tests.

Keep cancellation distinct from a solver that failed to converge. Counting a canceled replicate as a failed one
would change the reported bounds on the probability.

### Search and rendering

- [Minimal adjustment sets][sets] can grow exponentially in number. Check during the search, including the extra
  search that decides whether the result limit cut the list short. A limit can return `IsComplete = false`.
  Cancellation throws even if some sets are ready.
- Measure [figure preparation][prepare], layout and [rendering][render] separately. Rendering takes a token.
  Extend checks to expensive earlier phases where measurements justify them. Give each request its own output.
  Before displaying the result, check that the request is still current. The old one may have finished just as the
  user canceled it.

For other large operations, measure work per quantity in posterior summaries, per merge in hierarchical clustering
and per attempted step in numerical solvers before adding checks. Avoid a task or a progress event per scalar.

## Progress while work runs

Publish an immutable snapshot at a phase change or after a batch. Keep only the latest snapshot per worker or
logical unit. A slow reader must neither stall the workers nor accumulate messages. Counts from different workers
can reflect slightly different times. Keep the last counts after a failure or cancellation. They may lag the stop.

### Recorded Bayesian sampling

The [internal NUTS monitor][monitor] already lets a reader poll each chain. Compare exposing a monitor on the
synchronous call with giving callers one object for progress and completion. The latter could look like this.
The names are proposals.

```csharp
var run = model.StartRecordedSampling(options, cancellationToken: ct);
var snapshot = run.ReadProgress(); // A display timer can repeat this call.
SamplingRun result = await run.Completion;
```

Copy mutable starting positions before queuing work. Report waiting, warm-up and retained draws separately per
chain. The cost per draw varies. A count cannot establish convergence or predict a finish time. Keep draws and
starting values out of progress reports. Keep the monitor out of saved settings and replay.

Prefer the separate monitor if it lets C# and F# callers manage the same lifetime with the existing call.
An awaitable run would need to cover cancellation before launch, progress while running and cleanup on every exit.
Preserve [recorded sampling][recorded] semantics. A rejected start or worker failure can return a failed
`SamplingRun`. Caller cancellation throws and returns no draws.

### Validation, training and resampling

| Operation | What to report | Where a stop can be delayed |
| --- | --- | --- |
| [Model selection][validation] | Completed outer folds, candidate and inner fold within each search, then the final fit where applicable | One fit, prediction or scoring function |
| [Boosted trees][trees] | Trees built and the round chosen by early stopping | Building a tree or updating predictions |
| [SHAP explanations][shap] | Finished prediction batches or pairs of orders used to estimate contributions | A prediction already in progress |
| [Seeded bootstrap and permutation tests][replicates] | Finished replicates or permutations, with any separate interval calculation identified | The caller's statistic or the final reduction |

Use a known total only when the operation knows it. A custom function can check the same token if its own work is
expensive. Document the longest call the library cannot interrupt. A [batch of Bayesian refits][workflow] can keep
the identity and outcome of each attempt while withholding draws from an interrupted fit.

## Completion and checks

- Check for cancellation before expensive setup and before starting more work. After a request, let active workers
  reach a safe point, join them and return rented buffers. Report cancellation with the caller's token. Once the
  operation has committed its result, a late request can leave it successful.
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
[noise]: ../learning/benchmarks/Learning-performance.md#little-noise
[subtract]: ../learning/src/Axiotypic.Learning.GaussianProcesses/TrainingSystem.cs
[projection]: ../learning/src/Axiotypic.Learning.GaussianProcesses/KernelProjection.cs
[bootstrap]: ../numerics/src/Axiotypic.Numerics.Regression/MixedBootstrap.cs
[mixed]: ../numerics/src/Axiotypic.Numerics.Regression/MixedModelSolver.cs
[sets]: ../causal/src/Axiotypic.Causal/TotalEffectQuestion.Sets.cs
[prepare]: ../plot/src/Axiotypic.Plot/Figure.cs
[render]: ../drawing/src/Axiotypic.Drawing.Raster/Rasterizer.cs
[monitor]: ../bayesian/benchmarks/NutsComparison/Progress.md
[recorded]: ../bayesian/src/Axiotypic.Bayesian/Sampling/NutsSampler.cs
[validation]: ../learning/src/Axiotypic.Learning/Validation.EvaluateSelection.cs
[trees]: ../learning/src/Axiotypic.Learning.Trees/BoostingRun.cs
[shap]: ../learning/src/Axiotypic.Learning.Explainability/README.md
[replicates]: ../numerics/src/Axiotypic.Numerics/Statistics/ReplicateLoop.cs
[workflow]: bayesian-workflow-plan.md
[folds]: ../learning/src/Axiotypic.Learning/Validation.cs
