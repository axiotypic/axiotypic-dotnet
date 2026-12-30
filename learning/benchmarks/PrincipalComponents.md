# Time and memory of principal components

After the first call in a process, a fit took 14 ms for 10,000 rows and 20 columns, and 295 ms for 100,000 rows and 50
columns. The larger fit raised the peak memory of the process by 89 MiB. The matrix itself takes 38 MiB, and the fit
makes two copies of it.

The fit decomposes the centered rows. The usual alternative decomposes their covariance matrix. On the four matrices
with more rows than columns, that was 2.3 to 5.8 times as fast. On 100 rows and 2,000 columns, it took 9 times as
long and raised the peak by 138 MiB instead of 11 MiB. It also loses small variances. A
[test](../test/Axiotypic.MachineLearning.Tests/PrincipalComponentsTests.cs) has two columns for which the covariance
matrix gives a second variance of zero, and the fit gets it right to a relative error below 10⁻⁶.

| Rows | Columns | Method | First fit, ms | Later fits, ms | Allocated per fit, MiB | Peak memory, MiB |
| ---: | ---: | --- | ---: | ---: | ---: | ---: |
| 1,000 | 10 | `Fit` | 90 | 0.99 | 0.16 | 36 |
| 1,000 | 10 | Covariance | 52 | 0.18 | 0.08 | 36 |
| 10,000 | 20 | `Fit` | 167 | 13.7 | 3.1 | 45 |
| 10,000 | 20 | Covariance | 112 | 2.4 | 1.5 | 41 |
| 100,000 | 50 | `Fit` | 752 | 295 | 76 | 160 |
| 100,000 | 50 | Covariance | 256 | 127 | 38 | 115 |
| 1,000 | 200 | `Fit` | 794 | 123 | 3.7 | 50 |
| 1,000 | 200 | Covariance | 289 | 26 | 2.4 | 45 |
| 100 | 2,000 | `Fit` | 394 | 134 | 4.8 | 46 |
| 100 | 2,000 | Covariance | 2,021 | 1,252 | 93 | 173 |

A process that only made the data had a peak of 33 to 35 MiB, or 71 MiB for 100,000 rows. The first fit includes
compilation by the runtime. `TransformInto` projected 100,000 rows of 50 columns onto five components in 24 ms and
allocated nothing.

## Repeat the measurement

Run [PrincipalComponents.cs](PrincipalComponents.cs) from the repository root. It takes about 80 seconds.

```shell
dotnet run --file learning/benchmarks/PrincipalComponents.cs -c Release --
```

This run used Release JIT with the default runtime settings, SDK 11.0.101 and .NET 11.0.1. The computer was a Linux x64
virtual machine with four processors of an Intel Xeon at 2.60 GHz. Nothing else was running.

Each row of the table is the median of three processes. A process makes the data, times the first fit and reads its peak
memory from the operating system. It then repeats the fit for one second, but at least three times, and reports the
median. The rows vary mostly in five shared directions, with noise in every column, and each fit keeps five components.
The program prints the total variance, so that you can check that the two methods agree.
