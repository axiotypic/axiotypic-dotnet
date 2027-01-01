// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

module Axiotypic.Values.FSharp.Tests.CollectionConversionTests

open System
open System.Linq
open Axiotypic.Values
open Axiotypic.Values.TestValues
open Xunit

let private values = [| AddableInt32Value.FromValue 3; AddableInt32Value.FromValue -1; AddableInt32Value.FromValue 3 |]

let private unwrap<'V, 'T
    when 'T :> IEquatable<'T> and 'V: struct and 'V: (new: unit -> 'V) and 'V :> ValueType and 'V :> IValue<'V, 'T>>
    (source: seq<'V>)
    : 'T[] =
    source |> Seq.map (fun value -> 'V.ConvertTo value) |> Seq.toArray

[<Fact>]
let ``F# and LINQ functions read the underlying values`` () =
    Assert.Equal<int[]>([| 3; -1; 3 |], values |> Array.map int)
    Assert.Equal<int[]>([| 3; -1; 3 |], values.Select(fun value -> int value).ToArray())
    Assert.Equal<int[]>([| 3; -1; 3 |], unwrap<AddableInt32Value, int> values)
    Assert.Equal(3, Seq.length values)
    Assert.Equal(3, values.Count())
    Assert.Equal(5, values |> Seq.sumBy int)

[<Fact>]
let ``F# infers the underlying type of a sum`` () =
    let total: AddableInt32Value = values.Sum()
    let number: int = values.SumPrimitives()

    Assert.Equal<AddableInt32Value>(AddableInt32Value.FromValue 5, total)
    Assert.Equal(5, number)
    Assert.Equal(5, values.SumPrimitives<AddableInt32Value, int>())
    Assert.Equal(5, ValueCollectionExtensions.SumPrimitives<AddableInt32Value, int>(ReadOnlySpan values))

[<Fact>]
let ``every sum checks for overflow`` () =
    let large = [| AddableInt32Value.FromValue Int32.MaxValue; AddableInt32Value.FromValue 1 |]

    Assert.Throws<OverflowException>(fun () -> large.SumPrimitives<AddableInt32Value, int>() |> ignore) |> ignore

    Assert.Throws<OverflowException>(fun () -> large.Sum(fun value -> int value) |> ignore) |> ignore

    Assert.Throws<OverflowException>(fun () -> large |> Seq.sumBy int |> ignore) |> ignore
    Assert.Throws<OverflowException>(fun () -> large |> Array.sumBy int |> ignore) |> ignore

[<Fact>]
let ``F# sums add in the type of the number`` () =
    let counts = [| UInt16Value.FromValue UInt16.MaxValue; UInt16Value.FromValue 1us |]
    Assert.Throws<OverflowException>(fun () -> counts |> Seq.sumBy uint16 |> ignore) |> ignore

    // Floats near 64 are 2^-17 apart. Each 2^-18 is half of that and rounds away.
    let half = Percentage.FromValue(MathF.ScaleB(1f, -18))
    let percentages = [| Percentage.FromValue 64f; half; half |]
    Assert.Equal(64f, percentages |> Seq.sumBy float32)
    Assert.Equal(64f, percentages |> Array.sumBy float32)
    Assert.Equal(64f, percentages.SumPrimitives<Percentage, float32>())

[<Fact>]
let ``F# factories report an invalid value`` () =
    Assert.Throws<ArgumentOutOfRangeException>(fun () -> PositiveCount.FromValue 0 |> ignore) |> ignore

    match PositiveCount.TryFromValue 0 with
    | true, _ -> Assert.Fail "Zero is not a positive count."
    | false, _ -> ()
