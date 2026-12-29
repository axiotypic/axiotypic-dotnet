# NUTS compared with PyMC

How fast is NUTS in Axiotypic next to PyMC on models that people fit, and do the two give the same answers?

PyMC can sample in two ways. It has its own NUTS, written in Python with a compiled gradient. It can also call
[nutpie](https://github.com/pymc-devs/nutpie), a sampler written in Rust. Since version 6, `pm.sample` picks nutpie when
it is installed. This comparison times both.

The timed runs are not complete, so this page has no results yet.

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
- **Same target, different work.** nutpie computes the acceptance rate in another way. So the same target can lead to a
  different step size and a different number of steps. The time per step and per gradient does not depend on this.
- **Compilation is left out.** Each engine first fits the model without being recorded: three times for Axiotypic,
  because the .NET compiler keeps improving code over the first few fits, and once for the others. The launch times
  below include compilation.
- **Order.** The engines take turns, and the order rotates. No build or test ran at the same time.
- **The clock.** The time to sample ends when the draws are in memory. The time to convert them into the result that a
  user works with is separate. PyMC and nutpie put each draw on the scale of its parameter while they sample, and
  Axiotypic does so in the conversion. That took 1 to 10 ms on the three models where it was measured.
- **PyMC's own NUTS.** It compiles again in every call, so the table uses the sampling time that PyMC reports. That leaves
  out compilation, but it includes about 1 to 2 seconds to start four worker processes, which dominates the small models.
- **Threads.** Each chain gets one thread for matrix routines, because four chains share four processors. PyMC intends
  this for its own chains, but on Linux with Python 3.14 its limit came too early to take effect. For the Gaussian
  process, that made PyMC's own NUTS about 60 times slower: 176 seconds instead of 3 for the same short run. So the
  harness sets `OPENBLAS_NUM_THREADS=1`, and you may want to do the same. By default PyMC allows each chain of nutpie
  four threads.

The main measure is the effective sample size per second (ESS/s). Draws from NUTS are correlated, so 4,000 draws carry
the information of fewer independent ones. The effective sample size estimates that smaller number. The tables give it
for the worst coordinate of the model, because a fit is only as good as its worst estimate. The same Axiotypic code
scores the draws of all three engines. On the same draws, it matched ArviZ to at least five digits.

A fast fit can still be a poor one. The report marks fits with divergences, draws at the depth limit, an R-hat above 1.01
or an effective sample size below 400. The last two are the limits that
[Vehtari and others (2021)](https://doi.org/10.1214/20-BA1221) recommend. A divergence means that the sampler could not
follow the shape of the posterior at some point. An R-hat well above 1 means that the chains do not agree yet.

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
- Read the warning under the first table. It names the versions, inputs, settings and code that differ between the files.
  A change to the source of a library counts as a different version.
- Read the table of sampler warnings before you rely on a ratio with a `!`.

Each file starts with a row about the machine: its processor, operating system, versions and library commit. It holds no
computer name or user name, so you can add the file to `results` in a pull request.

The locked packages have ready-made builds for Linux x64, Windows x64 and Macs with Apple silicon. Elsewhere, some must
be compiled first, which can fail: PyTensor on Linux arm64, nutpie and others on Windows arm64, and numba on Macs with an
Intel processor. Linux x64 and Windows x64 have been tested.
