// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

/// Checks what the F# examples of values/Units-and-missing-values.md write. UnitsGuideTests.cs checks that the guide holds
/// these examples.
module Axiotypic.Values.FSharp.Tests.UnitsGuideTests

open System
open System.IO
open Axiotypic.Values.FSharp.Tests.UnitsGuideExamples
open Xunit

let private written example =
    use output = new StringWriter(NewLine = "\n")
    example output
    output.ToString().TrimEnd('\n').Split '\n'

[<Fact>]
let ``each example writes what its comments say`` () =
    Assert.Equal<string>([ "true"; "500.5"; "1" ], written averageVolumes)
    Assert.Equal<string>([ "2 of 3 observed"; "Some 1.0"; "None"; "None"; "0.666667" ], written readMissingVolumes)
    Assert.Equal<string>([ "Some 0.5" ], written leaveOutUnsetVolumes)
    Assert.Equal<string>([ "true"; "250 mL, 1 L" ], written orderVolumes)
    Assert.Equal<string>([ "false"; "false"; "true" ], written compareLengths)
    Assert.Equal<string>([ "0.25"; "Inexact"; "0.33"; "WrongKind" ], written convertDecimals)
    Assert.Equal<string>([ "2"; "1"; "true" ], written readDates)

[<Fact>]
let ``the mean of an empty list throws`` () =
    Assert.Throws<ArgumentException>(fun () -> List.average<float> [] |> ignore) |> ignore
