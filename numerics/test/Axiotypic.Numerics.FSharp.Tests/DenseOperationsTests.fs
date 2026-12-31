// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

module Axiotypic.Numerics.FSharp.Tests.DenseOperationsTests

open System
open System.Numerics.Tensors
open Axiotypic.DataFrames
open Axiotypic.Statistics
open Axiotypic.Numerics.LinearAlgebra
open Xunit

[<Fact>]
let ``solve two fitted responses with one pivoted QR`` () =
    let shape = [| 3n; 2n |]
    let design = ReadOnlyTensorSpan<double>([| 1.; 0.; 1.; 1.; 1.; 2. |], ReadOnlySpan<nativeint>(shape))
    let responses = ReadOnlyTensorSpan<double>([| 1.; 5.; 3.; 2.; 5.; -1. |], ReadOnlySpan<nativeint>(shape))
    let qr = QrFactorization.Create(&design, pivotColumns = true)
    let coefficients = Array.zeroCreate<double> 4
    let output = TensorSpan<double>(coefficients, ReadOnlySpan<nativeint>([| 2n; 2n |]))
    qr.SolveMany(&responses, &output)
    Array.iter2 (fun expected actual -> Assert.Equal(expected, actual, 1e-12)) [| 1.; 5.; 2.; -3. |] coefficients

[<Fact>]
let ``Gram and transposed multiplication agree for single precision`` () =
    let shape = [| 2n; 2n |]
    let x = ReadOnlyTensorSpan<single>([| 1.f; 2.f; 3.f; 4.f |], ReadOnlySpan<nativeint>(shape))
    let a = Array.zeroCreate<single> 4
    let b = Array.zeroCreate<single> 4
    let gram = TensorSpan<single>(a, ReadOnlySpan<nativeint>(shape))
    let product = TensorSpan<single>(b, ReadOnlySpan<nativeint>(shape))
    Matrix.Gram(&x, &gram, false)
    Matrix.Multiply(&x, &x, &product, 1.f, 0.f, true, false)
    Assert.Equal<single>([| 10.f; 14.f; 14.f; 20.f |], a)
    Assert.Equal<single>(a, b)

[<Fact>]
let ``rolling statistics take their result type from the destination`` () =
    let income = [| 10.0; 11.0; 22.0; 22.0 |]
    let hours = [| 3; 2; 1; 5 |]
    let variance = Array.zeroCreate<float> 4
    let correlation = Array.zeroCreate<single> 4
    Stats.RollingVariance(ReadOnlySpan income, 2, Span variance)
    Stats.RollingCorrelation(ReadOnlySpan income, ReadOnlySpan hours, 2, Span correlation)
    Assert.Equal<float>([| nan; 0.5; 60.5; 0.0 |], variance)
    Assert.Equal<single>([| nanf; -1.f; -1.f; nanf |], correlation)

[<Fact>]
let ``estimate how close a matrix is to a singular one`` () =
    // The diagonal is 4 and 1, so the reciprocal condition number is 1/4.
    let matrix = ReadOnlyTensorSpan<double>([| 4.; 0.; 0.; 1. |], ReadOnlySpan [| 2n; 2n |])
    let lu = LuFactorization.Create &matrix
    let cholesky = CholeskyFactorization.Create &matrix
    Assert.Equal(0.25, lu.EstimateReciprocalConditionNumber(), 1e-15)
    Assert.Equal(0.25, cholesky.EstimateReciprocalConditionNumber(), 1e-15)

[<Fact>]
let ``factor a matrix from one triangle`` () =
    // The entry below the diagonal is not read.
    let matrix = ReadOnlyTensorSpan<double>([| 4.; 2.; nan; 5. |], ReadOnlySpan [| 2n; 2n |])
    let cholesky = CholeskyFactorization.Create(&matrix, Triangle.Upper)
    let eigen = SymmetricEigenDecomposition.Create(&matrix, Triangle.Upper)
    Assert.Equal<double>([| 1.; 2. |], cholesky.Solve(ReadOnlySpan [| 8.; 12. |]))
    Assert.Equal(9., eigen.Eigenvalues[0] + eigen.Eigenvalues[1], 1e-14)

[<Fact>]
let ``match on whether a matrix is positive definite`` () =
    let firstPivot (diagonal: double) =
        let matrix = ReadOnlyTensorSpan<double>([| diagonal; 2.; 2.; diagonal |], ReadOnlySpan [| 2n; 2n |])

        match CholeskyFactorization.TryCreate &matrix with
        | true, NonNull factor -> Some(factor.GetLDiagonal 0)
        | _ -> None

    Assert.Equal(Some 2., firstPivot 4.)
    Assert.Equal(None, firstPivot 1.)

[<Fact>]
let ``factor a matrix through its tensor view`` () =
    let covariances = NumericMatrix [| [| 4.; 2. |]; [| 2.; 5. |] |]
    let view = covariances.AsReadOnlyTensorSpan()
    let cholesky = CholeskyFactorization.Create &view
    let lower = cholesky.GetL()
    Assert.Equal<double>([| 2.; 0. |], lower.RowSpan(0).ToArray())
    Assert.Equal<double>([| 1.; 2. |], lower.RowSpan(1).ToArray())
    let writable = covariances.AsTensorSpan()
    writable.Fill 1.
    Assert.Equal(1., covariances[1, 1])

[<Fact>]
let ``read entries of an inverse`` () =
    let matrix = ReadOnlyTensorSpan<double>([| 4.; 2.; 2.; 5. |], ReadOnlySpan [| 2n; 2n |])
    let covariance = CholeskyFactorization.Create(&matrix).GetInverse()
    Assert.Equal<double>([| 0.3125; -0.125 |], covariance.RowSpan(0).ToArray())
    Assert.Equal(0.5, sqrt covariance[1, 1])
    Assert.Equal(0.25, LuFactorization.Create(&matrix).GetInverse()[1, 1])

[<Fact>]
let ``multiply a sparse matrix by a vector and by a tensor`` () =
    // Two documents, and the number of times that each contains each of four words.
    let counts =
        SparseMatrix.FromCoordinates(
            2,
            4,
            ReadOnlySpan [| 0; 1; 0; 0 |],
            ReadOnlySpan [| 3; 1; 0; 3 |],
            ReadOnlySpan [| 1.; 2.; 5.; 1. |]
        )

    Assert.Equal(3, counts.StoredCount)
    Assert.Equal<int>([| 0; 3 |], counts.RowColumns(0).ToArray())
    Assert.Equal<double>([| 5.; 2. |], counts.RowValues(0).ToArray())
    Assert.Equal(2., counts[1, 1])

    let scores = Array.zeroCreate<double> 2
    Matrix.MultiplyVector(counts, ReadOnlySpan [| 1.; 10.; 100.; 1000. |], Span scores)
    Assert.Equal<double>([| 2005.; 20. |], scores)
    let totals = Array.zeroCreate<double> 4
    Matrix.MultiplyVector(counts, ReadOnlySpan [| 1.; 1. |], Span totals, 1., 0., transpose = true)
    Assert.Equal<double>([| 5.; 2.; 0.; 2. |], totals)

    let right = ReadOnlyTensorSpan<double>([| 1.; 0.; 0.; 1. |], ReadOnlySpan<nativeint>([| 4n; 1n |]))
    let product = TensorSpan<double>(scores, ReadOnlySpan<nativeint>([| 2n; 1n |]))
    let reordered = counts.SelectRows(ReadOnlySpan [| 1; 0 |])
    Matrix.Multiply(reordered.ScaleColumns(ReadOnlySpan [| 1.; 1.; 1.; 0.5 |]), &right, &product)
    Assert.Equal<double>([| 0.; 6. |], scores)

[<Fact>]
let ``fit a sparse design with a nonzero residual`` () =
    let design =
        SparseMatrix.FromCompressedRows(
            3,
            2,
            ReadOnlySpan [| 0; 1; 2; 4 |],
            ReadOnlySpan [| 0; 1; 0; 1 |],
            ReadOnlySpan [| 1.; 1.; 1.; 1. |]
        )

    let fit = SparseLeastSquares.Solve(design, ReadOnlySpan [| 1.; 2.; 4. |], maxIterations = 20)
    Assert.True(fit.Converged)
    Assert.Equal(SparseLeastSquaresStatus.NormalResidualTolerance, fit.Status)
    Assert.Equal(2, fit.Iterations)
    Assert.Equal(4. / 3., fit.Coefficients[0], 1e-13)
    Assert.Equal(7. / 3., fit.Coefficients[1], 1e-13)
    Assert.Equal(1. / sqrt 3., fit.ResidualNorm, 1e-13)
    Assert.Equal(0., fit.NormalResidualNorm, 1e-13)

[<Fact>]
let ``store the nonzero elements of a dense matrix`` () =
    let dense = ReadOnlyTensorSpan<single>([| 0.f; 2.f; 0.f; 0.f |], ReadOnlySpan<nativeint>([| 2n; 2n |]))
    let sparse = SparseMatrix.FromDense &dense
    Assert.Equal<int>([| 0; 1; 1 |], sparse.RowOffsets.ToArray())
    Assert.Equal<int>([| 1 |], sparse.ColumnIndices.ToArray())
    let copy = SparseMatrix.FromCompressedRows(2, 2, sparse.RowOffsets, sparse.ColumnIndices, sparse.Values)
    Assert.Equal(2.f, copy[0, 1])
