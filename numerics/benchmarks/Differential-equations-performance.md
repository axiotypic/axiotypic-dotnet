# Non-stiff ODE solver benchmarks

[OdeBenchmarks](Axiotypic.Numerics.Benchmarks/OdeBenchmarks.cs) measures five methods on the interval [0, 8]. Fixed
methods take 256 steps of length 1/32. RK23 and RK45 select the first step automatically with relative tolerance
1e-7 and absolute tolerance 1e-10. The methods do different amounts of work and achieve different accuracies.
Compare the error and time together.

## Solving without retaining the trajectory

The entries are mean ± standard deviation in microseconds per solve. The scalar solves y′ = −y/2 from 1. The oscillator
solves x′ = v, v′ = −x from (1, 0). The larger system repeats that pair 64 times in one state.

| Method | Scalar decay | Oscillator | 128 components |
| --- | ---: | ---: | ---: |
| Euler | 1.518 ± 0.013 | 1.984 ± 0.022 | 44.978 ± 0.619 |
| Midpoint | 2.450 ± 0.004 | 3.237 ± 0.028 | 87.529 ± 1.650 |
| RK4 | 5.618 ± 0.004 | 5.552 ± 0.049 | 157.879 ± 0.437 |
| RK23 | 15.065 ± 0.011 | 46.664 ± 0.137 | 644.104 ± 3.040 |
| RK45 | 2.553 ± 0.028 | 6.245 ± 0.001 | 115.465 ± 0.252 |

For RK4, RK23 and RK45, systems of 16 or more components can combine stage derivatives with SIMD and fused multiply–add
when the processor supports them. Smaller systems combine those stages in the scalar loop.

All five methods allocated 344 B for scalar decay, 280 B for the oscillator and 2,296 B for the larger system per call
after warm-up. The result owns snapshots of the initial and final state. Small systems use stack workspace. Larger
systems rent a reusable array, so cold calls may allocate more.

### Accuracy and work

The following diagnostics come from the same problems and options. Decay error is the absolute difference from exp(−4).
Oscillator error is the larger absolute component error relative to the exact values cos(8) and −sin(8). Calls count
derivative evaluations, including the adaptive initial probe and rejected steps.

| Method | Decay calls | Decay error | Oscillator accepted | Rejected | Calls | Oscillator error |
| --- | ---: | ---: | ---: | ---: | ---: | ---: |
| Euler | 256 | 5.69e-4 | 256 | 0 | 256 | 1.32e-1 |
| Midpoint | 512 | 3.02e-6 | 256 | 0 | 512 | 1.29e-3 |
| RK4 | 1,024 | 3.69e-11 | 256 | 0 | 1,024 | 6.31e-8 |
| RK23 | 791 | 1.11e-8 | 756 | 15 | 2,315 | 6.49e-7 |
| RK45 | 176 | 1.74e-9 | 65 | 8 | 440 | 1.01e-7 |

For the two-component oscillator RK45 needed fewer derivative calls than RK4. At this fixed step size RK4 took less time
and achieved a smaller endpoint error. The relative cost will vary with the derivative function and accuracy required.

## Dense output and events

These timings and allocations predate the use of blocks for dense history and the reuse of event endpoint values.
Each column is a separate benchmark. Dense solve retains all accepted steps. The events solve records three
nonterminal position zeros without retaining the trajectory. The final column measures a batch of 256 queries against
an existing dense solution, at the midpoints of the fixed grid. Setup checks the solutions, crossing times and
sample values against analytical values.

| Method | Dense solve (µs) | Dense allocation (B) | Events solve (µs) | 256 queries (µs) |
| --- | ---: | ---: | ---: | ---: |
| Euler | 6.215 ± 0.248 | 37,232 | 5.450 ± 0.037 | 3.129 ± 0.023 |
| Midpoint | 7.866 ± 0.229 | 37,232 | 6.360 ± 0.027 | 3.084 ± 0.004 |
| RK4 | 10.475 ± 0.005 | 37,232 | 9.265 ± 0.052 | 3.037 ± 0.003 |
| RK23 | 94.012 ± 0.445 | 99,832 | 49.883 ± 0.075 | 3.520 ± 0.019 |
| RK45 | 7.799 ± 0.035 | 10,448 | 8.254 ± 0.016 | 2.663 ± 0.009 |

Dense output stores the state, four polynomial coefficients and a time multiplier per component for each accepted step,
48 bytes per component plus 16 bytes per step for the step length and endpoint time, before storage overhead.
The multiplier lets the solver preserve tiny slopes when computing the polynomial.

All methods allocated 1,440 B per solve with events. Batch evaluation into a caller-supplied destination measured zero
managed bytes and made no further derivative calls. Set `DenseOutput = false` when only the final state and event records
are needed.

## Reproduce

Run in a clean checkout from the repository root. BenchmarkDotNet locates the project by name, so an extracted baseline
containing a second copy of the project under `artifacts` can interfere with discovery.

```powershell
dotnet run -c Release --project numerics/benchmarks/Axiotypic.Numerics.Benchmarks -- `
    --filter "*OdeBenchmarks*" --job Short --warmupCount 3 --iterationCount 5 `
    --iterationTime 150 --unrollFactor 1 --affinity 12288 --artifacts BenchmarkDotNet.Artifacts/Ode
```

BenchmarkDotNet 0.16.0-preview.2 ran 30 cases on Windows 11, Intel Core Ultra 9 285H, .NET 11.0.1 x64 and SDK 11.0.101.
Each case used one process launch on two performance cores, which `--affinity 12288` selects on that processor. Leave
that option out on another. Each case had three warm-ups and five measured iterations targeting 150 ms each. The
allocation figures come from a separate run on Linux x64. These short local runs are indicative. The standard deviations
describe variation within a single launch. Timings can vary more between launches, particularly for the 128-component
system. See the [solver guide](../Differential-equations.md) for method selection, event handling and numerical checks.

## Cancellation during a solve

**Check after every attempt, including a rejection.** RK45 made four unsuccessful attempts before the first
accepted step in the retry case. When the caller requested a stop in the first retry, waiting for acceptance
started 23 more derivative calls. Checking after the attempt cut that to five. Checking before every evaluation
prevented all later calls.

The [public overloads](../Differential-equations.md#cancel-a-solve) check before calling a derivative or event
function, including the initial derivative and the event calls that locate a crossing within a step. The
[comparison with the original solver](#public-token-overloads) measures the actual overloads. The earlier
study below used temporary probes to compare three choices of where to check.

### Observed stops

Each entry gives median microseconds from request to catch followed by the number of later calls. The Accepted
policy checks after accepted steps. Attempts adds rejected steps. Evaluations also checks before each derivative
and event evaluation. The crossing row counts later event calls. The other rows count later derivatives.

| Case | Stop inside | Accepted | Attempts | Evaluations |
| --- | --- | ---: | ---: | ---: |
| fixed | Derivative 2 | 5.3 / 2 | 3.7 / 2 | 3.8 / 0 |
| large | Derivative 2 | 102.0 / 2 | 98.7 / 2 | 25.8 / 0 |
| retry | Derivative 8 | 4.1 / 23 | 2.6 / 5 | 3.0 / 0 |
| slow | Derivative 8 | 1016.2 / 23 | 252.8 / 5 | 49.0 / 0 |
| crossing | Event 53 | 178.0 / 3 | 167.6 / 3 | 47.7 / 0 |

The trace checks the request points. RK45 used one initial derivative and six more on the first attempt.
Call 8 began the second attempt, which also failed the error test. The solver reused the initial derivative
on each retry. In the crossing case the initial event call and 51 endpoint calls preceded the first interior
evaluation. A stop at that evaluation left three calls in the root search before RK4 could accept the step.

In the two costly cases the callback itself requested cancellation after the first of 65,536 terms. With
checks before evaluations, the median time to detection was 41.4 µs for the derivative and
39.6 µs for the event. The table also includes the time to throw and catch the exception.
All 135 recorded stops ran synchronously on the calling thread. No background work remained.

### Attempts, callbacks and gaps

Times are microseconds. A separate full solve timestamps attempts, derivative and event calls and the search
for each zero. The first four time columns give the median across trials of each trial's mean. An attempt
includes any search, and a search includes its event calls. The last three columns give medians of the
longest gaps between candidate checks in each trial. They estimate how long work could continue after a check
and exclude the cost of throwing. Each timing includes the cost of reading the clock.

| Case | Attempt | Derivative | Event | Search | Accepted gap | Attempt gap | Evaluation gap |
| --- | ---: | ---: | ---: | ---: | ---: | ---: | ---: |
| fixed | 0.837 | 0.051 | n/a | n/a | 2.250 | 2.250 | 1.625 |
| large | 185.901 | 3.060 | n/a | n/a | 448.250 | 448.250 | 381.792 |
| retry | 0.506 | 0.016 | n/a | n/a | 2.958 | 0.709 | 0.333 |
| slow | 3134.807 | 521.292 | n/a | n/a | 84063.167 | 84063.167 | 83833.375 |
| crossing | 332.085 | 0.016 | 315.861 | 214.237 | 39636.500 | 39636.500 | 39636.334 |

The next table gives the largest gap and the largest request-to-catch delay in microseconds for each policy.
The two maxima come from separate solves. A request at a fixed call can miss the longest gap.

| Case | Accepted gap / delay | Attempts gap / delay | Evaluations gap / delay |
| --- | ---: | ---: | ---: |
| fixed | 14377.542 / 25.3 | 14377.542 / 8.2 | 14368.375 / 20.8 |
| large | 43209.625 / 13855.0 | 43209.625 / 2729.7 | 43185.375 / 9610.2 |
| retry | 3.458 / 4.7 | 1.000 / 4.2 | 0.583 / 5.4 |
| slow | 171714.958 / 46109.1 | 171714.958 / 507.2 | 171508.042 / 87.7 |
| crossing | 85772.792 / 16309.9 | 85772.792 / 175.6 | 85772.625 / 59.9 |

The machine ran other jobs. A single gap reached 171.51 ms even with checks before every evaluation
in the slow case. Scheduling pauses affect a wall clock measurement. The counts of later calls give a more
repeatable measure of the work avoided. In the large case the solver also prepares and copies state between
calls. A check before the next derivative cannot interrupt that work.

### Cost without cancellation

Times are median microseconds per complete call. Original uses the unmodified solver. Off runs the temporary
hooks without a token check. Compare the three policies with Off to estimate the added cost of checking.
The variation between calls prevents a precise estimate here. The bytes column gives the median allocation
on the calling thread. Those medians matched across all five modes in this run. Setup, token source
creation and result comparisons run outside the timers and allocation counts.

| Case | Original | Off | Accepted | Attempts | Evaluations | Bytes |
| --- | ---: | ---: | ---: | ---: | ---: | ---: |
| fixed | 131.5 | 189.3 | 186.8 | 192.9 | 192.0 | 37,232 |
| large | 1902.5 | 1607.7 | 1666.0 | 1846.7 | 804.8 | 3,277,928 |
| retry | 34.5 | 30.1 | 30.0 | 29.9 | 30.2 | 8,440 |
| slow | 221328.7 | 209746.3 | 213742.0 | 193405.7 | 151321.6 | 8,440 |
| crossing | 150407.0 | 97655.7 | 117277.5 | 82007.7 | 76852.5 | 38,392 |

An independent repeat reproduced the work counts for all 135 stops and matched all saved solutions. Its
large-case median for Accepted differed by eight bytes, and individual calls varied by up to 8,112 bytes.
The two runs give no evidence of a consistent allocation cost from the extra checks.

### Inputs and checks

[OdeTrial](Axiotypic.Numerics.Benchmarks/OdeBenchmarks.cs) starts at time 0 and keeps dense output. Each pair
starts at (1, 0) and follows the oscillator above. RK4 takes steps of 1/32. RK45 starts with a step of 8 so
that the error estimate forces retries. Relative and absolute tolerances are 1e-7 and 1e-10. The default
limits are 100,000 attempts and 1,000,000 derivative calls. Event calls do not count toward either limit.

| Case | Method | Components | End | Accepted | Rejected | Derivative calls | Event calls |
| --- | --- | ---: | ---: | ---: | ---: | ---: | ---: |
| fixed | RK4 | 2 | 8 | 256 | 0 | 1,024 | 0 |
| large | RK4 | 8,192 | 0.25 | 8 | 0 | 32 | 0 |
| retry | RK45 | 2 | 8 | 63 | 11 | 445 | 0 |
| slow | RK45 | 2 | 8 | 63 | 11 | 445 | 0 |
| crossing | RK4 | 2 | 8 | 256 | 0 | 1,024 | 269 |

The slow case adds work to every derivative. The crossing case watches the first component for zeros and adds
the same work to every event call. Each sums 65,536 square roots of the absolute position plus consecutive
integers starting at zero. The caller checks that the sum is finite and leaves the derivative or event value
unchanged. Original and instrumented runs use the same functions.

Each policy checks at entry, after accepted steps and before return. Attempts also checks after each rejection.
Evaluations includes both and checks before calling the derivative or event function. The driver discards three
warmup trials and records nine. It rotates the order of the four instrumented runs, including one with all
token checks disabled. It records phase timestamps in a separate solve.

The original build saves a binary reference per case. Every complete call must match the status, accepted and
rejected counts, derivative and event counts, last error estimate, final time and state, every step time and
state, midpoint samples and each event's index, time and state. The crossing case found three roots.

The driver also checks three outcomes without a stop request. With the retry input, limiting attempts to one
gave `StepLimit`. Limiting derivatives to seven gave `EvaluationLimit`. Both stopped after one rejection,
before any accepted step. A non-finite sixth derivative in the fixed case gave `NonFiniteDerivative` after
one accepted step. Each returned the last accepted state or the initial state. A caller stop instead had to
throw `OperationCanceledException` with the requested token. No test requires a particular elapsed time.

### Repeat the cancellation study

Use a POSIX shell from the repository root. The commands put the original and instrumented builds in separate
temporary directories. The run used the Release JIT with default settings on an Apple M3 Max with 48 GiB of
memory, macOS 27.3.1 Arm64, .NET SDK 11.0.101 and runtime 11.0.1.

```sh
study=numerics/benchmarks/Axiotypic.Numerics.Benchmarks
tmp=$(mktemp -d)
for version in original probe; do
    mkdir -p "$tmp/$version"
    git archive e9f2a412 | tar -xf - -C "$tmp/$version"
    cp "$study/OdeBenchmarks.cs" "$tmp/$version/$study/"
    head -n 3 "$study/Program.cs" > "$tmp/$version/$study/Program.cs"
    echo 'Axiotypic.Numerics.Benchmarks.OdeTrial.Run(args);' >> "$tmp/$version/$study/Program.cs"
done
sed -n '/^```diff$/,/^```$/p' numerics/benchmarks/Differential-equations-performance.md | sed '1d;$d' | (cd "$tmp/probe" && git apply -)
for version in original probe; do
    dotnet build "$tmp/$version/$study" -c Release -m:1 || exit 1
done
for version in original probe; do
    dotnet run --no-build --project "$tmp/$version/$study" -c Release -- "$version" "$tmp/results" || exit 1
done
echo "$tmp/results"
```

CSV times use microseconds. `original.csv` and `probe.csv` give times, allocated bytes, counts and statuses.
`gaps.csv` gives attempt, derivative, event and root search times and the longest gap under each policy.
`stops.csv` gives the request number, detection point, time to detection, time to catch and later calls.

### Public token overloads

I repeated the [same cases](#inputs-and-checks) against the solver at `953f2f42`, which includes the changes
to event searches and step arithmetic. Neither build used the temporary patch. In both runs, every interrupted
solve threw with the supplied token and **no later callback started**. The request inside a costly derivative
or event still had to wait for that call to finish.

Times are microseconds. Each row gives the medians of nine complete calls per build and mode, followed by the
median and longest wait from request to catch for nine interrupted calls. Original uses the earlier code. Default
calls the original signature on the new build. Live passes a token without requesting cancellation. The last
column compares median bytes on the calling thread for Original and Live. Default and Live allocated the same
median bytes in all five cases.

| Case | Original | Default | Live | Wait | Longest wait | Bytes before / after |
| --- | ---: | ---: | ---: | ---: | ---: | ---: |
| fixed | 133.0 | 136.4 | 134.7 | 3.5 | 4.9 | 37,232 / 37,240 |
| large | 2,443.3 | 6,427.7 | 2,113.0 | 53.6 | 118.2 | 3,277,928 / 3,277,936 |
| retry | 40.1 | 39.0 | 39.0 | 2.9 | 3.7 | 8,440 / 8,448 |
| slow | 108,638.7 | 120,353.0 | 90,041.8 | 62.6 | 28,302.4 | 8,440 / 8,448 |
| crossing | 60,511.0 | 88,269.7 | 77,833.3 | 59.7 | 64.4 | 38,360 / 38,376 |

The solver stores the token once and the event tracker stores a second copy only when events are present.
The extra eight or 16 bytes per solve did not depend on the number of evaluations. The driver excluded setup,
token source creation and result comparisons. It called the new overload through a delegate once per solve.

Jobs shared the machine. Repeating the run with the builds in reverse order gave 2,288.2 µs for Default in
the large case and 203,435.0 µs for Live in the slow case. That variation prevents a precise estimate of the
time spent checking. A pause anywhere between the request and the catch counts toward the longest wait.

Each run verified 72 original and 144 new calls against the original binary results, including both limits
and the non-finite derivative. The results matched byte for byte. Both builds used the same oscillator and
retained dense output. The driver used the earlier study's request points on the new build. Each run measured
45 stops on the new build, including nine during the first rejected retry and nine inside the first event search.

### Repeat the public comparison

Use the Release JIT with its defaults. I used the same machine and runtime as in the earlier trial. The driver
discards three warmup rounds and alternates which of Default and Live runs first. From the repository root run
the following commands.

```sh
set -e
study=numerics/benchmarks/Axiotypic.Numerics.Benchmarks
tmp=$(mktemp -d)
for version in original solver; do
    mkdir "$tmp/$version"
    ref=953f2f42
    if [ "$version" = solver ]; then ref=HEAD; fi
    git archive "$ref" | tar -xf - -C "$tmp/$version"
    cp "$study/OdeBenchmarks.cs" "$tmp/$version/$study/"
    head -n 3 "$study/Program.cs" > "$tmp/$version/$study/Program.cs"
done
echo 'Axiotypic.Numerics.Benchmarks.OdeTrial.Run(args);' >> "$tmp/original/$study/Program.cs"
echo 'Axiotypic.Numerics.Benchmarks.OdeTrial.Run(args, Axiotypic.Numerics.DifferentialEquations.Ode.Solve);' \
    >> "$tmp/solver/$study/Program.cs"
for version in original solver; do
    dotnet build "$tmp/$version/$study" -c Release -m:1
done
for version in original solver; do
    dotnet run --no-build --project "$tmp/$version/$study" -c Release -- "$version" "$tmp/results"
done
echo "$tmp/results"
```

In `solver.csv`, Off denotes Default. In `solver-stops.csv`, only the caller observes the stop. The columns for
the location and time of the internal check stay empty. To repeat with the order reversed, keep the reference
files and run the last loop with `solver` first.

### Temporary patch for the instrumented build

```diff
--- a/numerics/src/Axiotypic.Numerics/DifferentialEquations/Ode.cs
+++ b/numerics/src/Axiotypic.Numerics/DifferentialEquations/Ode.cs
@@ -15,2 +15,3 @@
     private static readonly OdeOptions s_default = new();
+    internal static Action<string> Mark { get; } = (Action<string>)AppContext.GetData("OdeTrial")!;
     private static readonly double s_tinySlope = Math.ScaleB(1, -900);
@@ -263,4 +264,6 @@
         derivative.Fill(double.NaN);
+        Mark("derivative");
         evaluations++;
         function(time, y, derivative);
+        Mark("done");
         return VectorKernels.AllFinite(derivative);
@@ -398,2 +401,3 @@

+                Mark("attempt");
                 var error = 0.0;
@@ -450,2 +454,3 @@
                         retry = true;
+                        Mark("rejected");
                         continue;
@@ -494,2 +499,3 @@

+                Mark("accepted");
                 if (status == OdeStatus.TerminalEvent)
--- a/numerics/src/Axiotypic.Numerics/DifferentialEquations/OdeEventTracker.cs
+++ b/numerics/src/Axiotypic.Numerics/DifferentialEquations/OdeEventTracker.cs
@@ -38,2 +38,10 @@

+    private static double Evaluate(OdeEventFunction function, double time, ReadOnlySpan<double> state)
+    {
+        Ode.Mark("event");
+        var value = function(time, state);
+        Ode.Mark("done");
+        return value;
+    }
+
     internal OdeStatus Start(double time, ReadOnlySpan<double> y)
@@ -42,3 +50,3 @@
         {
-            _values[i] = _events[i].Function(time, y);
+            _values[i] = Evaluate(_events[i].Function, time, y);
             if (!double.IsFinite(_values[i]))
@@ -72,3 +80,3 @@
             var previous = _values[i];
-            var current = _events[i].Function(end, next);
+            var current = Evaluate(_events[i].Function, end, next);
             if (!double.IsFinite(current))
@@ -97,3 +105,5 @@

+                Ode.Mark("locate");
                 var root = Locate(_events[i].Function, t, end, previous, current, y, coefficients);
+                Ode.Mark("located");
                 if (!root.Converged)
@@ -185,3 +195,3 @@
             // A time-only event could otherwise accept a root with an overflowing state.
-            return VectorKernels.AllFinite(_sample) ? function(time, _sample) : double.NaN;
+            return VectorKernels.AllFinite(_sample) ? Evaluate(function, time, _sample) : double.NaN;
         }
```
