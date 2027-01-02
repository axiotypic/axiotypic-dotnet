// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

module Axiotypic.Statistics.FSharp.Tests.FractionalStatisticsTests

open System
open System.Diagnostics
open System.IO
open System.Numerics
open System.Numerics.Tensors
open System.Threading.Tasks
open Axiotypic.Statistics
open Xunit

let private counts = [| 1; 2 |]

// F# 11 reports an error if an array could become a span or a tensor span. The preview version of the language, which
// builds this project, chooses the span. The script therefore runs with the version that callers have by default.
[<Fact>]
[<Trait("Tier", "Functional")>]
let ``an array needs no conversion in the default version of the language`` () : Task =
    task {
        let start = ProcessStartInfo("dotnet", UseShellExecute = false, RedirectStandardError = true)

        start.ArgumentList.Add "fsi"
        start.ArgumentList.Add "--nologo"
        start.ArgumentList.Add "--langversion:default"

        for library in [ "System.Numerics.Tensors.dll"; "Axiotypic.Statistics.dll" ] do
            start.ArgumentList.Add("--reference:" + Path.Combine(AppContext.BaseDirectory, library))

        start.ArgumentList.Add "--exec"
        start.ArgumentList.Add(Path.Combine(AppContext.BaseDirectory, "Scripts", "ArrayCalls.fsx"))
        use compiler = nonNull (Process.Start start)
        let! errors = compiler.StandardError.ReadToEndAsync()
        do! compiler.WaitForExitAsync()
        Assert.True((compiler.ExitCode = 0), errors)
    }

[<Fact>]
let ``spans and strided tensors keep fractions`` () =
    Assert.Equal(1.5, Stats.MeanAsDouble<int>(ReadOnlySpan counts))
    Assert.Equal(0.5, Stats.VarianceAsDouble<int>(Span counts))
    Assert.Equal(0.25, Stats.PopulationVarianceAsDouble<int>(ReadOnlySpan counts))

    let view = ReadOnlyTensorSpan([| 1; 99; 2 |], [| 2n |], [| 2n |])
    Assert.Equal(1.5, Stats.MeanAsDouble<int>(view))
    Assert.Equal(0.5, Stats.VarianceAsDouble<int>(view))
    Assert.Equal(0.5, Stats.VarianceAsDouble<int>(view, mean = 1.5))
    Assert.Equal(0.25, Stats.PopulationVarianceAsDouble<int>(view))

    // The result has the type of the values, so the fraction is lost.
    Assert.Equal(1, Stats.Mean<int>(view))
    Assert.Equal(1, Stats.Variance<int>(view))
    Assert.Equal(0, Stats.PopulationVariance<int>(view))
    Assert.Equal(0.5, Stats.Variance<int, float>(view))

[<Fact>]
let ``complex variance and pseudo-variance have their own names`` () =
    let i = Complex.ImaginaryOne
    let values = [| i; -i |]
    Assert.Equal(2.0, Stats.ComplexVariance(ReadOnlySpan values))
    Assert.Equal(1.0, Stats.PopulationComplexVariance(ReadOnlySpan values))
    Assert.Equal(Complex(-2.0, 0.0), Stats.PseudoVariance(ReadOnlySpan values))
    Assert.Equal(Complex(-1.0, 0.0), Stats.PopulationPseudoVariance(ReadOnlySpan values))
    Assert.Equal(Complex(-2.0, 0.0), Stats.Variance<Complex>(ReadOnlySpan values))
    Assert.Equal(4.0, Stats.ComplexVariance(ReadOnlySpan values, mean = Complex.One))

    let view = ReadOnlyTensorSpan([| i; Complex.NaN; -i |], [| 2n |], [| 2n |])
    Assert.Equal(2.0, Stats.ComplexVariance view)
    Assert.Equal(1.0, Stats.PopulationComplexVariance view)
    Assert.Equal(Complex(-2.0, 0.0), Stats.PseudoVariance view)
    Assert.Equal(Complex(-1.0, 0.0), Stats.PopulationPseudoVariance view)
