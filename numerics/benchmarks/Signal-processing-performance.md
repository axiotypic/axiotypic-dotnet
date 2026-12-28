# Fourier transforms and signal processing benchmarks

The tables give **mean ± standard deviation in microseconds** for a complete call. Each benchmark reuses its
destination and verifies its output in setup. Plan creation is measured separately. All 72 calls other than plan
creation measured zero managed bytes per operation after warm-up. The array pool and the bounded signal plan
cache can allocate on a cold call.

## Fourier transforms

[FourierBenchmarks](Axiotypic.Numerics.Benchmarks/FourierBenchmarks.cs) transforms a complex tone or a real cosine at
bin 3. The inverse uses the precomputed real spectrum. The plan columns include construction of the complex plan and its
tables. The three execution columns use the corresponding reusable plan.

| Length | Create complex plan | Plan allocation | Complex forward | Real forward | Real inverse |
| ---: | ---: | ---: | ---: | ---: | ---: |
| 64 | 0.228 ± 0.001 | 1384 B | 0.338 ± 0.001 | 0.228 ± 0.000 | 0.378 ± 0.001 |
| 1009 | 30.67 ± 0.190 | 90024 B | 50.12 ± 0.142 | 36.13 ± 0.256 | 37.55 ± 0.062 |
| 1024 | 3.763 ± 0.010 | 20584 B | 8.118 ± 0.020 | 4.952 ± 0.002 | 7.123 ± 0.012 |
| 16384 | 63.48 ± 0.835 | 327784 B | 199.14 ± 0.403 | 108.42 ± 0.134 | 144.08 ± 0.028 |

The 1,009-sample prime case uses Bluestein convolution with a workspace of length 2,048. The 1,024-sample power-of-two
case uses radix-2 butterflies directly. Its real transform runs a complex transform of length 512. Use the original
signal length when the frequency grid matters.

The times of transforms, and of the FFT method below, are older than the current code, which computes two butterflies at
a time with SIMD. On a shared x64 Linux machine, a complex transform of 1,024 values took about half as long as before.
The FFT therefore overtakes direct products a little earlier than the tables show.

## Linear products

[SignalBenchmarks](Axiotypic.Numerics.Benchmarks/SignalBenchmarks.cs) measures full linear products of two deterministic
mixtures of sinusoids. The direct method computes overlapping dot products. The FFT method pads to a power of two at
least as large as the full output. Each algorithm runs in a separate process. The last column records which fixed method
matched Auto sample for sample for each input size. Timings vary between processes. For example, at 1,024 samples the
short-kernel Auto and Direct calls gave identical results, but their means differed by 12% in this run.

### Convolution of equal-length inputs

| Samples per input | Direct | FFT | Auto | Method selected |
| ---: | ---: | ---: | ---: | :--- |
| 64 | 0.547 ± 0.002 | 1.917 ± 0.002 | 0.533 ± 0.002 | Direct |
| 512 | 20.17 ± 0.030 | 18.38 ± 0.019 | 18.37 ± 0.030 | FFT |
| 768 | 46.71 ± 0.014 | 38.55 ± 0.016 | 38.55 ± 0.037 | FFT |
| 896 | 63.55 ± 0.041 | 38.69 ± 0.025 | 38.73 ± 0.043 | FFT |
| 1024 | 84.03 ± 0.094 | 38.94 ± 0.020 | 39.01 ± 0.028 | FFT |
| 4096 | 1661.16 ± 1.736 | 177.13 ± 0.322 | 176.67 ± 0.552 | FFT |
| 8192 | 6955.81 ± 9.089 | 383.06 ± 0.179 | 384.98 ± 0.570 | FFT |

At 64 samples the inputs pad to 128, and the 4,096 products are below the threshold of 24 × 128 × 7 = 21,504
products, so Auto selects Direct. At 512 samples they pad to 1,024, and the 262,144 products exceed 24 × 1,024
× 10 = 245,760, so Auto selects the FFT, which was about 9% faster there. At 8,192 samples, the FFT was about 18
times as fast as the direct method.

### Cross-correlation with a 17-sample kernel

| Signal length | Direct | FFT | Auto | Method selected |
| ---: | ---: | ---: | ---: | :--- |
| 64 | 0.250 ± 0.001 | 1.958 ± 0.001 | 0.253 ± 0.001 | Direct |
| 512 | 1.604 ± 0.007 | 17.95 ± 0.021 | 1.601 ± 0.001 | Direct |
| 768 | 2.398 ± 0.002 | 18.21 ± 0.028 | 2.383 ± 0.003 | Direct |
| 896 | 2.755 ± 0.007 | 18.39 ± 0.002 | 2.770 ± 0.012 | Direct |
| 1024 | 3.838 ± 0.003 | 38.21 ± 0.065 | 3.425 ± 0.009 | Direct |
| 4096 | 13.66 ± 0.045 | 173.14 ± 0.292 | 14.75 ± 0.015 | Direct |
| 8192 | 27.77 ± 0.050 | 375.96 ± 0.689 | 29.35 ± 0.092 | Direct |

The direct calculation was faster for every measured signal length with this short kernel. The automatic choice accounts
for both input lengths and the requested output size.

## Autocovariance of 8,192 samples

[AutocovarianceBenchmarks](Axiotypic.Numerics.Benchmarks/AutocovarianceBenchmarks.cs) alternates +0.25 and −0.25.
Each call centers the input and returns all lags from zero to the specified maximum with the fixed divisor 8,192.
Setup checks every result against the alternating sequence's analytical autocovariance.

| Maximum lag | Direct | FFT | Auto | Method selected |
| ---: | ---: | ---: | ---: | :--- |
| 8 | 50.09 ± 0.067 | 297.59 ± 0.332 | 49.99 ± 0.073 | Direct |
| 128 | 144.99 ± 0.465 | 298.28 ± 0.208 | 145.09 ± 0.286 | Direct |
| 384 | 343.63 ± 0.185 | 298.46 ± 0.338 | 302.15 ± 0.477 | FFT |
| 512 | 441.58 ± 0.227 | 298.36 ± 0.712 | 303.79 ± 0.442 | FFT |
| 1024 | 806.43 ± 0.785 | 298.06 ± 0.086 | 306.65 ± 2.076 | FFT |
| 8191 | 3398.46 ± 4.032 | 304.19 ± 0.407 | 306.24 ± 0.726 | FFT |

The direct method was faster at lags 8 and 128. The inputs pad to 16,384, so the threshold is 12 × 16,384 × 14 =
2,752,512 products. Lag 384 needs 3,080,000, and Auto selects the FFT, which was about 13% faster there. Across all
8,192 lags, the FFT was about 11 times as fast as the direct method. A caller that needs only a few lags can pass
`maxLag` to avoid the full calculation.

## Automatic selection

For a padded length p, the implementation compares the estimated number of overlapping products with 24 p log₂(p)
for binary operations and 12 p log₂(p) for autocovariance and autocorrelation. The latter reuse one spectrum. In
separate sweeps on the processor below, with signals of up to 32,768 samples, the FFT overtook direct products at
about 22 to 25 p log₂(p) for convolution and correlation, and at about 11 to 13 p log₂(p) for autocovariance. The
factors approximate those crossovers and can vary in suitability with hardware, padding and signal lengths.

Those sweeps are older than the SIMD butterflies too, so the FFT can now overtake direct products sooner. Specify
`ConvolutionMethod.Direct` or `ConvolutionMethod.Fft` to fix the method.

## Reproduce

Run from the repository root. BenchmarkDotNet 0.16.0-preview.2 ran 76 cases on Windows 11, Intel Core Ultra 9 285H,
.NET 11.0.1 x64 and SDK 11.0.101. This short job used one process launch per case on two performance cores, which
`--affinity 12288` selects on that processor. Leave that option out on another. Each case had three warm-ups and five
measured iterations targeting 150 ms each. These local timings are indicative.

```powershell
dotnet run -c Release --project numerics/benchmarks/Axiotypic.Numerics.Benchmarks -- `
    --filter "*FourierBenchmarks*" "*SignalBenchmarks*" "*AutocovarianceBenchmarks*" `
    --job Short --warmupCount 3 --iterationCount 5 --iterationTime 150 --unrollFactor 1 `
    --affinity 12288 --artifacts BenchmarkDotNet.Artifacts/SignalProcessing
```

See [Fourier transforms, convolution and correlation](../Signal-processing.md) for signal conventions and examples.
