# Checking all the pairs of a long test

[Run.cs](Run.cs) times `ItemFit.CheckPairs` for 7,633 people and 680 items. Every second person answers all the items.
The others get about one item in seven, chosen at random. A test of 680 items has 230,860 pairs.

## Results

| Model | Threads | Seconds | Allocated |
| --- | ---: | ---: | ---: |
| Two-parameter | 1 | 77.1 | 414 MB |
| Two-parameter | 4 | 21.1 | 1,136 MB |
| Rasch | 1 | 77.8 | 415 MB |
| Rasch | 4 | 21.9 | 1,136 MB |

Each number is the median of three checks in one process, after a fit that is not timed. The time grows with the number
of people times the square of the number of answers that each one gave.

The answers and the fit brought the process to a peak of 771 to 837 MB. The checks raised that to between 808 and 918 MB.
The two-parameter check gave 225,663 of the pairs a p-value, and the Rasch check 229,700. In the others the model expects
fewer than two people with one of the four combinations of answers.

The machine was a shared cloud machine with four threads of an Intel Xeon at 2.1 GHz and Linux, .NET SDK 11.0.101 and
the Release JIT.

## Few answers from each person

A pair whose values take up much of the evidence needs a search for its size, and a search costs more than the sums. That
is common if each person answers five to eight items. None of the pairs above needed one. For 60 items and 20,000 people,
single runs of the two-parameter model on four threads took these times. They include compilation by .NET:

| Answers from each person | Seconds |
| ---: | ---: |
| 5 | 2.4 |
| 7 | 3.9 |
| 9 | 1.0 |
| 15 | 1.3 |

The time of the searches grows with the number of answers times the number of items. For seven answers from each of
500,000 people and a bank of 680 items, that suggests about 15 minutes on this machine. We have not run that.

## Run it

From the repository root, name the model and the number of threads:

```shell
dotnet run --file numerics/benchmarks/ItemPairs/Run.cs -c Release -- TwoParameter 4
```
