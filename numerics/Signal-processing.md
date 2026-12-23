# Fourier transforms, convolution and correlation

The `Axiotypic.Numerics.SignalProcessing` namespace in `Axiotypic.Numerics` works
with one-dimensional spans of `double` or `System.Numerics.Complex`. All algorithms
are managed. For a series, pass `series.AsReadOnlySpan()`.

| Task | API | Output length |
| --- | --- | --- |
| Transform complex samples or invert a full spectrum | `Fourier.Forward`, `Fourier.Inverse` | n |
| Transform real samples | `Fourier.RealForward` | floor(n/2) + 1 |
| Reconstruct a real signal | `Fourier.RealInverse` | Original n |
| Label bins in cycles per unit of sample spacing | `Fourier.Frequencies`, `Fourier.RealFrequencies` | Same as the corresponding spectrum |
| Move zero frequency to the center or back | `Fourier.Shift`, `Fourier.InverseShift` | Same as input |
| Filter a real signal | `Signal.Convolve` | Depends on mode |
| Find the relative displacement of two real signals | `Signal.Correlate`, `Signal.CorrelationLags` | Depends on mode |
| Measure dependence within one signal | `Signal.Autocovariance`, `Signal.Autocorrelation` | maxLag + 1 |

## Transform a real signal

Eight samples at 8 Hz contain two cycles of a cosine. Bin 2 therefore
represents 2 Hz. With the default normalization the two conjugate bins of
the full spectrum each have magnitude 4.

```csharp
using Axiotypic.Numerics.SignalProcessing;

double[] samples = [1, 0, -1, 0, 1, 0, -1, 0];
var spectrum = Fourier.RealForward(samples);
var hertz = Fourier.RealFrequencies(samples.Length, spacing: 1.0 / 8);
var frequency = hertz[2];             // 2
var amplitude = spectrum[2].Magnitude; // 4
var restored = Fourier.RealInverse(spectrum, samples.Length);
```

The real transform stores bins 0 through floor(n/2). The remaining bins are the
complex conjugates of their positive-frequency partners. Pass the original
length when inverting. For example, lengths 8 and 9 both produce five bins.
The inverse ignores the finite imaginary part of bin zero (DC) and, for an
even length, of the last bin (Nyquist). The last bin of an odd-length signal
can have a nonzero imaginary part.

### Conventions

The forward transform sums x[j] exp(−2πijk/n) and the inverse uses the
positive exponent. Select the same `FourierNormalization` in both directions.

| Setting | NumPy and SciPy norm | Forward multiplier | Inverse multiplier |
| --- | --- | ---: | ---: |
| `Backward` (default) | `backward` | 1 | 1/n |
| `Forward` | `forward` | 1/n | 1 |
| `Ortho` | `ortho` | 1/√n | 1/√n |

With `Ortho` the sum of squared magnitudes of a full spectrum equals the
signal energy up to rounding. For a real half spectrum, count the paired bins
twice and the DC and any Nyquist bin once.

The default sample spacing is one. Supply a finite, nonzero spacing in seconds
for frequencies in Hz. In a full even-length spectrum the Nyquist bin represents
−1/(2 × spacing). In the real spectrum it represents +1/(2 × spacing).
To display the full spectrum in frequency order for positive spacing, shift
both the frequencies and the bins.

```csharp
using System.Numerics;
using Axiotypic.Numerics.SignalProcessing;

Complex[] data = [Complex.One, Complex.ImaginaryOne, -Complex.One, -Complex.ImaginaryOne];
var plan = FourierPlan.Create(data.Length);
plan.Forward(data, data);
var axis = Fourier.Shift<double>(Fourier.Frequencies(data.Length)); // −0.5, −0.25, 0, 0.25
Fourier.Shift<Complex>(data, data);
// Process the centered spectrum here.
Fourier.InverseShift<Complex>(data, data);
plan.Inverse(data, data);
```

`Shift` rotates right by floor(n/2) and `InverseShift` rotates left by that
amount. Use the inverse for odd lengths, where shifting twice changes the order.

### Reuse a plan

The static transform methods create a plan on each call. For repeated transforms
of one length, keep a `FourierPlan` or `RealFourierPlan` and provide destination
buffers. Plans contain immutable tables and can be shared by callers with
separate buffers. The same API works from F#.

```fsharp
open System
open System.Numerics
open Axiotypic.Numerics.SignalProcessing

let values = [| 1.0; -2.0; 3.0; 2.0; 1.0 |]
let plan = RealFourierPlan.Create(values.Length)
let bins = Array.zeroCreate<Complex> plan.SpectrumLength
let restored = Array.zeroCreate<float> plan.Length
plan.Forward(ReadOnlySpan<float>(values), Span<Complex>(bins))
plan.Inverse(ReadOnlySpan<Complex>(bins), Span<float>(restored))
```

Power-of-two lengths use iterative radix-2 butterflies. Other complex lengths
use Bluestein's algorithm, which converts the transform into a convolution
padded to a power of two at least 2n − 1. Even-length real transforms pack
pairs into one half-length complex transform. Odd lengths use the full complex
transform. Scratch buffers come from the shared array pool. Padding the input
yourself changes the frequency grid and therefore the transform.

## Convolution and cross-correlation

```csharp
using Axiotypic.Numerics.SignalProcessing;

double[] x = [1, 2, 3];
double[] y = [1, 2];
var filtered = Signal.Convolve(x, y);                    // [1, 4, 7, 6]
var matched = Signal.Correlate(x, y);                    // [2, 5, 8, 3]
var lags = Signal.CorrelationLags(x.Length, y.Length);    // [-1, 0, 1, 2]
var valid = Signal.Convolve(x, y, ConvolutionMode.Valid); // [4, 7]
```

Full convolution at index k sums x[i] y[k − i]. Cross-correlation at lag k
sums x[i + k] y[i]. Values outside the input are zero. In the example the
largest cross-correlation is 8 at lag +1, where the pair [2, 3] aligns with
[1, 2]. Cross-correlation returns raw products without centering or normalization.

For n samples in x and m in y, the mode selects the same slice of a full product
and its lag array. This follows the one-dimensional SciPy signal output shapes.

| `ConvolutionMode` | Output length | First index in the full product |
| --- | ---: | ---: |
| `Full` (default) | n + m − 1 | 0 |
| `Same` | n | floor((m − 1)/2) |
| `Valid` | abs(n − m) + 1 | min(n, m) − 1 |

Full lags run from 1 − m to n − 1. `Same` always keeps the length of the
first argument, even if the second argument is longer. With an even-length
kernel, one more sample is discarded on the right than on the left.
Use the same mode for `Correlate` and `CorrelationLags`.

## Autocovariance and autocorrelation

```csharp
using Axiotypic.Numerics.SignalProcessing;

double[] x = [1, 2, 3, 4];
Span<double> acf = stackalloc double[3];
Signal.Autocorrelation(x, acf, maxLag: 2); // [1, 0.25, -0.3]
var covariance = Signal.Autocovariance(x); // [1.25, 0.3125, -0.375, -0.5625]
```

Subtract the mean of the full signal before forming the products. At lag k,
sum the n − k overlapping products and divide by n. Pass `adjusted: true`
to divide by n − k instead. Autocorrelation divides these covariances by the
lag-zero covariance. Adjusted autocorrelations can exceed one in magnitude.
A constant signal has zero autocovariance and undefined (NaN) autocorrelation.
By default the result includes all lags from zero to n − 1. A supplied
`maxLag` is inclusive and must lie in that range.

## Algorithm choice and precision

- `ConvolutionMethod.Direct` computes only the requested overlapping products.
  It suits short kernels and short lag ranges. Prefer it when tiny local
  products matter alongside much larger values elsewhere in the signal.
- `ConvolutionMethod.Fft` zero-pads the inputs so that circular wraparound cannot
  reach the requested samples.
  Autocovariance uses one forward transform and the squared magnitudes of its
  bins. Roundoff in the spectrum can leave a small residual at an exact zero.
  At extreme scales, if one input has just one nonzero sample, convolution and
  cross-correlation apply the shift and scale directly to avoid spurious overflow.
- `ConvolutionMethod.Auto` (default) compares an estimate of the product count
  with the cost of the padded transform. The choice is a heuristic. Power-of-two
  signal plans up to length 65,536 are cached. Larger ones are created per call.

Transforms and signal statistics require nonempty inputs. A NaN or infinity
anywhere in an input makes the entire result NaN, consistently across algorithms.
Frequency shifts only reorder elements. Very large results can overflow double
precision even when all inputs are finite. To keep shifted impulses at the
finite limit representable, the inverse recognizes the phase ramp produced by
the forward transform. It checks every supplied bin before reconstructing the
impulse directly. Other spectra remain subject to rounding and overflow.

Destination overloads write the result prefix and leave extra capacity untouched.
Complex transforms and shifts allow exact in-place operation or separate buffers.
Use destinations disjoint from both inputs for convolution and correlation.

## Validation and benchmarks

The .NET tests use checked-in reference data with no runtime dependency on Python.
To regenerate it from the repository root, use the locked environment.

```shell
cd numerics/test/Axiotypic.Numerics.Tests/ReferenceValues
uv run --locked signal_processing.py
```

The generator compares SciPy and NumPy, including independent forward and
inverse inputs. Tests also check direct discrete Fourier sums, impulses, tones,
Parseval's identity, lag alignment, extreme scales and concurrent plan reuse.
See [timings, allocations and algorithm crossovers](benchmarks/Signal-processing-performance.md).
