// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics;
using System.Numerics.Tensors;
using Axiotypic.Numerics.LinearAlgebra;

namespace Axiotypic.Numerics;

/// <summary>
/// The factorizations work on real numbers but take any number type. The error for an entry with an imaginary part must
/// say so, because the entry can be finite.
/// </summary>
public sealed class ComplexEntryTests
{
    private const string NotReal = "All entries must be real. At least one has an imaginary part.";
    private const string NotFinite = "All entries must be finite.";

    public static TheoryData<string> Calls =>
    [
        "LU", "QR", "SVD", "SingularValues", "Cholesky", "CholeskyTriangle", "CholeskyTryCreate",
        "CholeskyTryCreateTriangle", "CholeskyPivoted", "CholeskyPivotedTriangle", "Eigen", "EigenTriangle",
        "Eigenvalues", "Triangular", "TriangularTranspose", "TriangularMany", "Design", "Response",
    ];

    [Theory]
    [MemberData(nameof(Calls))]
    public void AnEntryWithAnImaginaryPartIsReportedAsNotReal(string call)
    {
        foreach (var entry in new Complex[] { new(1, 2), new(0, 2), new(1, -double.Epsilon) })
        {
            Assert.True(Complex.IsFinite(entry));
            AssertRejected(call, entry, NotReal);
        }
    }

    [Theory]
    [MemberData(nameof(Calls))]
    public void AnEntryThatIsNotFiniteIsReportedAsNotFinite(string call)
    {
        foreach (var entry in new Complex[]
        {
            new(double.NaN, 0), new(double.PositiveInfinity, 0), new(double.NaN, 1), new(1, double.NaN),
            new(1, double.NegativeInfinity),
        })
        {
            AssertRejected(call, entry, NotFinite);
        }
    }

    [Theory]
    [MemberData(nameof(Calls))]
    public void EntriesWithoutAnImaginaryPartAreRead(string call)
    {
        Call(call, new Complex(1, 0), transposed: false);
        Call(call, new Complex(1, -0.0), transposed: true);
    }

    [Fact]
    public void AComplexMatrixWithoutImaginaryPartsHasTheFactorOfTheRealOne()
    {
        var expected = LuFactorization.Create(new ReadOnlyTensorSpan<double>([4, 1, 1, 9], [2, 2])).GetU();
        var actual = LuFactorization.Create(new ReadOnlyTensorSpan<Complex>([4, 1, 1, 9], [2, 2])).GetU();
        Assert.Equal([4, 1, 0, 8.75], [expected[0, 0], expected[0, 1], expected[1, 0], expected[1, 1]]);
        Assert.Equal([4, 1, 0, 8.75], [actual[0, 0], actual[0, 1], actual[1, 0], actual[1, 1]]);
    }

    private static void AssertRejected(string call, Complex entry, string message)
    {
        foreach (var transposed in new[] { false, true })
        {
            var error = Assert.Throws<NumericsArgumentException>(() => Call(call, entry, transposed));
            Assert.StartsWith(message, error.Message, StringComparison.Ordinal);
            Assert.Equal(call switch { "Design" => "design", "Response" => "response", _ => "matrix" },
                error.ParamName);
        }
    }

    // The entry is in both triangles. A transposed view has no adjacent rows, so it is read in another way.
    private static void Call(string call, Complex entry, bool transposed)
    {
        Complex[] values = [4, entry, entry, 9];
        var matrix = new ReadOnlyTensorSpan<Complex>(values, [2, 2], transposed ? [1, 2] : [2, 1]);
        var solution = new double[2];
        switch (call)
        {
            case "LU":
                _ = LuFactorization.Create(matrix);
                break;
            case "QR":
                _ = QrFactorization.Create(matrix);
                break;
            case "SVD":
                _ = SvdFactorization.Create(matrix);
                break;
            case "SingularValues":
                _ = SvdFactorization.ComputeSingularValues(matrix);
                break;
            case "Cholesky":
                _ = CholeskyFactorization.Create(matrix);
                break;
            case "CholeskyTriangle":
                _ = CholeskyFactorization.Create(matrix, Triangle.Upper);
                break;
            case "CholeskyTryCreate":
                _ = CholeskyFactorization.TryCreate(matrix, out _);
                break;
            case "CholeskyTryCreateTriangle":
                _ = CholeskyFactorization.TryCreate(matrix, Triangle.Lower, out _);
                break;
            case "CholeskyPivoted":
                _ = CholeskyFactorization.CreatePivoted(matrix, 0);
                break;
            case "CholeskyPivotedTriangle":
                _ = CholeskyFactorization.CreatePivoted(matrix, 0, Triangle.Lower);
                break;
            case "Eigen":
                _ = SymmetricEigenDecomposition.Create(matrix);
                break;
            case "EigenTriangle":
                _ = SymmetricEigenDecomposition.Create(matrix, Triangle.Upper);
                break;
            case "Eigenvalues":
                _ = SymmetricEigenDecomposition.ComputeEigenvalues(matrix);
                break;
            case "Triangular":
                Triangular.Solve(matrix, [1, 2], solution, Triangle.Lower);
                break;
            case "TriangularTranspose":
                Triangular.Solve(matrix, [1, 2], solution, Triangle.Lower, transpose: true);
                break;
            case "TriangularMany":
                Triangular.SolveMany(matrix, new ReadOnlyTensorSpan<double>([1, 2], [2, 1], [1, 0]),
                    new TensorSpan<double>(solution, [2, 1], [1, 0]), Triangle.Lower);
                break;
            case "Design":
                _ = LeastSquares.Create(matrix);
                break;
            case "Response":
                _ = LeastSquares.Create(new ReadOnlyTensorSpan<double>([1, 2, 3, 5], [2, 2])).Solve(
                    new ReadOnlyTensorSpan<Complex>(values, [2], transposed ? [2] : [1]));
                break;
            default:
                throw new ArgumentOutOfRangeException(nameof(call), call, "Unknown call.");
        }
    }
}
