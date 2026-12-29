# NUTS compared with PyMC

How fast is NUTS in Axiotypic next to PyMC on models that people fit, and do the two give the same answers?

PyMC can sample in two ways. It has its own NUTS, written in Python with a compiled gradient. It can also call
[nutpie](https://github.com/pymc-devs/nutpie), a sampler written in Rust. Since version 6, `pm.sample` picks nutpie when
it is installed. This comparison times both.

## Results

With the same settings on this machine:

- **PyMC's own NUTS.** Axiotypic gave more effective draws per second on four models, by 1.8 to 27 times. It gave fewer
  on `visits`, `growth` and `volatility`, where it reached 34% to 53% of PyMC's rate. On `items` the order is not clear.
- **nutpie.** Axiotypic was ahead on `schools` and `logistic`, by 1.7 and 1.9 times. It was behind on `radon`, `visits`,
  `growth` and `volatility`, where it reached 11% to 80% of nutpie's rate. On `items` and `curve` the order is not
  clear.
- **The answers agree.** No difference between the posteriors was larger than chance explains.

The table divides the effective draws per second of Axiotypic by those of the other engine. Above 1, Axiotypic is
faster. A `~` marks a pair whose five repeats overlap, so the order is not clear. In every table, PyMC means its own
NUTS.

| Model | nutpie, same settings | PyMC, same settings | nutpie, defaults | PyMC, defaults |
| --- | ---: | ---: | ---: | ---: |
| `schools` | 1.7 | 27 | 1.6 | 32 |
| `radon` | 0.11 | 2.0 | 0.074 | 1.9 |
| `logistic` | 1.9 | 2.7 | ~1.3 | 3.9 |
| `items` | ~1.4 | ~1.1 | ~0.81 | 1.9 |
| `visits` | 0.19 | 0.53 | 0.18 | 0.53 |
| `growth` | 0.80 | 0.53 | ~0.72 | ~1.5 |
| `curve` | ~1.3 | 1.8 | ~1.3 | 2.1 |
| `volatility` | 0.20 | 0.34 | 0.19 | 0.54 |

Two of these figures need care. PyMC's own NUTS spends most of its time on `schools` starting its processes. And on
`items` and `visits`, each engine had fits with an effective sample size below 400, so 1,000 draws from each chain are
too few for those models.

### Time and effective draws

These are medians over five fits with the same settings.

| Model | Axiotypic ESS/s | nutpie ESS/s | PyMC ESS/s | Axiotypic seconds | nutpie seconds | PyMC seconds |
| --- | ---: | ---: | ---: | ---: | ---: | ---: |
| `schools` | 39,021 | 23,211 | 1,460 | 0.0735 | 0.0876 | 1.68 |
| `radon` | 385 | 3,401 | 197 | 1.66 | 0.155 | 3.24 |
| `logistic` | 685 | 366 | 253 | 6.43 | 11.0 | 18.8 |
| `items` | 19.4 | 13.4 | 17.3 | 15.9 | 10.4 | 25.8 |
| `visits` | 15.4 | 80.6 | 28.8 | 15.7 | 3.54 | 7.42 |
| `growth` | 130 | 163 | 246 | 17.5 | 4.72 | 11.4 |
| `curve` | 98.6 | 74.7 | 53.6 | 17.9 | 21.5 | 33.2 |
| `volatility` | 27.1 | 138 | 79.6 | 61.8 | 10.2 | 24.0 |

### Where the time goes

The rate depends on three things: the time for one gradient, the number of steps that warmup takes, and how much a kept
step adds to the effective sample size. Each step needs one gradient.

Microseconds for one gradient on one thread:

| Model | Axiotypic | nutpie | PyMC |
| --- | ---: | ---: | ---: |
| `schools` | 1.27 | 0.989 | 3.22 |
| `radon` | 16.2 | 3.75 | 5.73 |
| `logistic` | 177 | 361 | 519 |
| `items` | 170 | 318 | 220 |
| `visits` | 303 | 111 | 110 |
| `growth` | 72.3 | 34.5 | 37.7 |
| `curve` | 982 | 1,692 | 1,728 |
| `volatility` | 70.8 | 17.7 | 21.2 |

Thousands of steps, summed over four chains, during warmup and for the kept draws:

| Model | Axiotypic warmup | nutpie warmup | PyMC warmup | Axiotypic kept | nutpie kept | PyMC kept |
| --- | ---: | ---: | ---: | ---: | ---: | ---: |
| `schools` | 49 | 35 | 43 | 52 | 29 | 40 |
| `radon` | 173 | 64 | 152 | 98 | 60 | 72 |
| `logistic` | 51 | 49 | 61 | 54 | 48 | 53 |
| `items` | 170 | 73 | 156 | 124 | 61 | 124 |
| `visits` | 104 | 56 | 101 | 82 | 56 | 63 |
| `growth` | 343 | 170 | 296 | 314 | 146 | 251 |
| `curve` | 31 | 24 | 29 | 30 | 22 | 25 |
| `volatility` | 1,401 | 1,093 | 1,068 | 1,524 | 1,018 | 1,019 |

- **The gradient explains most of it.** Axiotypic's gradient takes about half the time of nutpie's on `logistic` and
  `items`. It takes 2.1 to 4.3 times as long on `radon`, `visits`, `growth` and `volatility`, the four models where
  nutpie is ahead.
- **Warmup explains part of the rest.** Axiotypic takes about twice as many warmup steps as nutpie on `items`, `visits`
  and `growth`, and 2.7 times as many on `radon`.

### From start to end

These are the median seconds from the start of a program to its end, over three runs. They include loading packages,
compiling the model and sampling with the same settings. They leave out the build of the .NET program.

| Model | Axiotypic | nutpie | PyMC |
| --- | ---: | ---: | ---: |
| `schools` | 1.06 | 4.92 | 5.10 |
| `radon` | 2.68 | 5.10 | 6.19 |
| `logistic` | 7.73 | 17.7 | 25.1 |
| `items` | 14.7 | 13.3 | 23.2 |
| `visits` | 15.8 | 8.01 | 10.1 |
| `growth` | 13.2 | 8.30 | 13.0 |
| `curve` | 18.3 | 30.6 | 48.5 |
| `volatility` | 63.4 | 20.2 | 32.4 |

PyTensor keeps compiled code on disk, and earlier parts of the run had filled that cache. In a separate test with an
empty cache, both PyMC engines took 1 to 3 seconds longer on `radon` and 13 to 20 seconds longer on `curve`.

### Warnings and agreement

With the same settings, the 40 fits of each engine had 1 divergence for Axiotypic, 64 for nutpie and 44 for PyMC's own
NUTS. All of nutpie's were on `volatility`. With the defaults the counts are 2, 702 and 869. Part of that gap comes from
the settings, because Axiotypic's default target is 0.9 and the others use 0.8. The report lists every model with a
warning.

The report compares the mean of every coordinate and of its square with those from Axiotypic, 13,760 comparisons in all.
The largest difference is 4.2 standard errors. If the comparisons were independent, chance alone would give one that
large in about a third of such studies. In units of the posterior standard deviation, no difference is larger than
0.073.

### Limits

- This is one shared virtual machine. The repeats of one fit often differ by a factor of 1.5 or more, so read a ratio
  near 1 as no difference.
- These eight models are a selection, and five of them use simulated data. Another model can give another order.
- The effective sample size is for the worst coordinate. It is itself an estimate.
- PyMC can also use samplers that run on JAX or a graphics processor. This comparison leaves them out.

For the other tables, including the ranges and the fits with default settings, run this command from this directory:

```bash
dotnet run --file Compare.cs -c Release -- report results/xeon-2.3ghz-4vcpu.jsonl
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

## How the fits were timed

- **Work.** Each fit runs four chains on four processors and keeps 1,000 draws from each chain.
- **Matched settings.** Every engine uses 1,000 warmup steps and a target acceptance of 0.9.
- **Default settings.** Axiotypic uses 500 warmup steps and a target of 0.9. PyMC's own NUTS uses 1,000 and 0.8.
  `pm.sample` leaves both to nutpie, which uses 400 and 0.8.
- **Same target, different work.** Each engine adapts to the shape of the posterior in its own way during warmup. So the
  same target can lead to a different step size and a different number of steps.
- **Compilation is left out.** Each engine first fits the model without being recorded: three times for Axiotypic,
  because the .NET compiler keeps improving code over the first few fits, and once for the others. The launch times
  below include compilation.
- **Order.** The engines take turns, and the order rotates. No build or test ran at the same time.
- **The clock.** The time to sample ends when the draws are in memory. The time to convert them into the result that a
  user works with is separate. PyMC and nutpie put each draw on the scale of its parameter while they sample, and
  Axiotypic does so in the conversion. That took 0.5 to 64 ms, which is less than 2% of the time to sample.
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

The machine is a shared virtual machine with four processors of an Intel Xeon at 2.3 GHz, 15 GB of memory and Linux. The
versions are .NET SDK 11.0.101, Python 3.14.11, PyMC 6.5.1, nutpie 0.16.11 and numba 0.68.1. The runs are from
29 December 2026.

## Run it on your machine

You need the .NET SDK that `global.json` names and [uv](https://docs.astral.sh/uv/), which also installs the right
Python. From this directory, run the comparison and name the file after the machine:

```bash
dotnet run --file Compare.cs -c Release -- run results/my-machine.jsonl
```

The command installs the locked Python packages, checks that the models match, times everything and adds the rows to the
file. If you stop it, run it again to continue. It repeats only the part that it had not finished.

You can name parts and models to run less. This shows whether everything works, and took a minute and a half after the
build on a machine with four 2.3 GHz processors:

```bash
dotnet run --file Compare.cs -c Release -- run try.jsonl check matched gradients launch schools radon --repeats 1
```

Then compare the files of two or more machines:

```bash
dotnet run --file Compare.cs -c Release -- report results/xeon-2.3ghz-4vcpu.jsonl results/my-machine.jsonl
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
