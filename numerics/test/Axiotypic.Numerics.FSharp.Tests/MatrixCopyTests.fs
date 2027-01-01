// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

module Axiotypic.Numerics.FSharp.Tests.MatrixCopyTests

open System
open System.Collections.Generic
open Axiotypic.Numerics
open Axiotypic.Numerics.LinearAlgebra
open Xunit

let private rowsOf (matrix: NumericMatrix<'T>) = [| for i in 0 .. matrix.RowCount - 1 -> matrix.RowSpan(i).ToArray() |]

[<Fact>]
let ``only Wrap shares the array`` () =
    let values = [| 1; 2; 3; 4; 5; 6 |]
    let shared = Matrix.Wrap(values, 2, 3)
    let copy = Matrix.Copy(values, 2, 3)
    let fromSpan = Matrix.Copy(ReadOnlySpan values, 2, 3)
    let fromWritableSpan = Matrix.Copy(values.AsSpan(), 2, 3)
    values[5] <- 60
    copy.RowSpan(0)[0] <- 10
    Assert.Equal<int array>([| [| 1; 2; 3 |]; [| 4; 5; 60 |] |], rowsOf shared)
    Assert.Equal<int array>([| [| 10; 2; 3 |]; [| 4; 5; 6 |] |], rowsOf copy)
    Assert.Equal<int array>([| [| 1; 2; 3 |]; [| 4; 5; 6 |] |], rowsOf fromSpan)
    Assert.Equal<int array>([| [| 1; 2; 3 |]; [| 4; 5; 6 |] |], rowsOf fromWritableSpan)
    shared.RowSpan(1)[0] <- 40
    Assert.Equal<int>([| 1; 2; 3; 40; 5; 60 |], values)

[<Fact>]
let ``copy rows from arrays and lists`` () =
    let jagged = [| [| 1.; 2.; 3. |]; [| 4.; 5.; 6. |] |]
    let fromArrays = Matrix.Copy jagged
    let fromLists = Matrix.Copy([| [ 1.; 2.; 3. ] :> IReadOnlyList<float>; [| 4.; 5.; 6. |] |])
    jagged[1][2] <- 60.
    Assert.Equal<float array>([| [| 1.; 2.; 3. |]; [| 4.; 5.; 6. |] |], rowsOf fromArrays)
    Assert.Equal<float array>([| [| 1.; 2.; 3. |]; [| 4.; 5.; 6. |] |], rowsOf fromLists)

[<Fact>]
let ``reject a value too few and rows of unequal length`` () =
    let rows: NaInt<int> array array = [| [| 1; 2 |]; [| 3; 4; 5 |]; [| 6 |] |] |> Array.map (Array.map NaInt<int>)

    Assert.Throws<ArgumentException>("values", (fun () -> Matrix.Wrap([| 1; 2; 3; 4; 5 |], 2, 3) |> ignore)) |> ignore

    Assert.Throws<ArgumentException>("values", (fun () -> Matrix.Copy([| 1; 2; 3; 4; 5 |], 2, 3) |> ignore)) |> ignore

    Assert.Throws<ArgumentException>("rows", (fun () -> Matrix.Copy rows |> ignore)) |> ignore
