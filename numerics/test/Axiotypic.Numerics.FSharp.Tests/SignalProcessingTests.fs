// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

module Axiotypic.Numerics.FSharp.Tests.SignalProcessingTests

open System
open System.Numerics
open Axiotypic.Numerics.SignalProcessing
open Xunit

[<Fact>]
let ``a real plan preserves the original odd length`` () =
    let samples = [| 1.0; -2.0; 3.0; 2.0; 1.0 |]
    let plan = RealFourierPlan.Create(samples.Length)
    let bins = Array.zeroCreate<Complex> plan.SpectrumLength
    let restored = Array.zeroCreate<float> plan.Length
    plan.Forward(ReadOnlySpan<float>(samples), Span<Complex>(bins))
    plan.Inverse(ReadOnlySpan<Complex>(bins), Span<float>(restored))
    Assert.Equal(3, bins.Length)
    Assert.Equal(5.0, bins[0].Real, 1e-13)
    Array.iter2 (fun x y -> Assert.Equal(x, y, 1e-13)) samples restored

[<Fact>]
let ``complex transforms and shifts round trip with orthonormal scaling`` () =
    let samples = [| Complex.One; Complex.ImaginaryOne; Complex.Zero |]
    let bins = Fourier.Forward(ReadOnlySpan<Complex>(samples), FourierNormalization.Ortho)
    let centered = Fourier.Shift<Complex>(ReadOnlySpan<Complex>(bins))
    Assert.Equal(bins[0], centered[1])
    Fourier.InverseShift<Complex>(ReadOnlySpan<Complex>(centered), Span<Complex>(centered))
    let restored = Fourier.Inverse(ReadOnlySpan<Complex>(centered), FourierNormalization.Ortho)
    Array.iter2 (fun x y -> Assert.InRange(Complex.Abs(x - y), 0.0, 1e-13)) samples restored

[<Fact>]
let ``correlation lags and destination buffers use the requested mode`` () =
    let x = ReadOnlySpan<float>([| 1.0; 2.0; 3.0 |])
    let y = ReadOnlySpan<float>([| 1.0; 2.0 |])
    let output = Array.zeroCreate<float> 3
    Signal.Correlate(x, y, Span<float>(output), ConvolutionMode.Same, ConvolutionMethod.Fft)
    let lags = Signal.CorrelationLags(x.Length, y.Length, ConvolutionMode.Same)
    Assert.Equal<int>([| -1; 0; 1 |], lags)
    Array.iter2 (fun a b -> Assert.Equal(a, b, 1e-13)) [| 2.0; 5.0; 8.0 |] output
    let valid = Signal.Convolve(x, y, ConvolutionMode.Valid, ConvolutionMethod.Direct)
    Assert.Equal<float>([| 4.0; 7.0 |], valid)
    let acf = Signal.Autocorrelation(x, Nullable 2)
    Assert.Equal(-0.5, acf[2], 1e-14)
