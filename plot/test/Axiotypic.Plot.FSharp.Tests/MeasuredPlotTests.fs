// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

module Axiotypic.Plot.FSharp.Tests.MeasuredPlotTests

open System
open System.Diagnostics
open System.IO
open System.Threading
open System.Threading.Tasks
open Microsoft.FSharp.Data.UnitSystems.SI.UnitSymbols
open Axiotypic
open Axiotypic.Plot
open Axiotypic.Plot.FSharp
open Xunit

let private times = [| 0.0<s>; 1.0<s>; 10.0<s> |]
let private distances = [| 0.0<m>; 2.0<m>; 16.0<m> |]
let private line = MeasuredPlot.line times distances

[<Fact>]
let ``Limits and titles in either order both reach the axis`` () =
    let expected =
        Plots.line [| 0.; 1.; 10. |] [| 0.; 2.; 16. |]
        |> Panel.withX (Axis.linearBetween (Range<float>(-1., 12.)) |> Axis.withTitle "Time (s)")
        |> Panel.withY (Axis.linearBetween (Range<float>(0., 20.)) |> Axis.withTitle "Distance (m)")

    let limitsFirst =
        line
        |> MeasuredPlot.withXLimits -1.0<s> 12.0<s>
        |> MeasuredPlot.withYLimits 0.0<m> 20.0<m>
        |> MeasuredPlot.withTitles "Time (s)" "Distance (m)"

    let titlesFirst =
        line
        |> MeasuredPlot.withTitles "Time (s)" "Distance (m)"
        |> MeasuredPlot.withYLimits 0.0<m> 20.0<m>
        |> MeasuredPlot.withXLimits -1.0<s> 12.0<s>

    Assert.Equal(expected, MeasuredPlot.toPanel limitsFirst)
    Assert.Equal(expected, MeasuredPlot.toPanel titlesFirst)

    // Read the axes themselves too, and not only through Equals.
    let prepared = MeasuredPlot.toPanel titlesFirst |> Figure.single |> Figure.prepare
    let y = prepared.Panels[0].Y
    Assert.Equal("Distance (m)", y.Title)

    match y.Domain with
    | Null -> Assert.Fail "The axis was given limits."
    | NonNull domain -> Assert.Equal(("0", "20"), (string domain.Start, string domain.End))

[<Fact>]
let ``What nobody sets is left as it is in an ordinary panel`` () =
    let plain = Plots.line [| 0.; 1.; 10. |] [| 0.; 2.; 16. |]

    Assert.Equal(plain, MeasuredPlot.toPanel line)

    Assert.Equal(
        plain |> Panel.withX (Axis.linearBetween (Range<float>(0., 5.))),
        line |> MeasuredPlot.withXLimits 0.0<s> 5.0<s> |> MeasuredPlot.toPanel
    )

    Assert.Equal(
        plain
        |> Panel.withX (Axis.linear |> Axis.withTitle "Time")
        |> Panel.withY (Axis.linear |> Axis.withTitle "Distance"),
        line |> MeasuredPlot.withTitles "Time" "Distance" |> MeasuredPlot.toPanel
    )

[<Fact>]
let ``The last limits and titles win, and the first panel stays as it was`` () =
    let first = line |> MeasuredPlot.withYLimits 0.0<m> 5.0<m> |> MeasuredPlot.withTitles "a" "b"
    let before = MeasuredPlot.toPanel first
    let second = first |> MeasuredPlot.withYLimits 0.0<m> 20.0<m> |> MeasuredPlot.withTitles "c" "d"

    Assert.Equal(before, MeasuredPlot.toPanel first)

    Assert.Equal(
        line |> MeasuredPlot.withYLimits 0.0<m> 20.0<m> |> MeasuredPlot.withTitles "c" "d" |> MeasuredPlot.toPanel,
        MeasuredPlot.toPanel second
    )

[<Fact>]
let ``Points and decimals work in the same way`` () =
    let limits = Range<decimal>(0m, 0.3m)

    Assert.Equal(
        Plots.points [| 0.; 1.; 10. |] [| 0.; 2.; 16. |],
        MeasuredPlot.points times distances |> MeasuredPlot.toPanel
    )

    let x, y = [| 1m<s>; 2m<s> |], [| 0.1m<m>; 0.2m<m> |]

    let bounded panel =
        panel
        |> MeasuredPlot.withXLimitsDecimal 0m<s> 0.3m<s>
        |> MeasuredPlot.withYLimitsDecimal 0m<m> 0.3m<m>
        |> MeasuredPlot.toPanel

    let expected panel = panel |> Panel.withX (Axis.linearBetween limits) |> Panel.withY (Axis.linearBetween limits)

    Assert.Equal(expected (Plots.points [| 1m; 2m |] [| 0.1m; 0.2m |]), bounded (MeasuredPlot.pointsDecimal x y))
    Assert.Equal(expected (Plots.line [| 1m; 2m |] [| 0.1m; 0.2m |]), bounded (MeasuredPlot.lineDecimal x y))

[<Fact>]
let ``A change to the arrays afterwards has no effect`` () =
    let x, y = Array.copy times, Array.copy distances
    let panel = MeasuredPlot.line x y
    Array.fill x 0 3 9.0<s>
    Array.fill y 0 3 9.0<m>

    Assert.Equal(MeasuredPlot.toPanel line, MeasuredPlot.toPanel panel)

[<Fact>]
let ``A bad argument is rejected by the call that has it`` () =
    let rejects (action: unit -> MeasuredPanel<s, m>) =
        Assert.ThrowsAny<ArgumentException>(fun () -> action () |> ignore) |> ignore

    rejects (fun () -> MeasuredPlot.line times [| 1.0<m> |])
    rejects (fun () -> MeasuredPlot.points Unchecked.defaultof<float<s> array> distances)
    rejects (fun () -> line |> MeasuredPlot.withTitles Unchecked.defaultof<string> "Distance")
    rejects (fun () -> line |> MeasuredPlot.withTitles "Time" Unchecked.defaultof<string>)

[<Fact>]
let ``Invalid limits name the measured argument`` () =
    let outOfRange (name: string) change =
        Assert.Throws<ArgumentOutOfRangeException>(name, (fun () -> change line |> ignore)) |> ignore

    let infinite (name: string) change =
        Assert.Throws<ArgumentException>(name, (fun () -> change line |> ignore)) |> ignore

    outOfRange "lower" (MeasuredPlot.withYLimits (nan * 1.0<m>) 1.0<m>)
    outOfRange "upper" (MeasuredPlot.withXLimits 0.0<s> (nan * 1.0<s>))
    outOfRange "lower" (MeasuredPlot.withYLimits 2.0<m> 1.0<m>)
    outOfRange "lower" (MeasuredPlot.withXLimitsDecimal 2m<s> 1m<s>)
    outOfRange "lower" (MeasuredPlot.withYLimitsDecimal 2m<m> 1m<m>)
    outOfRange "lower" (MeasuredPlot.withYLimits (infinity * 1.0<m>) 1.0<m>)
    infinite "lower" (MeasuredPlot.withYLimits (-infinity * 1.0<m>) 1.0<m>)
    infinite "upper" (MeasuredPlot.withXLimits 0.0<s> (infinity * 1.0<s>))

[<Fact>]
let ``Ticks keep their units and labels whether the limits come first or last`` () =
    let positions = [| 0.0<s>; 10.0<s> |]
    let labels = [| "start"; "end" |]

    let ticks =
        line
        |> MeasuredPlot.withXTickLabels positions labels
        |> MeasuredPlot.withXLimits 0.0<s> 12.0<s>
        |> MeasuredPlot.withYLimitsDecimal 0m<m> 20m<m>
        |> MeasuredPlot.withYTicksDecimal [| 0m<m>; 10m<m> |]

    positions[0] <- 1.0<s>
    labels[1] <- "changed"
    let x = Axis.linearBetween (Range<float>(0., 12.))
    let y = Axis.linearBetween (Range<decimal>(0m, 20m))
    let plain = MeasuredPlot.toPanel line
    let expected =
        plain
        |> Panel.withX (x |> Axis.withTickLabels [| 0.; 10. |] [| "start"; "end" |])
        |> Panel.withY (y |> Axis.withTicks [| 0m; 10m |])

    Assert.Equal(expected, MeasuredPlot.toPanel ticks)
    Assert.Equal(
        plain,
        line |> MeasuredPlot.withXTicks times |> MeasuredPlot.withAutomaticXTicks |> MeasuredPlot.toPanel
    )

    Assert.Equal(
        plain |> Panel.withX x |> Panel.withY y,
        ticks |> MeasuredPlot.withAutomaticXTicks |> MeasuredPlot.withAutomaticYTicks |> MeasuredPlot.toPanel
    )

[<Fact>]
let ``Minor ticks keep their units and can be removed`` () =
    let plain = MeasuredPlot.toPanel line
    let x = Axis.linearBetween (Range<float>(0., 12.)) |> Axis.withTicks [| 0.; 10. |] |> Axis.withMinorTicks [| 5. |]
    let y = Axis.linear |> Axis.withMinorTicks [| 2.5m; 7.5m |]

    let minor =
        line
        |> MeasuredPlot.withXMinorTicks [| 5.0<s> |]
        |> MeasuredPlot.withXTicks [| 0.0<s>; 10.0<s> |]
        |> MeasuredPlot.withXLimits 0.0<s> 12.0<s>
        |> MeasuredPlot.withYMinorTicksDecimal [| 2.5m<m>; 7.5m<m> |]

    Assert.Equal(plain |> Panel.withX x |> Panel.withY y, MeasuredPlot.toPanel minor)

    // An empty array leaves an axis that nobody set, so that it can still take the scale of another panel.
    let cleared =
        line
        |> MeasuredPlot.withXMinorTicksDecimal [| 5m<s> |]
        |> MeasuredPlot.withYMinorTicks [| 5.0<m> |]
        |> MeasuredPlot.withXMinorTicks [||]
        |> MeasuredPlot.withYMinorTicks [||]

    Assert.Equal(plain, MeasuredPlot.toPanel cleared)

/// Runs a script that must not compile, with references to Plot and its F# library alone. Returns what the compiler says.
let private reject (file: string) =
    task {
        let start = ProcessStartInfo("dotnet", UseShellExecute = false, RedirectStandardError = true)
        start.ArgumentList.Add "fsi"
        start.ArgumentList.Add "--nologo"
        start.ArgumentList.Add("--reference:" + typeof<Panel>.Assembly.Location)
        start.ArgumentList.Add("--reference:" + typeof<MeasuredPanel<s, m>>.Assembly.Location)
        start.ArgumentList.Add "--exec"
        start.ArgumentList.Add(Path.Combine(AppContext.BaseDirectory, "Invalid", file))
        use compiler = nonNull (Process.Start start)

        // A compiler that hangs must fail the test and not stop the run.
        use timeout = CancellationTokenSource.CreateLinkedTokenSource TestContext.Current.CancellationToken
        timeout.CancelAfter(TimeSpan.FromMinutes 5.)
        use _ = timeout.Token.Register(fun () -> compiler.Kill true)
        let! errors = compiler.StandardError.ReadToEndAsync timeout.Token
        do! compiler.WaitForExitAsync timeout.Token
        Assert.NotEqual(0, compiler.ExitCode)
        return errors
    }

[<Theory>]
[<Trait("Tier", "Functional")>]
[<InlineData("SecondsAsDistanceLimit.fsx", 29, "<m>", "<s>")>]
[<InlineData("DistanceAsTimeLimitDecimal.fsx", 36, "<s>", "<m>")>]
[<InlineData("SecondsAsDistanceTicks.fsx", 31, "<m>", "<s>")>]
[<InlineData("SecondsAsDistanceMinorTicks.fsx", 36, "<m>", "<s>")>]
[<InlineData("EqualUnitsOfTimeAndDistance.fsx", 34, "<s,s>", "<s,m>")>]
let ``The compiler rejects limits, ticks and equal units that mix the units of the two axes``
    (file: string, column: int, expected: string, given: string)
    : Task =
    task {
        let! errors = reject file

        // Check the location and units without relying on the compiler's wording.
        Assert.Contains($"{file}(9,{column})", errors)
        Assert.Contains("FS0001", errors)
        Assert.Contains(expected, errors)
        Assert.Contains(given, errors)
    }

[<Fact>]
[<Trait("Tier", "Functional")>]
let ``The compiler rejects a file with bitmap layers when the raster package is missing`` () : Task =
    task {
        let! errors = reject "BitmapLayersWithoutRaster.fsx"

        // FS0505 says that no WriteSvg takes three arguments.
        Assert.Contains("BitmapLayersWithoutRaster.fsx(9,1)", errors)
        Assert.Contains("FS0505", errors)
    }

[<Fact>]
let ``Equal units need one unit of measure and come in any order`` () =
    let north = [| 0.0<m>; 3.0<m>; 4.0<m> |]
    let route = MeasuredPlot.line distances north
    let expected = MeasuredPlot.toPanel route |> Panel.withEqualUnits true

    Assert.Equal(expected, route |> MeasuredPlot.withEqualUnits true |> MeasuredPlot.toPanel)

    Assert.Equal(
        MeasuredPlot.toPanel route,
        route |> MeasuredPlot.withEqualUnits true |> MeasuredPlot.withEqualUnits false |> MeasuredPlot.toPanel
    )

    let titled = MeasuredPlot.withTitles "East (m)" "North (m)"

    Assert.Equal(
        route |> titled |> MeasuredPlot.withEqualUnits true |> MeasuredPlot.toPanel,
        route |> MeasuredPlot.withEqualUnits true |> titled |> MeasuredPlot.toPanel
    )

    // Decimals keep their own functions for limits, and share this one.
    let decimals = MeasuredPlot.pointsDecimal [| 1m<m>; 2m<m> |] [| 3m<m>; 5m<m> |]
    let prepared =
        decimals |> MeasuredPlot.withEqualUnits true |> MeasuredPlot.toPanel |> Figure.single |> Figure.prepare
    Assert.Contains("One unit has the same length on both axes.", prepared.Summary)

[<Fact>]
let ``Margins reach the axes that have no fixed limits`` () =
    let expected =
        Plots.line [| 0.; 1.; 10. |] [| 0.; 2.; 16. |]
        |> Panel.withX (Axis.linear |> Axis.withTitle "Time (s)" |> Axis.withMargin 0.1)
        |> Panel.withY (Axis.linear |> Axis.withMargin 0. |> Axis.withTitle "Distance (m)")

    let marginsFirst = line |> MeasuredPlot.withMargins 0.1 0. |> MeasuredPlot.withTitles "Time (s)" "Distance (m)"

    let titlesFirst = line |> MeasuredPlot.withTitles "Time (s)" "Distance (m)" |> MeasuredPlot.withMargins 0.1 0.

    Assert.Equal(expected, MeasuredPlot.toPanel marginsFirst)
    Assert.Equal(expected, MeasuredPlot.toPanel titlesFirst)

    let limits panel = (panel |> MeasuredPlot.toPanel |> Figure.single |> Figure.prepare).Summary

    Assert.StartsWith("Time (s) from -1 to 11. Distance (m) from 0 to 16.", limits titlesFirst)

    Assert.StartsWith(
        "X from 0 to 5. Y from 0 to 16.",
        limits (line |> MeasuredPlot.withXLimits 0.0<s> 5.0<s> |> MeasuredPlot.withMargins 0.5 0.)
    )

[<Fact>]
let ``A margin outside zero to one is rejected at the call`` () =
    for margin in [ -0.1; 1.1; nan ] do
        Assert.Throws<ArgumentOutOfRangeException>(fun () -> line |> MeasuredPlot.withMargins margin 0. |> ignore)
        |> ignore

        Assert.Throws<ArgumentOutOfRangeException>(fun () -> line |> MeasuredPlot.withMargins 0. margin |> ignore)
        |> ignore

        Assert.Throws<ArgumentOutOfRangeException>(fun () -> Axis.linear |> Axis.withMargin margin |> ignore) |> ignore
