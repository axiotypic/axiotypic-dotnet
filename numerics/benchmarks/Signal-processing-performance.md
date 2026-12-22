# Fourier transforms and signal processing benchmarks

The tables give **mean ± standard deviation in microseconds** for a complete call.
Each benchmark reuses its destination and verifies its output in setup. Plan creation
is measured separately. All 72 calls other than plan creation measured zero managed
bytes per operation after warm-up. The array pool and the bounded signal plan cache
can allocate on a cold call.

## Fourier transforms

[FourierBenchmarks](Axiotypic.Numerics.Benchmarks/FourierBenchmarks.cs)
transforms a complex tone or a real cosine at bin 3. The inverse uses the precomputed
real spectrum. The plan columns include construction of the complex plan and its
tables. The three execution columns use the corresponding reusable plan.

| Length | Create complex plan | Plan allocation | Complex forward | Real forward | Real inverse |
| ---: | ---: | ---: | ---: | ---: | ---: |
| 64 | 0.334 ± 0.003 | 872 B | 0.446 ± 0.002 | 0.434 ± 0.016 | 0.616 ± 0.011 |
| 1009 | 35.18 ± 1.406 | 73640 B | 51.41 ± 1.029 | 40.22 ± 0.516 | 41.78 ± 0.639 |
| 1024 | 3.833 ± 0.016 | 12392 B | 9.642 ± 0.065 | 8.196 ± 0.109 | 10.82 ± 0.022 |
| 16384 | 64.18 ± 0.255 | 196787 B | 224.80 ± 2.736 | 161.36 ± 6.235 | 159.40 ± 1.093 |

The 1,009-sample prime case uses Bluestein convolution with a workspace of length
2,048. The 1,024-sample power-of-two case uses radix-2 butterflies directly.
Its real transform runs a complex transform of length 512. Use the original
signal length when the frequency grid matters.

## Linear products

[SignalBenchmarks](Axiotypic.Numerics.Benchmarks/SignalBenchmarks.cs) measures
full linear products of two deterministic mixtures of sinusoids. The direct
method computes overlapping dot products. The FFT method pads to a power of two
at least as large as the full output. Each algorithm runs in a separate process.
The last column records which fixed method matched Auto sample for sample
for each input size. Timings vary between processes. For example, at 8,192
samples the short-kernel Auto and Direct calls gave identical results, but
their means differed by 19% in this run.

### Convolution of equal-length inputs

| Samples per input | Direct | FFT | Auto | Method selected |
| ---: | ---: | ---: | ---: | :--- |
| 64 | 0.526 ± 0.009 | 3.051 ± 0.074 | 0.531 ± 0.005 | Direct |
| 512 | 19.95 ± 0.095 | 27.07 ± 0.469 | 18.88 ± 0.202 | Direct |
| 768 | 47.63 ± 0.639 | 54.62 ± 0.680 | 43.89 ± 0.261 | Direct |
| 896 | 60.00 ± 0.542 | 52.94 ± 0.356 | 52.71 ± 0.140 | FFT |
| 1024 | 85.58 ± 3.566 | 53.15 ± 0.427 | 53.22 ± 0.848 | FFT |
| 4096 | 1572.09 ± 16.09 | 232.96 ± 3.389 | 241.58 ± 10.20 | FFT |
| 8192 | 7339.97 ± 125.40 | 493.96 ± 2.184 | 502.22 ± 8.307 | FFT |

Both 768 and 896 samples pad to 2,048. Auto selects Direct for the 589,824
products at 768 samples and FFT for the 802,816 products at 896. The threshold
is 32 × 2,048 × 11 = 720,896 products. At 8,192 samples, the FFT was about
14.9 times as fast as the direct method.

### Cross-correlation with a 17-sample kernel

| Signal length | Direct | FFT | Auto | Method selected |
| ---: | ---: | ---: | ---: | :--- |
| 64 | 0.235 ± 0.001 | 2.975 ± 0.032 | 0.243 ± 0.004 | Direct |
| 512 | 1.620 ± 0.025 | 27.69 ± 1.783 | 1.612 ± 0.018 | Direct |
| 768 | 2.452 ± 0.009 | 25.52 ± 0.175 | 2.556 ± 0.015 | Direct |
| 896 | 2.732 ± 0.007 | 25.36 ± 0.162 | 2.775 ± 0.015 | Direct |
| 1024 | 3.401 ± 0.057 | 52.11 ± 0.214 | 3.154 ± 0.042 | Direct |
| 4096 | 14.80 ± 0.642 | 231.26 ± 2.644 | 13.69 ± 0.149 | Direct |
| 8192 | 31.01 ± 0.902 | 493.86 ± 8.908 | 25.17 ± 0.554 | Direct |

The direct calculation was faster for every measured signal length with this
short kernel. The automatic choice accounts for both input lengths and the
requested output size.

## Autocovariance of 8,192 samples

[AutocovarianceBenchmarks](Axiotypic.Numerics.Benchmarks/SignalBenchmarks.cs)
uses samples alternating between +0.25 and −0.25. Each call centers the input
and returns all lags from zero to the specified maximum with the fixed divisor
8,192. Setup checks every result against the alternating sequence's analytical
autocovariance.

| Maximum lag | Direct | FFT | Auto | Method selected |
| ---: | ---: | ---: | ---: | :--- |
| 8 | 63.51 ± 2.957 | 449.87 ± 15.29 | 63.31 ± 1.173 | Direct |
| 128 | 179.63 ± 2.698 | 544.63 ± 7.654 | 192.80 ± 7.247 | Direct |
| 384 | 417.85 ± 7.080 | 405.36 ± 4.180 | 453.82 ± 23.80 | Direct |
| 512 | 557.08 ± 14.57 | 450.25 ± 4.219 | 434.40 ± 10.50 | FFT |
| 1024 | 975.80 ± 33.22 | 547.85 ± 1.761 | 451.26 ± 7.022 | FFT |
| 8191 | 3689.13 ± 94.84 | 483.76 ± 5.129 | 443.12 ± 2.147 | FFT |

The direct method was faster at lags 8 and 128. At lag 384 the FFT was about
3% faster, though Auto still chose Direct. At lag 512 Auto switched to FFT.
Across all 8,192 lags, the FFT was about 7.6 times as fast as the direct method.
A caller that needs only a few lags can pass `maxLag` to avoid the full calculation.

## Automatic selection

For a padded length p, the implementation compares the estimated number of
overlapping products with 32 p log₂(p) for binary operations and 16 p log₂(p)
for autocovariance and autocorrelation. The latter reuse one spectrum.
The factors approximate the measured crossovers and can vary in suitability
with hardware, padding and signal lengths. Specify `ConvolutionMethod.Direct`
or `ConvolutionMethod.Fft` to fix the method.

## Reproduce

Run from the repository root. BenchmarkDotNet 0.16.0-preview.2 ran 76 cases on
Windows 11, Intel Core Ultra 9 285H, .NET 11.0.1 x64 and SDK 11.0.101. This
short job used one process launch per case, three warm-ups and five measured
iterations targeting 150 ms each. These local timings are indicative.

```powershell
dotnet run -c Release --project numerics/benchmarks/Axiotypic.Numerics.Benchmarks -- `
    --filter "*FourierBenchmarks*" "*SignalBenchmarks*" "*AutocovarianceBenchmarks*" `
    --job Short --warmupCount 3 --iterationCount 5 --iterationTime 150 --unrollFactor 1 `
    --artifacts BenchmarkDotNet.Artifacts/SignalProcessing
```

See [Fourier transforms, convolution and correlation](../Signal-processing.md)
for signal conventions and examples.
