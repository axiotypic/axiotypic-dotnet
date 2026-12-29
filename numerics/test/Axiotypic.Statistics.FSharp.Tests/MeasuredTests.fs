// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

module Axiotypic.Statistics.FSharp.Tests.MeasuredTests

open System
open System.Diagnostics
open System.IO
open System.Threading.Tasks
open Microsoft.FSharp.Data.UnitSystems.SI.UnitSymbols
open Axiotypic.DataFrames
open Axiotypic.Statistics
open Axiotypic.Statistics.FSharp
open Xunit

[<Fact>]
let ``measured decimal series retain precision when indexed and averaged`` () =
    let times = [| 1M<s>; 1.0000000000000001M<s> |]
    let series = Series.Create(times, name = "elapsed")
    let second: decimal<s> = series[1]
    let average: decimal<s> = Measured.meanDecimal times
    Assert.Equal(typeof<decimal>, series.ItemType)
    Assert.Equal(times[1], second)
    Assert.Equal(1.00000000000000005M<s>, average)

[<Fact>]
let ``sample statistics preserve the correct dimensions`` () =
    let times = [| 1.0<s>; 3.0<s>; 2.0<s> |]
    let lengths = [| 2.0<m>; 6.0<m>; 4.0<m> |]
    let average: float<s> = Measured.mean times
    let median: float<s> = Measured.median times
    let deviation: float<s> = Measured.standardDeviation times
    let variance: float<s^2> = Measured.variance times
    let correlation: float = Measured.correlation lengths times
    let speed: float<m / s> = Measured.rate lengths[0] times[0]
    Assert.Equal(2.0<s>, average)
    Assert.Equal(2.0<s>, median)
    Assert.Equal(1.0<s>, deviation)
    Assert.Equal(1.0<s^2>, variance)
    Assert.Equal(1.0, correlation, 12)
    Assert.Equal(2.0<m / s>, speed)
    Assert.Throws<ArgumentException>(fun () -> Measured.rate lengths[0] 0.0<s> |> ignore) |> ignore

[<Fact>]
let ``reductions preserve kernel errors and missing results`` () =
    let sameError raw measured =
        let expected = Record.Exception(Action raw)
        let actual = Record.Exception(Action measured)
        Assert.NotNull(expected)
        Assert.NotNull(actual)
        Assert.Equal((nonNull expected).GetType(), (nonNull actual).GetType())
    sameError (fun () -> Stats.Mean<float>(ReadOnlySpan<float>.Empty) |> ignore) (fun () ->
        Measured.mean [||] |> ignore)
    sameError (fun () -> Stats.Variance<float>(ReadOnlySpan<float>([| 1.0 |])) |> ignore) (fun () ->
        Measured.variance [| 1.0<s> |] |> ignore)
    let large = LanguagePrimitives.DecimalWithMeasure<s> Decimal.MaxValue
    sameError (fun () -> Stats.Mean<decimal>(ReadOnlySpan<decimal>([| Decimal.MaxValue; 1M |])) |> ignore) (fun () ->
        Measured.meanDecimal [| large; 1M<s> |] |> ignore)
    let missing = LanguagePrimitives.FloatWithMeasure<s> Double.NaN
    Assert.True(Double.IsNaN(float (Measured.mean [| 1.0<s>; missing |])))

[<Fact>]
let ``statistics read the input without copying or changing it`` () =
    let values = Array.init 100_000 (fun i -> float (i * 7919 % 100_003) * 1.0<s>)
    let amounts = Array.init 100_000 (fun i -> decimal i * 1M<s>)
    let before = Array.copy values
    let measure () =
        Measured.mean values, Measured.variance values, Measured.correlation values values, Measured.meanDecimal amounts
    measure () |> ignore
    let start = GC.GetAllocatedBytesForCurrentThread()
    measure () |> ignore
    Assert.InRange(GC.GetAllocatedBytesForCurrentThread() - start, 0L, 10_000L)
    Measured.median values |> ignore
    Assert.Equal<float<s> array>(before, values)

[<Fact>]
let ``a null array is rejected under its own name`` () =
    let floats: float<s> array = Unchecked.defaultof<_>
    let decimals: decimal<s> array = Unchecked.defaultof<_>
    let rejects name action = Assert.Equal(name, Assert.Throws<ArgumentNullException>(Action action).ParamName)
    rejects "values" (fun () -> Measured.mean floats |> ignore)
    rejects "values" (fun () -> Measured.median floats |> ignore)
    rejects "values" (fun () -> Measured.standardDeviation floats |> ignore)
    rejects "values" (fun () -> Measured.variance floats |> ignore)
    rejects "values" (fun () -> Measured.meanDecimal decimals |> ignore)
    rejects "x" (fun () -> Measured.correlation floats [| 1.0<s> |] |> ignore)
    rejects "y" (fun () -> Measured.correlation [| 1.0<s> |] floats |> ignore)

[<Fact>]
[<Trait("Tier", "Functional")>]
let ``the compiler rejects a variance assigned the input unit`` () : Task =
    task {
        let start = ProcessStartInfo("dotnet", UseShellExecute = false, RedirectStandardError = true)
        start.ArgumentList.Add "fsi"
        start.ArgumentList.Add "--nologo"
        start.ArgumentList.Add(
            "--reference:" + Path.Combine(AppContext.BaseDirectory, "Axiotypic.Statistics.FSharp.dll")
        )
        start.ArgumentList.Add "--exec"
        start.ArgumentList.Add(Path.Combine(AppContext.BaseDirectory, "Invalid", "UnsquaredVariance.fsx"))
        use compiler = nonNull (Process.Start start)
        let! errors = compiler.StandardError.ReadToEndAsync()
        do! compiler.WaitForExitAsync()
        Assert.NotEqual(0, compiler.ExitCode)
        Assert.Contains("UnsquaredVariance.fsx(7,44): error FS0001", errors)
    }
