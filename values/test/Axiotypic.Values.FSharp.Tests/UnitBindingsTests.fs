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

[<Fact>]
let ``a rounded conversion keeps the measure when the exact one fails`` () =
    let tick = UnitBindings.ofDecimal UnitBindings.seconds 1M<s>
    Assert.Equal(Error ConversionError.Inexact, UnitBindings.tryInExact UnitBindings.minutes tick)

    // Nothing states the measure of the result, so the next line compiles only if the compiler infers it.
    let rounded = UnitBindings.inRounded UnitBindings.minutes 2 MidpointRounding.ToEven tick
    Assert.Equal<decimal<minute>>(0.52M<minute>, rounded + 0.5M<minute>)

    let hour = DecimalQuantity(1M, KnownUnits.Hour)
    let toMinutes = UnitBindings.inRounded UnitBindings.minutes 0 MidpointRounding.ToEven
    Assert.Equal<decimal<minute>>(60M<minute>, hour |> toMinutes)

// 15 and 45 seconds are a quarter and three quarters of a minute, so one decimal place leaves a tie.
[<Theory>]
[<InlineData(MidpointRounding.ToEven, 2, 8)>]
[<InlineData(MidpointRounding.AwayFromZero, 3, 8)>]
[<InlineData(MidpointRounding.ToZero, 2, 7)>]
[<InlineData(MidpointRounding.ToNegativeInfinity, 2, 7)>]
[<InlineData(MidpointRounding.ToPositiveInfinity, 3, 8)>]
let ``a tie follows the rounding mode for either sign``
    (mode: MidpointRounding, quarterTenths: int, threeQuartersTenths: int)
    =
    let quarter = decimal quarterTenths / 10M
    let threeQuarters = decimal threeQuartersTenths / 10M

    let round amount =
        UnitBindings.ofDecimal UnitBindings.seconds amount
        |> UnitBindings.inRounded UnitBindings.minutes 1 mode
        |> decimal

    // Changing the sign swaps the two modes that round toward an infinity.
    let negate amount =
        let opposite =
            match mode with
            | MidpointRounding.ToNegativeInfinity -> MidpointRounding.ToPositiveInfinity
            | MidpointRounding.ToPositiveInfinity -> MidpointRounding.ToNegativeInfinity
            | other -> other

        UnitBindings.ofDecimal UnitBindings.seconds -amount
        |> UnitBindings.inRounded UnitBindings.minutes 1 opposite
        |> decimal

    Assert.Equal(quarter, round 15M<s>)
    Assert.Equal(threeQuarters, round 45M<s>)
    Assert.Equal(-quarter, negate 15M<s>)
    Assert.Equal(-threeQuarters, negate 45M<s>)

[<Fact>]
let ``a rounded conversion gives the amount of the shared converter`` () =
    let modes = Enum.GetValues<MidpointRounding>()

    for amount in [ 0M; 1M; -1M; 0.05M; -12345.6789M; 7922816251426433759354395.0335M ] do
        for unitDef in [ KnownUnits.Second; KnownUnits.Minute; KnownUnits.Hour ] do
            for places in [ 0; 1; 3 ] do
                for mode in modes do
                    let input = DecimalQuantity(amount, unitDef)
                    let expected = UnitConverter.ConvertRounded(input, KnownUnits.Minute, places, mode).Amount
                    let actual = decimal (UnitBindings.inRounded UnitBindings.minutes places mode input)

                    // The bits hold the scale too, which equality ignores.
                    Assert.Equal<int[]>(Decimal.GetBits expected, Decimal.GetBits actual)

// One second is a sixtieth of a minute, or 0.01666..., so the last digit rounds up.
[<Fact>]
let ``a rounded conversion keeps up to 28 decimal places`` () =
    let round places =
        UnitBindings.ofDecimal UnitBindings.seconds 1M<s>
        |> UnitBindings.inRounded UnitBindings.minutes places MidpointRounding.ToEven

    Assert.Equal<decimal<minute>>(0.0167M<minute>, round 4)
    Assert.Equal<decimal<minute>>(0.0166666667M<minute>, round 10)
    Assert.Equal<decimal<minute>>(0.0166666666666666666666666667M<minute>, round 28)

// The exact result ends in .25. With its 28 digits before the point, a decimal has room for only one after it.
[<Fact>]
let ``an inexact result can have too many digits to round`` () =
    let large = DecimalQuantity(Decimal.MaxValue, KnownUnits.Second)
    Assert.Equal(Error ConversionError.Inexact, UnitBindings.tryInExact UnitBindings.minutes large)

    let round places = UnitBindings.inRounded UnitBindings.minutes places MidpointRounding.ToEven large

    Assert.Throws<ArithmeticException>(fun () -> round 2 |> ignore) |> ignore
    Assert.Equal<decimal<minute>>(1320469375237738959892399172.2M<minute>, round 1)

[<Fact>]
let ``a rounded conversion throws the errors of the shared converter`` () =
    let round places mode input = UnitBindings.inRounded UnitBindings.seconds places mode input |> ignore

    let tick = UnitBindings.ofDecimal UnitBindings.seconds 1M<s>
    let even = MidpointRounding.ToEven

    Assert.Throws<ArgumentOutOfRangeException>("decimalPlaces", (fun () -> round -1 even tick)) |> ignore

    Assert.Throws<ArgumentOutOfRangeException>("decimalPlaces", (fun () -> round 29 even tick)) |> ignore

    Assert.Throws<ArgumentOutOfRangeException>("rounding", (fun () -> round 2 (enum<MidpointRounding> 99) tick))
    |> ignore

    Assert.Throws<ArgumentNullException>("input", (fun () -> round 2 even (Unchecked.defaultof<DecimalQuantity>)))
    |> ignore

    let mass = UnitBindings.ofDecimal UnitBindings.kilograms 5M<kg>
    Assert.Throws<ArgumentException>("target", (fun () -> round 2 even mass)) |> ignore

    let large = DecimalQuantity(Decimal.MaxValue, KnownUnits.Hour)
    Assert.Throws<OverflowException>(fun () -> round 0 even large) |> ignore

    // A sixtieth of this amount needs 27 digits before the point, which leaves no room for 28 after it.
    let precise = DecimalQuantity(Decimal.MaxValue - 1M, KnownUnits.Second)

    Assert.Throws<ArithmeticException>(fun () -> UnitBindings.inRounded UnitBindings.minutes 28 even precise |> ignore)
    |> ignore

[<Fact>]
let ``grams and millimeters bind the units that Mass and Length store`` () =
    let mass = UnitBindings.ofDecimal UnitBindings.grams 250M<gram>
    Assert.Same(KnownUnits.Gram, mass.Unit)
    Assert.Equal<decimal<kg>>(0.25M<kg>, UnitBindings.inExact UnitBindings.kilograms mass)

    let kilograms = UnitBindings.ofDecimal UnitBindings.kilograms 1.5M<kg>
    Assert.Equal(Ok 1500M<gram>, UnitBindings.tryInExact UnitBindings.grams kilograms)

    let length = UnitBindings.ofDecimal UnitBindings.millimeters 1250M<millimeter>
    Assert.Same(KnownUnits.Millimeter, length.Unit)
    Assert.Equal<decimal<m>>(1.25M<m>, UnitBindings.inExact UnitBindings.meters length)

    let meters = UnitBindings.ofDecimal UnitBindings.meters 0.0125M<m>
    let millimeters = UnitBindings.inRounded UnitBindings.millimeters 0 MidpointRounding.ToEven meters
    Assert.Equal<decimal<millimeter>>(12M<millimeter>, millimeters)

    Assert.Equal(Error ConversionError.WrongKind, UnitBindings.tryInExact UnitBindings.millimeters mass)
    Assert.Equal(Length.FromMeters(1.25).Units.Abbreviation, KnownUnits.Millimeter.Symbol)
    Assert.Equal(Mass.FromGrams(1.0).Units.Abbreviation, KnownUnits.Gram.Symbol)

[<Theory>]
[<Trait("Tier", "Functional")>]
[<InlineData("SecondsAsMinutes.fsx", "(8,45): error FS0001")>]
[<InlineData("MassAsTime.fsx", "(8,45): error FS0001")>]
[<InlineData("ForgedBinding.fsx", "(8,1): error FS0800")>]
[<InlineData("RoundedMinutesAsSeconds.fsx", "(12,21): error FS0001")>]
[<InlineData("KilogramsAsGrams.fsx", "(8,43): error FS0001")>]
[<InlineData("LessThanVolume.fsx", "(6,1): error FS0193")>]
[<InlineData("SortedVolumes.fsx", "(6,13): error FS0193")>]
let ``the compiler rejects an invalid binding or comparison at the offending expression``
    (file: string, diagnostic: string)
    : Task =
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
