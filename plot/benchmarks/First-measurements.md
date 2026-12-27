# First measurements for Typography, Drawing and Plot

Measured December 27, 2026 on an Intel Core i9-14900K with 24 physical cores, 32 logical cores and 128 GB of RAM.
Windows 11 x64, .NET SDK 11.0.101, runtime 11.0.1, Release JIT with the default runtime settings.
BenchmarkDotNet 0.16.0-preview.2 used one launch, three warmups and three measured iterations except as noted.
These are initial observations. There is no time or memory target.

## Text

[Typography](../../typography/benchmarks/Axiotypic.Typography.Benchmarks/TypographyBenchmarks.cs) loads the
756,072 bytes of DejaVu Sans 2.35 from memory. The label is `Température −12.5 °C` at size 16. The first line
uses a newly loaded face each time, with loading outside the timed operation. The repeated label reuses a face
and style that have already laid out the same text. All three measurements exclude process startup.

| Operation | Mean (µs) | Standard deviation (µs) | Allocated (KiB) |
| --- | ---: | ---: | ---: |
| Load font | 65.78 | 2.77 | 790.85 |
| First line | 65.44 | 4.74 | 138.65 |
| Repeated label | 4.55 | 0.01 | 10.02 |

The first line uses one invocation per iteration to preserve first use. BenchmarkDotNet warns that these
iterations are short. For that row alone we used 30 iterations and retained outliers.

## Pictures and figures

[Drawing](../../drawing/benchmarks/Axiotypic.Drawing.Benchmarks/DrawingBenchmarks.cs) writes one blue path
with evenly spaced x from 0 to 640 and y equal to `240 + 200 sin(x / 10)` on a 640 by 480 page.

[Plot](Axiotypic.Plot.Benchmarks/PlotBenchmarks.cs) uses the gallery's dose and response axes with a point layer.
For row i from 0 through N − 1 the dose is `10 i / (N − 1)` and the response is `2 dose + sin(i)`. Layout starts
with a prepared figure and makes a 640 by 480 picture with DejaVu Sans at size 12 and invariant labels.
Each SVG benchmark starts with a finished picture. It writes to `Stream.Null` to exclude storage and file I/O.
Allocations are managed bytes per operation, excluding the input, the setup and any reused buffers.

| Operation | Points | Mean (ms) | Standard deviation (ms) | Allocated (KiB) |
| --- | ---: | ---: | ---: | ---: |
| Drawing SVG | 1,000 | 0.048 | 0.0001 | 18.60 |
| Drawing SVG | 100,000 | 5.927 | 0.018 | 18.60 |
| Drawing SVG | 1,000,000 | 62.326 | 0.059 | 18.60 |
| Plot layout | 1,000 | 0.132 | 0.001 | 174.77 |
| Plot layout | 100,000 | 13.339 | 0.037 | 3,269.17 |
| Plot layout | 1,000,000 | 160.859 | 0.901 | 31,393.59 |
| Plot SVG | 1,000 | 0.179 | 0.002 | 48.03 |
| Plot SVG | 100,000 | 12.906 | 0.029 | 48.03 |
| Plot SVG | 1,000,000 | 133.293 | 0.223 | 48.03 |

## Repeat from the repository root

```shell
dotnet run -c Release --project typography/benchmarks/Axiotypic.Typography.Benchmarks -- --filter "*" --job short
dotnet run -c Release --project drawing/benchmarks/Axiotypic.Drawing.Benchmarks -- --filter "*" --job short
dotnet run -c Release --project plot/benchmarks/Axiotypic.Plot.Benchmarks -- --filter "*" --job short
dotnet run -c Release --project typography/benchmarks/Axiotypic.Typography.Benchmarks -- --filter "*FirstLine*" --job short --iterationCount 30 --warmupCount 3 --outliers DontRemove
```
