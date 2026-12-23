// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

module Axiotypic.Values.FSharp.Tests.UnitBindingsTests

open System
open System.Diagnostics
open System.IO
open System.Threading.Tasks
open Microsoft.FSharp.Data.UnitSystems.SI.UnitSymbols
open Axiotypic.Values.FSharp
open Axiotypic.Values.Units
open Xunit

[<Fact>]
let ``seconds survive erasure and convert to statically typed minutes`` () =
    let input = UnitBindings.ofDecimal UnitBindings.seconds 90M<s>
    Assert.Same(KnownUnits.Second, input.Unit)
    let minutes: decimal<minute> = UnitBindings.inExact UnitBindings.minutes input
    Assert.Equal<decimal<minute>>(1.5M<minute>, minutes)
    let restored = UnitBindings.ofDecimal UnitBindings.minutes minutes
    Assert.Equal(Ok 90M<s>, UnitBindings.tryInExact UnitBindings.seconds restored)

[<Fact>]
let ``the runtime unit is checked before attaching a measure`` () =
    let input = UnitBindings.ofDecimal UnitBindings.kilograms 5M<kg>
    Assert.Equal(Error ConversionError.WrongKind, UnitBindings.tryInExact UnitBindings.seconds input)
    Assert.Throws<System.ArgumentException>(fun () -> UnitBindings.inExact UnitBindings.meters input |> ignore)
    |> ignore

[<Fact>]
let ``dynamic codes are resolved before conversion`` () =
    let source = UnitCatalog.Default.Resolve(QuantityKind.Length, UnitCode.Parse "cm")
    let input = DecimalQuantity(125M, source)
    Assert.Equal(Ok 1.25M<m>, UnitBindings.tryInExact UnitBindings.meters input)
    let mass = DecimalQuantity(250M, KnownUnits.Gram)
    Assert.Equal(Ok 0.25M<kg>, UnitBindings.tryInExact UnitBindings.kilograms mass)

[<Fact>]
let ``conversion failures preserve the reason`` () =
    let input = UnitBindings.ofDecimal UnitBindings.seconds 1M<s>
    Assert.Equal(Error ConversionError.Inexact, UnitBindings.tryInExact UnitBindings.minutes input)
    let large = DecimalQuantity(System.Decimal.MaxValue, KnownUnits.Hour)
    Assert.Equal(Error ConversionError.Overflow, UnitBindings.tryInExact UnitBindings.seconds large)

[<Fact>]
let ``the shared decimal API is callable directly`` () =
    let share = DecimalQuantity(75M, KnownUnits.Percent)
    let success, result, error = UnitConverter.TryConvertExact(share, KnownUnits.Fraction)
    Assert.True(success)
    Assert.Equal(ConversionError.None, error)
    Assert.Equal(0.75M, (nonNull result).Amount)

[<Theory>]
[<Trait("Tier", "Functional")>]
[<InlineData("SecondsAsMinutes.fsx", "(8,45): error FS0001")>]
[<InlineData("MassAsTime.fsx", "(8,45): error FS0001")>]
[<InlineData("ForgedBinding.fsx", "(8,1): error FS0800")>]
let ``the compiler rejects an invalid binding at the offending expression`` (file: string, diagnostic: string) : Task =
    task {
        let start = ProcessStartInfo("dotnet", UseShellExecute = false, RedirectStandardError = true)
        start.ArgumentList.Add "fsi"
        start.ArgumentList.Add "--nologo"
        start.ArgumentList.Add("--reference:" + typeof<DecimalQuantity>.Assembly.Location)
        start.ArgumentList.Add("--reference:" + typeof<UnitBinding<s>>.Assembly.Location)
        start.ArgumentList.Add "--exec"
        start.ArgumentList.Add(Path.Combine(AppContext.BaseDirectory, "Invalid", file))
        use compiler = nonNull (Process.Start start)
        let! errors = compiler.StandardError.ReadToEndAsync()
        do! compiler.WaitForExitAsync()
        Assert.NotEqual(0, compiler.ExitCode)
        Assert.Contains(file + diagnostic, errors)
    }
