# Row block benchmarks

A compiled model evaluates a long likelihood [a block of rows at a time](../Custom-models.md#execution-and-validation).
These benchmarks compare that with whole vectors, where each operation runs over every row before the next one starts.

The figures are from 24 December 2026 on a shared virtual machine (four processors of an Intel Xeon at 2.3 GHz with
2 MiB of L2 cache each, Linux, .NET SDK 11.0.101 and .NET 11.0.1). Each case used one launch, with five warmup
iterations and ten measurement iterations. The target for an iteration was 200 ms. No build or test ran at the same time.
This command uses the same settings:

```bash
dotnet run -c Release --project bayesian/benchmarks/Axiotypic.Statistics.Bayesian.Benchmarks -- --filter "*" --launchCount 1 --warmupCount 5 --iterationCount 10 --iterationTime 200
```

In a separate check, two threads ran independent divisions on two of the four processors. Some pairs ran at full speed
and others at half speed, and the pairs changed between runs. The host may place two of its virtual processors on one
physical core. If so, these runs understate the gain from workers on a machine with a core for each. Measure on the
target hardware before you rely on a figure.

## One gradient on one thread

[GradientBenchmarks](Axiotypic.Statistics.Bayesian.Benchmarks/GradientBenchmarks.cs) evaluates a density and its gradient with 11
coefficients. Logistic has one observation per row. Groups adds a deviation for every ten rows. Counts uses the
log gamma function, so most of its time goes on arithmetic. No case allocated memory.

| Model | Rows | Whole vectors (µs) | StdDev (µs) | Blocks (µs) | StdDev (µs) | Blocks / whole |
| --- | ---: | ---: | ---: | ---: | ---: | ---: |
| Logistic | 4,096 | 99 | 2 | 92 | 3 | 0.93 |
| Logistic | 16,000 | 527 | 11 | 406 | 9 | 0.77 |
| Logistic | 64,000 | 3,812 | 34 | 1,812 | 27 | 0.48 |
| Logistic | 256,000 | 18,268 | 616 | 7,838 | 73 | 0.43 |
| Groups | 4,096 | 112 | 2 | 99 | 3 | 0.88 |
| Groups | 16,000 | 550 | 6 | 458 | 8 | 0.83 |
| Groups | 64,000 | 4,319 | 23 | 1,995 | 57 | 0.46 |
| Groups | 256,000 | 19,520 | 362 | 8,847 | 170 | 0.45 |
| Counts | 4,096 | 1,679 | 38 | 1,761 | 24 | 1.05 |
| Counts | 16,000 | 6,582 | 50 | 7,010 | 105 | 1.06 |
| Counts | 64,000 | 27,834 | 566 | 27,629 | 70 | 0.99 |
| Counts | 256,000 | 111,977 | 854 | 128,391 | 1,502 | 1.15 |

Blocks help one thread most when the whole vectors no longer fit in the processor's cache. They took less than half the
time for the first two models at 64,000 rows and more. They do not help Counts.

A second run of the Counts cases gave ratios of 1.05, 1.01, 1.05 and 0.88, in the order of the table. So Counts is about
5% slower in blocks at 4,096 rows, and the two runs disagree about 256,000 rows. The cause of the 5% is not known.

The benchmark also has cases with 1,000 rows, which the table leaves out. A factor with fewer than 4,096 rows never uses
blocks, so both columns ran the same code there. They differed by up to 7%, which shows how far apart two runs of the
same code can be on this machine.

## The threshold

Shorter runs compared several sizes. The repository does not hold the code for them. Between 1,500 and 3,000 rows,
blocks on one thread took about the same time as whole vectors, and with two workers they often took longer. From 4,096
rows they gained with two workers and with four. Counts gained from two workers even at 1,500 rows, because each of its
rows costs so much more. The threshold does not depend on the model, so it gives up that gain. Blocks of 512, 1,024 and
2,048 rows gave similar times.

## Many groups

Each part of a factor needs its own copy of the derivatives that all rows share, such as those of the groups. The number
of parts is limited so that the copies hold at most four values for each row. With only one part there is no copy.

A separate check timed models with 64 factors. The repository does not hold its code either. Each factor only looks up
4,096 random groups and adds them, so the copies are a large share of its cost. From 1,000 to 32,768 groups, blocks on
one thread took no longer than whole vectors, with one exception. At 8,192 groups they took about 1.9 ms in most runs,
against 1.0 ms. At 8,000 groups the two took the same time. The cause is not known.

## A NUTS run

[SamplingBenchmarks](Axiotypic.Statistics.Bayesian.Benchmarks/SamplingBenchmarks.cs) runs 100 warm-up transitions and 100 draws per
chain for the logistic model. Each chain takes one worker, and blocks use the workers that are left. The figures without
blocks come from the commit before [fe036bd](https://github.com/axiotypic/axiotypic-dotnet/commit/fe036bd5b4ba8069f6cbe6c88ee43d0776e2158d1821e55c7c65d969f9c515c7),
which added them.

| Chains | Rows | Workers | Without blocks (ms) | StdDev (ms) | With blocks (ms) | StdDev (ms) |
| ---: | ---: | ---: | ---: | ---: | ---: | ---: |
| 1 | 4,096 | 1 | 146 | 1 | 130 | 0 |
| 1 | 4,096 | 2 | 145 | 1 | 108 | 6 |
| 1 | 4,096 | 4 | 148 | 4 | 85 | 9 |
| 1 | 16,000 | 1 | 696 | 4 | 565 | 6 |
| 1 | 16,000 | 2 | 682 | 5 | 372 | 44 |
| 1 | 16,000 | 4 | 680 | 3 | 274 | 11 |
| 4 | 4,096 | 1 | 531 | 5 | 493 | 7 |
| 4 | 4,096 | 2 | 286 | 10 | 315 | 49 |
| 4 | 4,096 | 4 | 220 | 20 | 202 | 14 |
| 4 | 16,000 | 1 | 2,904 | 68 | 2,293 | 40 |
| 4 | 16,000 | 2 | 1,697 | 94 | 1,470 | 230 |
| 4 | 16,000 | 4 | 1,172 | 89 | 777 | 108 |

A single chain gains most, because without blocks it can use only one worker. With as many chains as workers, any gain
comes from the cache. Four chains with two workers took longer with blocks at 4,096 rows and less time at 16,000. Their
times varied so much between iterations that neither difference is clear.

Both versions took the same number of gradients in each case, from 1,341 to 5,459. Blocks round differently, so the
draws are not the same to the last bit. The first and last draws of each run differed by about 1e-6 at most.

With one worker, blocks allocate no more memory than whole vectors. An evaluation that workers share allocates about 2 KB.
