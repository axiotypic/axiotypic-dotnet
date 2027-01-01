// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

module Axiotypic.Numerics.FSharp.Tests.MatrixOperandTests

open System
open Axiotypic.Numerics.LinearAlgebra
open Xunit

let private entries (matrix: NumericMatrix<float>) = matrix.ToArray() |> Seq.cast<float> |> Seq.toArray

let private matrix () = NumericMatrix [| [| 1.0; 2.0 |]; [| 3.0; 4.0 |] |]

let private readOnly () : ReadOnlyNumericMatrix<float> = NumericMatrix<float>.op_Implicit(matrix ())

[<Fact>]
let ``add and multiply every pair of writable and read-only matrices`` () =
    let a = matrix ()
    let r = readOnly ()

    for sum in [ a.AddElementwise a; a.AddElementwise r; r.AddElementwise a; r.AddElementwise r ] do
        Assert.Equal<float>([| 2.0; 4.0; 6.0; 8.0 |], entries sum)

    for product in
        [ a.MultiplyElementwise a; a.MultiplyElementwise r; r.MultiplyElementwise a; r.MultiplyElementwise r ] do
        Assert.Equal<float>([| 1.0; 4.0; 9.0; 16.0 |], entries product)

// A second Add on the matrix types would stop the first four of these from compiling, because F# could not infer the
// type of the operand.
[<Fact>]
let ``existing calls to Add still compile`` () =
    let a = matrix ()
    let add = a.Add
    let addTo (x: NumericMatrix<float>) y = x.Add y
    let total = Array.fold (fun (sum: NumericMatrix<float>) m -> sum.Add m) a [| a |]
    let empty = NumericMatrix<float>.Empty.Add(Unchecked.defaultof<_>)
    let typed: NumericMatrix<float> -> NumericMatrix<float> = a.Add

    Assert.Equal(0, empty.RowCount)

    for sum in [ add a; addTo a a; total; typed a; a.Add(other = a); (readOnly ()).Add(other = a) ] do
        Assert.Equal<float>([| 2.0; 4.0; 6.0; 8.0 |], entries sum)

[<Fact>]
let ``the matrix product differs from the element-wise product`` () =
    let a = matrix ()
    let product = NumericMatrix<float>(2, 2)
    let x = a.AsReadOnlyTensorSpan()
    let destination = product.AsTensorSpan()
    Matrix.Multiply(&x, &x, &destination)
    Assert.Equal<float>([| 7.0; 10.0; 15.0; 22.0 |], entries product)

    Matrix.MultiplyElementwise<float>(a, a, product)
    Assert.Equal<float>([| 1.0; 4.0; 9.0; 16.0 |], entries product)

// F# infers the element type from the first input if that is read-only, whatever the second one is.
[<Fact>]
let ``a read-only first input needs no element type`` () =
    let a = matrix ()
    let r = readOnly ()
    let result = NumericMatrix<float>(2, 2)

    Matrix.MultiplyElementwise(r, r, result)
    Assert.Equal<float>([| 1.0; 4.0; 9.0; 16.0 |], entries result)
    Matrix.MultiplyElementwise(r, a, result)
    Assert.Equal<float>([| 1.0; 4.0; 9.0; 16.0 |], entries result)
    Matrix.Add(r, a, result)
    Assert.Equal<float>([| 2.0; 4.0; 6.0; 8.0 |], entries result)

[<Fact>]
let ``a read-only operand of another shape is rejected`` () =
    let wrong = ReadOnlyNumericMatrix<float>(1, 2)
    let a = matrix ()
    Assert.Throws<ArgumentException>("other", fun () -> a.AddElementwise wrong |> ignore) |> ignore
    Assert.Throws<ArgumentException>("other", fun () -> a.MultiplyElementwise wrong |> ignore) |> ignore
