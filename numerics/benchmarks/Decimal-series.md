# Decimal series

Run the comparison from the repository root.

```sh
dotnet run -c Release --project numerics/benchmarks/Axiotypic.Numerics.Benchmarks -- --filter "*Decimal*Benchmarks*" --job Short --inProcess --warmupCount 2 --iterationCount 3
```

This sample used .NET 11 on Windows x64. Each frame contained one column of 1,024 copies
of 42.5. Both numeric types produced the same length of JSON. Serialization includes creating
the UTF-8 byte array. Deserialization reads a prebuilt array using source-generated metadata.
Times are indicative means from a short run. Use repeated runs on the target machine for
throughput decisions.

| Operation per frame | Double time | Decimal time | Double allocated | Decimal allocated |
| --- | ---: | ---: | ---: | ---: |
| Iterate typed span | 0.23 µs | 1.18 µs | 0 B | 0 B |
| Read cells with `GetValue` | 1.61 µs | 6.39 µs | 0 B | 32,768 B |
| Read cells through rows | 2.83 µs | 8.54 µs | 0 B | 32,768 B |
| Write frame JSON | 37.58 µs | 18.50 µs | 5,248 B | 5,248 B |
| Read frame JSON | 31.24 µs | 31.75 µs | 8,800 B | 16,992 B |

`Unsafe.SizeOf<SeriesValue>()` was 24 bytes both in 0.9.0 and with decimal support.
Decimal cells use the existing reference field and box once per read in this benchmark.
Choose a typed span for repeated calculations on the same column.

The mean benchmark used 1,024 copies of 1.0000000000000001. The raw decimal span kernel
took 2.10 µs and allocated no memory. The F# `Measured.meanDecimal` call runs the same kernel
on the caller's array, without a copy, so it also allocates no memory. It leaves the array
unchanged and restores the compile-time unit on the result.
