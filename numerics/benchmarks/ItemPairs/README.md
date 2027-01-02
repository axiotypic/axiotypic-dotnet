# Checking all the pairs of a long test

[Run.cs](Run.cs) times `ItemFit.CheckPairs` for 7,633 people and 680 items. Every second person answers all the items.
The others get about one item in seven, chosen at random. A test of 680 items has 230,860 pairs.

## Results

| Model | Threads | Seconds | Allocated |
| --- | ---: | ---: | ---: |
| Two-parameter | 1 | 94.7 | 341 MiB |
| Two-parameter | 4 | 28.4 | 822 MiB |
| Rasch | 1 | 96.6 | 345 MiB |
| Rasch | 4 | 30.6 | 826 MiB |

Each number is the median of three checks in one process, after a fit that is not timed. The machine is shared, and at
another time the check on four threads took about 21 seconds. The time grows with the number of people times the square
of the number of answers that each one gave.

The answers and the fit brought the process to a peak of 776 to 860 MiB. The checks raised that to between 808 and 1,008
MiB. The two-parameter check gave 225,663 of the pairs a p-value, and the Rasch check 229,700. In the others the model
expects fewer than two people with one of the four combinations of answers.

The machine was a shared cloud machine with four threads of an Intel Xeon at 2.1 GHz and Linux, .NET SDK 11.0.101 and
the Release JIT.

## Few answers from each person

A pair whose values take up much of the evidence needs a search for its size, and a search costs more than the sums.
That is common if each person answers five to eight items. None of the pairs above needed one. For up to 64 answers from
a person, the check also draws answers from the fit, to find how much of the evidence the other values take up.

For 60 items and 20,000 people, single runs of the two-parameter model on four threads took these times. They include
compilation by .NET:

| Answers from each person | Seconds |
| ---: | ---: |
| 5 | 2.0 |
| 7 | 4.8 |
| 9 | 2.5 |
| 15 | 3.5 |

The time of the searches grows with the number of answers times the number of items. For seven answers from each of
500,000 people and a bank of 680 items, that suggests about 20 minutes on this machine. We have not run that. For 50
answers from each of 5,000 people and 680 items, the check took 23 seconds.

## Run it

From the repository root, name the model and the number of threads:

```shell
dotnet run --file numerics/benchmarks/ItemPairs/Run.cs -c Release -- TwoParameter 4
```
