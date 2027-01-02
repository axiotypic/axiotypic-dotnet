# Train boosted trees on 33.5 million rows

[LargeTreeComparison.cs](Axiotypic.MachineLearning.Benchmarks/LargeTreeComparison.cs) fits boosted trees to made-up data
with 48 columns. Six hold numbers and 42 hold between 3 and 62 categories. One value in 32 is missing. About one label
in 17 is positive, and it depends on five of the columns. Each value follows from its row and column alone, so neither
method needs the whole matrix. The managed fit takes one column at a time as `float` or `short`. LightGBM takes blocks of
262,144 rows as `float`.

Each tree has at most 31 leaves and at least 100 rows per leaf. The learning rate is 0.1, and both methods use eight
workers and a sample of 65,536 rows to choose bins. Each keeps its own defaults for penalties and for categories, so the
trees differ.

## Run the comparison

Build the Release executable. Put the [LightGBM 4.7.0 library](https://pypi.org/project/lightgbm/4.7.0/#files) for your
processor beside it. Only this comparison needs LightGBM. Give the rows, trees and workers.

```shell
project=learning/benchmarks/Axiotypic.MachineLearning.Benchmarks
dotnet build "$project" -c Release
bench="$project/bin/Release/net11.0/Axiotypic.MachineLearning.Benchmarks"
"$bench" --large-trees managed 33500000 10 8
"$bench" --large-trees lightgbm 33500000 10 8
"$bench" --large-trees folds 3600000 10 5
```

The times leave out making the data. The peak is the largest working set of the process. It includes the runtime, the
labels and the columns or blocks that the program makes, so it is above the memory of the fit alone.

## Results on Windows

These runs are from January 2, 2027, on an Intel Core i9-14900K with 24 cores and 128 GB of memory. The machine ran
Windows 11, .NET SDK 11.0.101 with the Release JIT defaults, and LightGBM 4.7.0. Other work kept the processor about half
busy, so the times are rough. Repeat them on an idle machine before relying on the ratio.

| Method | Run | Bins (s) | 10 trees (s) | Peak (MiB) | Log loss |
| --- | ---: | ---: | ---: | ---: | ---: |
| LightGBM | 1 | 4.9 | 18.3 | 4,312 | 0.2072 |
| Managed | 2 | 3.7 | 66.8 | 4,634 | 0.2064 |
| Managed | 3 | 3.6 | 68.9 | 4,634 | 0.2064 |
| LightGBM | 4 | 4.9 | 19.6 | 4,312 | 0.2072 |

The managed trees took 3.6 times as long as LightGBM and needed 7% more memory. The log loss is that of the first 262,144
training rows. It checks that both methods learned about the same, not how well they predict new rows.

The [guide](../src/Axiotypic.MachineLearning.Trees/README.md#plan-the-memory) puts the table, the fit and the targets at
4,089 MiB. The rest is mostly the program's own columns, the rows that it predicts to check the loss, and memory that
.NET had yet to collect.

For each leaf, the managed trees add up every row again for every column. LightGBM adds up the smaller of two new leaves
and subtracts it from their parent to get the other. Subtraction saves time but adds rounding error.

## Five folds of 3.6 million rows

The table takes 165 MiB. A matrix of the same values would take 1,318 MiB as `double`, and each fold would copy most of
it.

| Workers | Five folds (s) | Before the folds (MiB) | Peak (MiB) |
| ---: | ---: | ---: | ---: |
| 1 | 110.0 | 266 | 1,236 |
| 5 | 40.2 | 265 | 1,508 |

The folds share the table. A test checks that 64 more columns do not add to the memory that the folds allocate.
