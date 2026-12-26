// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics;

namespace Axiotypic.Numerics;

/// <summary>Plane rotations and orthogonal bases for the two Jacobi algorithms.</summary>
internal static class Jacobi
{
    public const int MaxSweeps = 100;

    public static double[] Identity(int order)
    {
        var result = new double[checked(order * order)];
        Identity(result, order);
        return result;
    }

    public static void Identity(Span<double> matrix, int order)
    {
        matrix.Clear();
        for (var i = 0; i < order; i++)
        {
            matrix[i * order + i] = 1;
        }
    }

    // The direct form 1 / sqrt(1 + t²) is too large on average for a small tangent. Every rotation would
    // then lengthen its columns, and the vectors and singular values would grow with the number of rotations.
    public static double Cosine(double tangent)
    {
        var square = tangent * tangent;
        var root = Math.Sqrt(1 + square);
        return 1 - square / (root * (1 + root));
    }

    // Rotate contiguous columns with [c s; -s c]. Subtract before multiplying
    // by c so a 45-degree rotation annihilates identical columns exactly.
    public static void Rotate(Span<double> x, Span<double> y, double cosine, double tangent)
    {
        var c = new Vector<double>(cosine);
        var t = new Vector<double>(tangent);
        while (x.Length >= Vector<double>.Count)
        {
            var a = new Vector<double>(x);
            var b = new Vector<double>(y);
            (c * (a - t * b)).CopyTo(x);
            (c * (b + t * a)).CopyTo(y);
            x = x[Vector<double>.Count..];
            y = y[Vector<double>.Count..];
        }

        for (var i = 0; i < x.Length; i++)
        {
            var a = x[i];
            var b = y[i];
            x[i] = cosine * (a - tangent * b);
            y[i] = cosine * (b + tangent * a);
        }
    }

    public static double[] ToRowMajor(double[] columns, int rows, int count)
    {
        var result = new double[columns.Length];
        DenseMatrix.Transpose(columns, count, rows, result);
        return result;
    }

    public static void SwapColumns(Span<double> matrix, int rows, int p, int q)
    {
        var x = matrix.Slice(p * rows, rows);
        var y = matrix.Slice(q * rows, rows);
        for (var i = 0; i < rows; i++)
        {
            (x[i], y[i]) = (y[i], x[i]);
        }
    }
}
