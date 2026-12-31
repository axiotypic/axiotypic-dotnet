# Fitting the items of a long test

[Run.cs](Run.cs) times `ItemResponseModel.Fit` for 7,633 people and 680 items. Every second person answers all the
items. The others get about one item in seven, chosen at random. That makes about 2.97 million answers.

## Results

| Model | Threads | Seconds | Allocated |
| --- | ---: | ---: | ---: |
| Two-parameter | 1 | 6.6 | 510 MB |
| Two-parameter | 4 | 2.9 | 667 MB |
| Rasch | 1 | 3.1 | 239 MB |
| Rasch | 4 | 1.4 | 292 MB |

Each number is the median of the last four fits of a process that made five. The first one took 1.4 to 3.0 seconds
longer, because .NET was still compiling. All fits started with 61 nodes, added more until they had 481, and set no item
aside.

The answers alone brought the process to 449 MB. After five two-parameter fits its peak was 861 MB on one thread and
1,151 MB on four. For the Rasch model it was 771 and 717 MB.

The machine was a shared cloud machine with four threads of an Intel Xeon at 2.1 GHz and Linux, .NET SDK 11.0.101 and
the Release JIT.

## What the errors cost

`Fit` has no option to leave out the errors, because they are almost free. They need the inverse of a table with two
rows for each item. The fit needs the same table and its factor for the last Newton steps, and to find items that the
answers cannot place. The inverse of 1,360 rows took 0.15 seconds and 14 MB, which is about 5% of a two-parameter fit.

## Items to set aside

The fit removes such items one at a time and starts again from the values it has. Three more items show the cost. Only
the 12, 52 and 92 people with the highest abilities said yes to them. One fit on four threads then took 22 seconds and
allocated 3.1 GB. It set aside the first of the three. The second got a discrimination of 53, and so steep an item needs
1,921 nodes.

## Run it

From the repository root, name the model, the number of threads and the number of steep items:

```shell
dotnet run --file numerics/benchmarks/ItemFit/Run.cs -c Release -- TwoParameter 4 0
```

Time the inverse:

```shell
dotnet run --file numerics/benchmarks/ItemFit/Run.cs -c Release -- inverse
```
