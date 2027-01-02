# NUTS compared with PyMC and Stan

How fast is NUTS in Axiotypic next to PyMC and Stan on models that people fit, and do they give the same answers?

PyMC can sample in two ways. It has its own NUTS, written in Python with a compiled gradient. It can also call
[nutpie](https://github.com/pymc-devs/nutpie), a sampler written in Rust. Since version 6, `pm.sample` picks nutpie when
it is installed. This comparison times both. See the [Stan results](#stan-results-on-linux-arm) or [run Stan](#compare-sampling-with-stan).

## PyMC results

With the same settings on this machine:

- **PyMC's own NUTS.** Axiotypic gave more effective draws per second on six models, by 1.5 to 35 times. It gave fewer
  on `growth` and `volatility`, where it reached 72% and 52% of PyMC's rate.
- **nutpie.** Axiotypic was ahead on `schools`, `logistic`, `items`, `visits` and `curve`, by 1.3 to 2.3 times. It was
  behind on `radon` and `volatility`, where it reached 28% and 25% of nutpie's rate. On `growth` the order is not clear.
- **The answers agree.** No difference between the posteriors was larger than chance explains.

The table divides the effective draws per second of Axiotypic by those of the other engine. Above 1, Axiotypic is
faster. A `~` marks a pair whose five repeats overlap, so the order is not clear. In every table, PyMC means its own
NUTS.

| Model | nutpie, same settings | PyMC, same settings | nutpie, defaults | PyMC, defaults |
| --- | ---: | ---: | ---: | ---: |
| `schools` | 2.3 | 35 | 2.7 | 47 |
| `radon` | 0.28 | 4.1 | 0.15 | 4.5 |
| `logistic` | 2.0 | 3.5 | ~1.2 | 3.6 |
| `items` | 2.1 | 1.5 | ~0.78 | ~1.1 |
| `visits` | 2.3 | 5.3 | 1.6 | 4.1 |
| `growth` | ~0.76 | 0.72 | ~0.48 | ~0.71 |
| `curve` | 1.3 | 1.8 | ~1.1 | 2.0 |
| `volatility` | 0.25 | 0.52 | 0.17 | ~0.50 |

Two of these figures need care. PyMC's own NUTS spends most of its time on `schools` starting its processes. And on
`items` and `visits`, each engine had fits with an effective sample size below 400, so 1,000 draws from each chain are
too few for those models.

### Time and effective draws

These are medians over five fits with the same settings.

| Model | Axiotypic ESS/s | nutpie ESS/s | PyMC ESS/s | Axiotypic seconds | nutpie seconds | PyMC seconds |
| --- | ---: | ---: | ---: | ---: | ---: | ---: |
| `schools` | 38,655 | 17,133 | 1,114 | 0.0630 | 0.122 | 2.19 |
| `radon` | 735 | 2,613 | 180 | 0.856 | 0.176 | 3.69 |
| `logistic` | 683 | 342 | 194 | 6.53 | 12.1 | 24.2 |
| `items` | 22.0 | 10.4 | 14.7 | 18.7 | 11.8 | 31.6 |
| `visits` | 107 | 47.6 | 20.1 | 2.22 | 5.85 | 12.3 |
| `growth` | 109 | 144 | 152 | 19.4 | 4.38 | 17.7 |
| `curve` | 67.8 | 51.0 | 37.1 | 23.6 | 33.5 | 45.3 |
| `volatility` | 23.6 | 93.5 | 45.0 | 81.0 | 15.7 | 38.0 |

### Where the time goes

The rate depends on three things: the time for one gradient, the number of steps that warmup takes, and how much a kept
step adds to the effective sample size. Each step needs one gradient.

Microseconds for one gradient on one thread:

| Model | Axiotypic | nutpie | PyMC |
| --- | ---: | ---: | ---: |
| `schools` | 1.11 | 1.18 | 3.84 |
| `radon` | 8.46 | 3.78 | 6.46 |
| `logistic` | 207 | 390 | 395 |
| `items` | 183 | 248 | 255 |
| `visits` | 36.9 | 129 | 130 |
| `growth` | 86.6 | 42.2 | 45.4 |
| `curve` | 1,082 | 2,138 | 2,195 |
| `volatility` | 81.3 | 20.9 | 22.4 |

These are medians of three measurements, which differ by at most 19%. A second run of `radon`, `growth` and `volatility`
came within 6% of the medians. The gradients have a file of their own, `xeon-2.1ghz-4vcpu-gradients.jsonl`, because they
were timed after the fits, with a longer warmup and a later commit of the library.

Thousands of steps, summed over four chains, during warmup and for the kept draws:

| Model | Axiotypic warmup | nutpie warmup | PyMC warmup | Axiotypic kept | nutpie kept | PyMC kept |
| --- | ---: | ---: | ---: | ---: | ---: | ---: |
| `schools` | 48 | 35 | 43 | 52 | 29 | 40 |
| `radon` | 165 | 64 | 154 | 108 | 60 | 67 |
| `logistic` | 51 | 49 | 61 | 54 | 48 | 53 |
| `items` | 171 | 73 | 155 | 124 | 61 | 124 |
| `visits` | 106 | 56 | 101 | 92 | 56 | 63 |
| `growth` | 347 | 171 | 293 | 285 | 145 | 251 |
| `curve` | 31 | 24 | 29 | 30 | 22 | 25 |
| `volatility` | 1,401 | 1,091 | 1,065 | 1,532 | 1,018 | 1,020 |

- **The gradient explains most of it.** Axiotypic's gradient takes 29% of the time of nutpie's on `visits`, and 51% to
  74% of it on `logistic`, `curve` and `items`. It takes 2.1 times as long on `growth`, 2.2 times on `radon` and 3.9 times
  on `volatility`.
- **Warmup explains part of the rest.** Axiotypic takes about twice as many warmup steps as nutpie on `visits`, `growth`
  and `items`, and 2.6 times as many on `radon`.

### From start to end

These are the median seconds from the start of a program to its end, over three runs. They include loading packages,
compiling the model and sampling with the same settings. They leave out the build of the .NET program.

| Model | Axiotypic | nutpie | PyMC |
| --- | ---: | ---: | ---: |
| `schools` | 0.930 | 5.76 | 5.58 |
| `radon` | 1.64 | 6.26 | 6.81 |
| `logistic` | 7.56 | 16.6 | 23.0 |
| `items` | 14.6 | 14.4 | 27.0 |
| `visits` | 3.26 | 10.1 | 13.3 |
| `growth` | 17.2 | 9.80 | 15.0 |
| `curve` | 20.8 | 32.6 | 42.6 |
| `volatility` | 67.1 | 19.3 | 34.1 |

PyTensor keeps compiled code on disk, and earlier parts of the run had filled that cache. In a separate test with an
empty cache, on the machine of the older file below, both PyMC engines took 1 to 3 seconds longer on `radon` and 13 to
20 seconds longer on `curve`.

### Warnings and agreement

With the same settings, the 40 fits of each engine had no divergence for Axiotypic, 67 for nutpie and 35 for PyMC's own
NUTS. All but one of nutpie's were on `volatility`. With the defaults the counts are 1, 730 and 850. Part of that gap
comes from the settings, because Axiotypic's default target is 0.9 and the others use 0.8. The report lists every model
with a warning.

The report compares the mean of every coordinate and of its square with those from Axiotypic, 13,760 comparisons in all.
The largest difference is 4.1 standard errors. If the comparisons were independent, chance alone would give one that
large in about half of such studies. In units of the posterior standard deviation, no difference is larger than 0.077.

### Limits

- This is one shared virtual machine. The repeats of one fit often differ by a factor of about 1.5, so read a ratio near
  1 as no difference.
- These eight models are a selection, and five of them use simulated data. Another model can give another order.
- The effective sample size is for the worst coordinate. It is itself an estimate.
- PyMC can also use samplers that run on JAX or a graphics processor. This comparison leaves them out.

For the other tables, including the ranges and the fits with default settings, run this command from this directory:

```bash
dotnet run --file Compare.cs -c Release -- report results/xeon-2.1ghz-4vcpu.jsonl
```

The `results` folder has an older file too, `xeon-2.3ghz-4vcpu.jsonl`, from another machine. It measures the library
before the gradients for normal and negative binomial data became faster. There, with the same settings, Axiotypic
reached 11% of nutpie's rate on `radon` and 19% on `visits`. Both the machine and the library differ, so do not read the
difference between the files as the effect of either one.

## Stan results on Linux Arm

The [run on four Neoverse N2 cores](https://github.com/axiotypic/axiotypic-dotnet/actions/runs/53189220814) used
.NET 11.0.1 and CmdStan 2.40.0 with Clang 21.1.8 at `-O3`. It used a different machine from the PyMC run above.

These are median bulk effective draws per second over three fits per engine and setting. The last column gives
the seconds to compile each model in C++. Compiling the shared entry point took another 50.1 seconds once.
[The timing rules](#what-the-times-include) explain which costs enter each column.

| Model | Matched Axiotypic | Matched Stan | Default Axiotypic | Default Stan | C++ seconds |
| --- | ---: | ---: | ---: | ---: | ---: |
| `schools` | 19,700 | 58,800 | 54,700 | 60,700 | 4.43 |
| `radon` | 837 | 341 | 864 | 334 | 6.38 |
| `logistic` | 404 | 685 | 526 | 648 | 4.75 |
| `items` | 14.9 | 10.2 | 21.6 | 12.0 | 6.41 |
| `visits` | 70.2 | 24.0 | 70.5 | 30.8 | 6.56 |
| `growth` | 110 | 126 | 130 | 184 | 8.18 |
| `curve` | 54.5 | 48.2 | 60.9 | 67.1 | 10.7 |
| `volatility` | 22.4 | 28.3 | 27.1 | 37.8 | 5.54 |

With matched settings, Stan gave more effective draws per second on `schools` and `logistic`, and Axiotypic on
`radon` and `visits`. The ranges of the three fits overlapped on the other four models. With defaults the ranges
overlapped on `schools` and `curve`.

All 6,880 [posterior comparisons](#how-to-read-the-agreement-check) passed. The largest mean gap was 3.19 combined
standard errors on `items` with defaults. The largest standard deviation gap was 3.79 on `volatility` with matched
settings. There are reasons to be cautious about some rates.

- With matched settings neither sampler had a divergence. With defaults Stan had one on `schools` and six on
  `growth`, where one draw also hit the depth limit. Axiotypic had none.
- Both samplers had R-hat above 1.01 on `items` and `visits` in at least one fit under each setting. Axiotypic
  also crossed that threshold on `radon` with matched settings.

To see the time per gradient and per step, tail ESS/s, ranges and diagnostics, use the [recorded results](results/stan-linux-arm64.jsonl).
This command needs only the .NET SDK.

```bash
dotnet run --file Compare.cs -c Release -- report results/stan-linux-arm64.jsonl
```

## The models

Radon and the stock returns are real data. Eight schools uses the published estimates. The other data are simulated from
fixed seeds.

| Model | What it describes | Observations | Coordinates |
| --- | --- | ---: | ---: |
| `schools` | Effects of coaching in eight schools, with known standard errors | 8 | 10 |
| `radon` | Radon in Minnesota houses, with an intercept and a floor effect for each county | 919 | 175 |
| `logistic` | A yes or no outcome with 20 correlated predictors | 10,000 | 21 |
| `items` | Answers of 400 pupils to 25 test items (a Rasch model) | 10,000 | 428 |
| `visits` | Monthly visits to 40 clinics, as negative binomial counts | 2,000 | 47 |
| `growth` | Vocabulary scores by age, as beta-binomial counts around an approximate Gaussian process | 300 | 33 |
| `curve` | A Gaussian process with the curve integrated out, which factors a 200 by 200 matrix | 200 | 3 |
| `volatility` | Daily S&P 500 returns whose spread follows a random walk, with Student t errors | 1,000 | 1,003 |

A coordinate is one number that the sampler explores. [Models.cs](Models.cs) and [models.py](models.py) declare the same
models with the same priors. Both libraries read their data from one file.

Each run first tests that the models are the same. It evaluates the log density and its gradient in both libraries
at ten points for each model, and stops if they differ.

## How the PyMC fits were timed

- **Work.** Each fit runs four chains on four processors and keeps 1,000 draws from each chain.
- **Matched settings.** Every engine uses 1,000 warmup steps and a target acceptance of 0.9.
- **Default settings.** Axiotypic uses 500 warmup steps and a target of 0.9. PyMC's own NUTS uses 1,000 and 0.8.
  `pm.sample` leaves both to nutpie, which uses 400 and 0.8.
- **Same target, different work.** Each engine adapts to the shape of the posterior in its own way during warmup. So the
  same target can lead to a different step size and a different number of steps.
- **Compilation is left out.** Each engine first fits the model without being recorded: three times for Axiotypic,
  because the .NET compiler keeps improving code over the first few fits, and once for the others. The launch times
  below include compilation.
- **Gradients.** The engines take turns with timings of about 0.05 seconds, until none of them is still getting faster.
  Then each measurement is the lower quartile of 24 more timings. Other work on the machine can only add time, so the
  lower quartile varies less than the median.
- **Order.** The engines take turns, and the order rotates. No build or test ran at the same time.
- **The clock.** The time to sample ends when the draws are in memory. The time to convert them into the result that a
  user works with is separate. PyMC and nutpie put each draw on the scale of its parameter while they sample, and
  Axiotypic does so in the conversion. That took 0.5 to 85 ms, which is at most 3.2% of the time to sample.
- **PyMC's own NUTS.** It compiles again in every call, so the table uses the sampling time that PyMC reports. That
  leaves out compilation, but it includes about 1 to 2 seconds to start four worker processes, which dominates the small
  models.
- **Threads.** Each chain gets one thread for matrix routines, because four chains share four processors. PyMC intends
  this for its own chains, but on Linux with Python 3.14 its limit came too early to take effect. For the Gaussian
  process, that made PyMC's own NUTS about 60 times slower: 176 seconds instead of 3 for the same short run. So the
  harness sets `OPENBLAS_NUM_THREADS=1`, and you may want to do the same. By default PyMC allows each chain of nutpie
  four threads.

The main measure is the effective sample size per second (ESS/s). Draws from NUTS are correlated, so 4,000 draws carry
the information of fewer independent ones. The effective sample size estimates that smaller number. The tables give it
for the worst coordinate of the model, because a fit is only as good as its worst estimate. The same Axiotypic code
scores the draws of all three engines. On the same draws, it matched ArviZ to at least five digits.

A fast fit can still be a poor one. The report marks fits with divergences, draws at the depth limit, an R-hat above
1.01 or an effective sample size below 400. The last two are the limits that [Vehtari and others
(2021)](https://doi.org/10.1214/20-BA1221) recommend. A divergence means that the sampler could not follow the shape of
the posterior at some point. An R-hat well above 1 means that the chains do not agree yet.

The machine is a shared virtual machine with four processors of an Intel Xeon at 2.1 GHz, 17 GB of memory and Linux. The
versions are .NET SDK 11.0.101, Python 3.14.11, PyMC 6.5.1, nutpie 0.16.11 and numba 0.68.1. The runs are from
30 December 2026.

## Run it on your machine

You need the .NET SDK that `global.json` names and [uv](https://docs.astral.sh/uv/), which also installs the right
Python. The path of your checkout must not go through a symbolic link, because the build then fails. From this directory,
run the comparison and name the file after the machine:

```bash
dotnet run --file Compare.cs -c Release -- run results/my-machine.jsonl
```

The command installs the locked Python packages, checks that the models match, times everything and adds the rows to the
file. If you stop it, run it again to continue. It repeats only the part that it had not finished. A full run takes
about two hours on the machine above.

You can name parts and models to run less. This shows whether everything works, and took a minute and a half after the
build on a machine with four 2.3 GHz processors:

```bash
dotnet run --file Compare.cs -c Release -- run try.jsonl check matched gradients launch schools radon --repeats 1
```

To time Axiotypic alone, add `--no-python`. The run then needs only the .NET SDK, so it works wherever .NET does. It
leaves out the check that the models match, which needs PyMC. Fits and launches of Axiotypic took 42 of the 100 minutes
that those of all three engines took.

```bash
dotnet run --file Compare.cs -c Release -- run results/my-machine.jsonl --no-python
```

Then compare the files of two or more machines:

```bash
dotnet run --file Compare.cs -c Release -- report results/xeon-2.1ghz-4vcpu.jsonl results/my-machine.jsonl
```

For a fair comparison between machines:

- Close other programs, and plug in a laptop. Four chains need four free processors.
- Start with the first tables of the report. They divide the speed of Axiotypic by that of the other engines on the same
  machine, so the speed of the machine cancels.
- Compare machines by the time per step, not by ESS/s. The chains differ from machine to machine because the last digits
  of the arithmetic differ, and that changes the effective sample size by chance.
- Read the warning under the first table. It names the versions, inputs, settings and code that differ between the
  files. A change to the source of a library counts as a different version.
- Read the table of sampler warnings before you rely on a ratio with a `!`.

Each file starts with a row about the machine: its processor, operating system, versions and library commit. It holds no
computer name or user name, so you can add the file to `results` in a pull request.

The locked packages have ready-made builds for Linux x64, Windows x64 and Macs with Apple silicon. Elsewhere, some must
be compiled first, which can fail: PyTensor on Linux arm64, nutpie and others on Windows arm64, and numba on Macs with
an Intel processor. Linux x64 and Windows x64 have been tested.

## Check the models against Stan

The [eight Stan programs](stan) use the same observations and priors as [Models.cs](Models.cs). To check them, install
[CmdStan 2.40.0](https://github.com/stan-dev/cmdstan/releases/tag/v2.40.0) from the release archive. Follow the
[installation guide](https://mc-stan.org/docs/cmdstan-guide/installation.html) for your C++ compiler and GNU Make,
then run `make build` in the CmdStan directory. On Windows Arm, follow the [steps below](#windows-on-arm) instead.
The check needs write access to the CmdStan directory to build the models in a temporary directory.

```bash
dotnet run --file Compare.cs -c Release -- check-stan /path/to/cmdstan-2.40.0
```

Append model names such as `schools radon` to check a subset. The command prints the compiler settings and the largest
gaps for each model. It runs without Python.

For each model the check sends CmdStan the same ten unconstrained positions as the PyMC check, five near the start
of a chain and five from the posterior (seed 77). It verifies the order and names of the coordinates. CmdStan's
[`log_prob`](https://mc-stan.org/docs/cmdstan-guide/log_prob_config.html) includes the Jacobian of each parameter
transform and leaves out constant terms. To allow a constant difference, the check subtracts the first log density
from each of the others in each engine.

The gradient gap is the largest absolute difference in derivatives at a point divided by the largest absolute
Axiotypic derivative there, with a minimum divisor of 1. The density gap uses the absolute change in Axiotypic's log
density as its divisor, also with a minimum of 1. Both gaps must be below `1e-8` at every point. A disagreement
makes the command exit with 1.

All 80 points passed on both runners below. The largest gradient gap was on `growth` and the largest density gap
on `visits`. Changing the scale of the prior on `mu` in `schools` from 5 to 5.5 made the Linux check fail with a
gradient gap of 0.0262.

| Runner | Compiler | Largest gradient gap | Largest density gap |
| --- | --- | ---: | ---: |
| [Windows Arm](https://github.com/axiotypic/axiotypic-dotnet/actions/runs/53172188936) | Clang 19.1.7, `-O3` | 1.268e-13 | 2.581e-12 |
| [Linux Arm](https://github.com/axiotypic/axiotypic-dotnet/actions/runs/53171246460) | Clang 21.1.8, `-O3` | 1.859e-13 | 2.535e-12 |

The [weekly check](../../../.github/workflows/benchmarks.yml) compares two revisions of Axiotypic. It uses
`run --no-python` and `versions`. It does not compile the Stan programs or use their results to decide whether
Axiotypic slowed down.

### Windows on Arm

The [Windows Arm trial](https://github.com/axiotypic/axiotypic-dotnet/actions/runs/53171268926) built the Bernoulli
example from CmdStan 2.40.0 as an Arm64 executable with Clang 19.1.7 from `Rtools45`. It evaluated two gradients
and ran 100 warmup iterations and 50 sampling iterations. With the default settings, CmdStan failed to detect
Windows and then its TBB library failed to detect the architecture.

With the Arm64 edition of `Rtools45` in its default location, run these commands in Git Bash from this directory.
Set `cmdstan` to the unpacked release. The Windows system directory comes before `usr/bin` so that TBB finds the
Windows `cmd.exe`. The check builds the libraries it needs with the first model.

```bash
cmdstan=/c/path/to/cmdstan-2.40.0
export PATH="/c/rtools45-aarch64/aarch64-w64-mingw32.static.posix/bin:/c/Windows/System32:/c/rtools45-aarch64/usr/bin:$PATH"
export PATH="$cmdstan/stan/lib/stan_math/lib/tbb:$PATH"
export MAKEFLAGS="-j2 OS=Windows_NT CXX=clang++ TBB_CXX_TYPE=gcc arch=arm64 runtime=mingw"
dotnet run --file Compare.cs -c Release -- check-stan "$(cygpath -w "$cmdstan")"
```

## Compare sampling with Stan

Add `--stan` and the directory of [CmdStan 2.40.0](#check-the-models-against-stan). This command compares Axiotypic
with Stan on all eight models. Leave out `--no-python` to include PyMC and nutpie in the same run. The existing
commands work without Stan or a C++ compiler.

```bash
dotnet run --file Compare.cs -c Release -- run results/my-stan.jsonl --stan /path/to/cmdstan-2.40.0 \
    --no-python gradients matched defaults --repeats 3
dotnet run --file Compare.cs -c Release -- report results/my-stan.jsonl
```

For a short run, add `schools` and set `--repeats 1`. On Windows Arm use the [settings above](#windows-on-arm) and
pass `--stan "$(cygpath -w "$cmdstan")"`. The check runs before timing each new executable, even when you select
only one part or resume a run.

### What the times include

- **Compilation.** The report gives the seconds to compile the shared C++ entry point once and the seconds to build
  each model's C++ object file. The model time includes Make and the compiler. It leaves out Stan translation and
  linking. The file records the compiler and flags. Check for local paths in custom compiler flags before sharing it.
- **Sampling.** Each fit starts four CmdStan processes with distinct chain IDs and one seed. Each chain keeps 1,000
  draws. Matched fits use 1,000 warmup iterations and a target of 0.9. Stan's [defaults](https://mc-stan.org/docs/cmdstan-guide/mcmc_config.html)
  use 1,000 and 0.8. Axiotypic uses 500 and 0.9 by default. Each sampler has its own warmup and adaptation.
- **Output.** The Stan sampling clock includes process startup and writing both warmup and retained draws to CSV
  with 18 significant digits. These costs can dominate a small fit. Reading and converting the CSV files takes a
  separate time. The step count includes warmup. Only retained draws contribute to divergences, depth hits, R-hat
  and effective sample sizes. Axiotypic scores every engine's draws.
- **Launch.** For Stan this times one fit from a compiled executable, including the time to read and convert the
  draws. To estimate a first run from source, allow extra time for compilation, translation and linking.
- **Gradients.** The [C++ entry point](stan/gradient.cpp) runs CmdStan's usual commands and adds a timer for its
  gradient function. It loads the same eight posterior positions as Axiotypic before the clock starts. It measures
  repeated calls in one process, leaving out startup, data transfer and text formatting.

### How to read the agreement check

The report names the coordinates with the largest differences in posterior mean and standard deviation. Each gap
is in units of the two engines' combined Monte Carlo standard error. For the standard deviation, the check uses the
effective sample size of the squared residuals from the mean and the [same approximation](https://mc-stan.org/posterior/reference/mcse_sd.html)
as `StandardDeviationPrecision`. It averages each estimate across repeats and combines independent errors in
quadrature, dividing by the number of repeats.

The two summaries of 1,720 coordinates under two settings give 6,880 comparisons. Both gaps must be below five
standard errors. With a normal approximation the union bound gives at most a 0.4% chance of a false alarm. Short
chains and heavy tails can weaken this approximation. Check the warnings even when the estimates agree. On
disagreement the run saves the diagnostics and exits with 1. The report withholds the affected speed ratio.

## Check a change for slowdowns

This command times an older commit against your checkout, including edits that you have not committed. It needs no
Python.

```bash
dotnet run --file Compare.cs -c Release -- versions origin/main
```

It builds the library of that commit with the models and timing code of your checkout. If the older library lacks
something that they use, the build fails. If `main` has moved on since your branch left it, compare with
`$(git merge-base origin/main HEAD)`, or the changes on `main` count too.

For each model it starts one process for each version and times them in turn, nine times over. Each pair of processes
gives a ratio, new divided by old, for three measures:

- **Time per gradient** is the cost of the model itself on one thread.
- **Time per step of a fit** adds the work of the sampler and of four chains at once.
- **Steps per effective draw** says how much work the sampler needs for the same information. It does not depend on the
  speed of the machine. When a change leaves the draws the same, it is exactly 1. Otherwise it also varies by chance.
  The command reports it but does not fail on it, because nine seeds are too few. In one full run, 23 of 40 of these
  results were unclear. For one model they suggested 25% more steps, but 31 new seeds gave an average ratio of 0.98, with
  a 95% interval from 0.84 to 1.15.

With the library from before a change that sped up two of these models, the check found the difference. This table is from
before the check measured a slow result twice:

| Model | Time per gradient | Time per step of a fit | Steps per effective draw |
| --- | --- | --- | --- |
| schools | 1.43 (1.41 to 1.46) **slower** | 1.24 (1.15 to 1.29) **slower** | 0.98 (0.90 to 1.00) |
| radon | 2.44 (2.40 to 2.46) **slower** | 2.18 (2.03 to 2.34) **slower** | 0.93 (0.85 to 1.25) *unclear* |
| growth | 1.00 (0.99 to 1.02) | 0.97 (0.90 to 1.15) *unclear* | 1.11 (0.76 to 1.19) *unclear* |

The table gives the median ratio and an interval around it. The interval runs from the second smallest of the nine
ratios to the second largest. It misses the true median at most 4% of the time if the pairs are independent, whatever
the shape of the noise. The verdict comes from the whole interval:

- **Slower.** The whole interval is above the limit, which is 1.1 unless you set `--limit`, and it was above the limit
  again in a second measurement. The command exits with 1.
- **Not confirmed.** The first interval was above the limit, but the second was not. The command does not fail.
- **Above the limit.** The same for steps per effective draw, which is measured once.
- **Unclear.** The interval contains the limit. Run it again on a quieter machine or with more `--pairs`.
- **Faster.** The whole interval is below 1 divided by the limit.
- **No mark.** The whole interval is at or below the limit. A smaller slowdown can still be there.

The second measurement uses new processes and new seeds, and the table gives both. A full comparison has many results, so
one of them is sometimes above the limit by chance.

The command also exits with 1 if the two versions give different gradients, because their speeds then do not compare, or
if a sampler never moves, because its draws then have no effective sample size.

Do not compare new timings with a saved file to find a slowdown. The speed of a shared machine changes from hour to
hour, and here that once made the gradient of `growth` look 1.9 times as slow when the code was not slower at all.

Name parts or models to run less. This checks the gradients alone:

```bash
dotnet run --file Compare.cs -c Release -- versions origin/main gradients
```

## Run it on the GitHub runners

The [benchmark workflow](../../../.github/workflows/benchmarks.yml) runs Axiotypic alone on Linux and Windows, each on
x64 and Arm64, and on a Mac with Apple silicon. It runs this comparison and the
[one with SciPy](../../../numerics/benchmarks/SciPyComparison/README.md), each in its own job. It runs
[every week](../../../eng/benchmarks/README.md#the-weekly-check). To start it yourself, use the Actions page or the
GitHub CLI:

```bash
gh workflow run benchmarks.yml -f baseline=v0.26.0
```

To run only one of them, name its directory:

```bash
gh workflow run benchmarks.yml -f suites='["bayesian/benchmarks/PyMCComparison"]'
```

With a baseline, it also compares the commit with that one on each runner, and the job of a runner fails when something
is slower there. A last job puts the results of every runner in one report, on the page of the run. The files are in its
`benchmarks` artifact, so you can add them to a report with your own machines.

To add a runner, such as a larger one, put its label in the list in the workflow. To try one once, pass the labels:

```bash
gh workflow run benchmarks.yml -f runners='["ubuntu-26.04", "my-larger-runner"]'
```

In a first trial with the same code on both sides, the gradients of `schools` and `radon` gave median ratios of 0.98 to
1.01 on the Linux and Windows runners. The timings of a whole fit vary more. Compare the results of one runner over time
only through a baseline, because GitHub can give a label to machines with different processors. The runner with macOS has
three processors for the four chains, so do not compare the time of its fits with the others.
