# Row block benchmarks

A compiled model evaluates a long likelihood [a block of rows at a time](../src/Axiotypic.Bayesian/README.md#execution-and-validation).
These benchmarks compare that with whole vectors, where each operation runs over every row before the next one starts.

The figures are from 24 December 2026 on a shared virtual machine (four processors of an Intel Xeon at 2.3 GHz with
2 MiB of L2 cache each, Linux, .NET SDK 11.0.101 and .NET 11.0.1). Each case used one launch, with five warmup
iterations and ten measurement iterations. The target for an iteration was 200 ms. No build or test ran at the same time.

In a separate check, two threads ran independent divisions on two of the four processors. Some pairs ran at full speed
and others at half speed, and the pairs changed between runs. The host may place two of its virtual processors on one
physical core. If so, these runs understate the gain from workers on a machine with a core for each. Measure on the
target hardware before you rely on a figure.

## One gradient on one thread

[GradientBenchmarks](Axiotypic.Bayesian.Benchmarks/GradientBenchmarks.cs) evaluates a density and its gradient with 11
coefficients. Logistic has one observation per row. Groups adds a deviation for every ten rows. Counts uses the
log gamma function, so most of its time goes on arithmetic. No case allocated memory.

| Model | Rows | Whole vectors (µs) | StdDev (µs) | Blocks (µs) | StdDev (µs) | Blocks / whole |
| --- | ---: | ---: | ---: | ---: | ---: | ---: |
| Logistic | 4,096 | 94 | 2 | 95 | 6 | 1.02 |
| Logistic | 16,000 | 581 | 12 | 409 | 10 | 0.70 |
| Logistic | 64,000 | 4,109 | 160 | 1,832 | 78 | 0.45 |
| Logistic | 256,000 | 19,554 | 1,025 | 8,692 | 346 | 0.45 |
| Groups | 4,096 | 113 | 3 | 91 | 4 | 0.80 |
| Groups | 16,000 | 640 | 5 | 467 | 4 | 0.73 |
| Groups | 64,000 | 5,829 | 306 | 2,071 | 47 | 0.36 |
| Groups | 256,000 | 23,229 | 336 | 10,353 | 939 | 0.45 |
| Counts | 4,096 | 1,580 | 29 | 1,724 | 19 | 1.09 |
| Counts | 16,000 | 6,802 | 208 | 6,920 | 130 | 1.02 |
| Counts | 64,000 | 27,710 | 316 | 27,630 | 341 | 1.00 |
| Counts | 256,000 | 115,543 | 1,520 | 115,258 | 2,403 | 1.00 |

Blocks help one thread most when the whole vectors no longer fit in the processor's cache. They took less than half the
time for the first two models at 64,000 rows and more. They do not help Counts, and at 4,096 rows it took 9% longer. The
cause of that is not known.

Both columns run whole vectors at 1,000 rows, because a factor with fewer than 4,096 rows never uses blocks. The two
differed by up to 9% there, which shows how far apart two runs of the same code can be on this machine.

## The threshold

Shorter runs compared several sizes before the threshold was set. Between 1,500 and 3,000 rows, blocks on one thread
took about the same time as whole vectors, and with two workers they often took longer. From 4,096 rows they gained with
two workers and with four. Counts gained from two workers even at 1,500 rows, because each of its rows costs so much
more. The threshold does not depend on the model, so it gives up that gain. Blocks of 512, 1,024 and 2,048 rows gave
similar times.

## A NUTS run

[SamplingBenchmarks](Axiotypic.Bayesian.Benchmarks/SamplingBenchmarks.cs) runs 100 warm-up transitions and 100 draws per
chain for the logistic model. Each chain takes one worker, and blocks use the workers that are left. The figures without
blocks come from the commit before they were added.

| Chains | Rows | Workers | Without blocks (ms) | StdDev (ms) | With blocks (ms) | StdDev (ms) |
| ---: | ---: | ---: | ---: | ---: | ---: | ---: |
| 1 | 4,096 | 1 | 153 | 6 | 147 | 7 |
| 1 | 4,096 | 2 | 153 | 5 | 110 | 6 |
| 1 | 4,096 | 4 | 148 | 2 | 91 | 8 |
| 1 | 16,000 | 1 | 710 | 31 | 551 | 7 |
| 1 | 16,000 | 2 | 756 | 29 | 393 | 39 |
| 1 | 16,000 | 4 | 684 | 10 | 270 | 12 |
| 4 | 4,096 | 1 | 529 | 8 | 465 | 9 |
| 4 | 4,096 | 2 | 337 | 63 | 305 | 49 |
| 4 | 4,096 | 4 | 215 | 34 | 168 | 18 |
| 4 | 16,000 | 1 | 2,779 | 50 | 2,379 | 110 |
| 4 | 16,000 | 2 | 1,498 | 32 | 1,541 | 237 |
| 4 | 16,000 | 4 | 1,045 | 34 | 844 | 73 |

A single chain gains most, because without blocks it can use only one worker. With as many chains as workers, any gain
comes from the cache. Four chains with two workers at 16,000 rows showed none, and the time varied a lot between
iterations.

Both versions took the same number of gradients in each case, from 1,341 to 5,459. Blocks round differently, so the
draws are not the same to the last bit. The first and last draws of each run differed by about 1e-6 at most.

With one worker, blocks allocate no more memory than before. An evaluation that workers share allocates about 2 KB.
