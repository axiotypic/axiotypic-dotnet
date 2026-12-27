// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics;
using System.Runtime.CompilerServices;

namespace Axiotypic.Numerics;

internal static partial class TridiagonalEigen
{
    // An eigenvalue takes about two sweeps on average. LAPACK has the same limit.
    private const int MaxSweepsPerValue = 30;

    // Makes the tridiagonal matrix diagonal by the QL algorithm, and returns whether it converged. Entry i of the
    // off-diagonal is between i and i + 1. The small eigenvalues converge first, at the start, where the small variables
    // are. The eigenvalues do not depend on whether the rotations are kept.
    private static bool Iterate(Span<double> diagonal, Span<double> off, Rotations rotations)
    {
        var remaining = (long)MaxSweepsPerValue * diagonal.Length;
        for (var current = 0; current < diagonal.Length;)
        {
            var stop = current;
            while (stop < diagonal.Length - 1 && !IsNegligible(diagonal, off, stop))
            {
                stop++;
            }

            if (stop == current)
            {
                current++;
            }
            else if (remaining-- > 0)
            {
                Sweep(diagonal, off, current, stop, ref rotations);
            }
            else
            {
                return false;
            }
        }

        rotations.Apply();
        return true;
    }

    // The same test as the Jacobi method uses, squared.
    private static bool IsNegligible(ReadOnlySpan<double> diagonal, ReadOnlySpan<double> off, int i)
        => off[i] * off[i] <= DoubleConstants.MachineEpsilon * DoubleConstants.MachineEpsilon * Math.Abs(diagonal[i])
            * Math.Abs(diagonal[i + 1]);

    // One sweep of rotations from the row at stop to the row at current, where an eigenvalue converges. This is
    // equation 12 of Bowdler et al. (1968), with the shift added back to each entry of the new diagonal. LAPACK's
    // dsterf has the same form, which it calls Pal-Walker-Kahan, but with the squares of the cosines and sines. The
    // common form of an implicit sweep, as in dsteqr, gets the pivot from two larger terms that nearly cancel. That can
    // lose every digit of a small eigenvalue if the scales differ.
    private static void Sweep(Span<double> diagonal, Span<double> off, int current, int stop, ref Rotations rotations)
    {
        // The shift is the eigenvalue of the first two rows that is closer to diagonal[current].
        var coupling = off[current];
        var half = (diagonal[current + 1] - diagonal[current]) / (2 * coupling);
        var shift = diagonal[current] - coupling / (half + Math.CopySign(double.Hypot(half, 1), half));
        var cosine = 1.0;
        var sine = 0.0;

        // The entry on the diagonal of the row that the last rotation left, less the shift. It is the pivot times the
        // cosine of that rotation.
        var pivot = diagonal[stop] - shift;
        var entry = pivot;
        rotations.Begin(stop);
        for (var i = stop - 1; i >= current; i--)
        {
            var next = off[i];
            var length = Math.Sqrt(next * next + pivot * pivot);
            if (length < 1e-140)
            {
                // The squares lose digits to underflow.
                length = double.Hypot(next, pivot);
            }

            if (i < stop - 1)
            {
                off[i + 1] = sine * length;
            }

            var product = cosine * next;
            (cosine, sine) = length == 0 ? (1, 0) : (pivot / length, next / length);
            pivot = cosine * (diagonal[i] - shift) - sine * product;
            var previous = entry;
            entry = cosine * pivot;
            diagonal[i + 1] = previous + (diagonal[i] - entry);
            rotations.Add(cosine, sine);
        }

        diagonal[current] = entry + shift;
        off[current] = sine * pivot;
        rotations.End();
    }

    /// <summary>Applies many sweeps of rotations of adjacent rows to a narrow strip of the columns at a time.</summary>
    /// <remarks>
    /// A sweep over whole rows reads the matrix from memory. Here, the rows of a strip that a group of sweeps needs at
    /// one time fit in the first-level cache. See Van Zee, van de Geijn and Quintana-Ortí (2014), Restructuring the
    /// Tridiagonal and Bidiagonal QR Algorithms for Performance, https://doi.org/10.1145/2535371.
    /// </remarks>
    private ref struct Rotations
    {
        // Sweeps to keep before applying them.
        public const int MaxSweeps = 48;

        // Columns in a strip. This is a multiple of four vectors of any size up to 512 bits.
        private const int Width = 32;

        // Rotations that a sweep advances before the next sweep follows.
        private const int Advance = 32;

        private readonly Span<double> _strips;
        private readonly Span<double> _cosines;
        private readonly Span<double> _sines;
        private readonly int _order;
        private SweepList _sweeps;
        private int _count;
        private int _length;

        public Rotations(Span<double> strips, int order, Span<double> angles)
        {
            _strips = strips;
            _order = order;
            _cosines = angles[..(MaxSweeps * order)];
            _sines = angles.Slice(MaxSweeps * order, MaxSweeps * order);
        }

        /// <summary>Rounds the number of columns up to a whole number of strips.</summary>
        public static int GetPackedWidth(int order) => checked(order + Width - 1) / Width * Width;

        // Strip after strip, each with its rows adjacent. The zeros after a narrow strip keep the arithmetic on it from
        // being slow, as it is for subnormal numbers.
        public static void Pack(ReadOnlySpan<double> matrix, int order, Span<double> strips)
        {
            for (var i = 0; i < order; i++)
            {
                for (var j = 0; j < order; j += Width)
                {
                    var target = strips.Slice(j * order + i * Width, Width);
                    var count = Math.Min(Width, order - j);
                    matrix.Slice(i * order + j, count).CopyTo(target);
                    target[count..].Clear();
                }
            }
        }

        // Row i of the matrix is row rows[i] of the strips, and its column columns[j] is their column j.
        public static void Unpack(ReadOnlySpan<double> strips, int order, ReadOnlySpan<int> rows,
            ReadOnlySpan<int> columns, Span<double> matrix)
        {
            for (var i = 0; i < order; i++)
            {
                var target = matrix.Slice(i * order, order);
                for (var j = 0; j < order; j += Width)
                {
                    var targets = columns.Slice(j, Math.Min(Width, order - j));
                    var source = strips.Slice(j * order + rows[i] * Width, targets.Length);
                    for (var k = 0; k < source.Length; k++)
                    {
                        target[targets[k]] = source[k];
                    }
                }
            }
        }

        // Starts a sweep that rotates this row with the row before it, then that row with the one before it, and so on.
        public void Begin(int row)
        {
            _sweeps[_count] = (row, 0);
            _length = 0;
        }

        public void Add(double cosine, double sine)
        {
            if (_strips.IsEmpty)
            {
                return;
            }

            var index = _count * _order + _length++;
            _cosines[index] = cosine;
            _sines[index] = sine;
        }

        public void End()
        {
            if (_strips.IsEmpty)
            {
                return;
            }

            _sweeps[_count++].Length = _length;
            if (_count == MaxSweeps)
            {
                Apply();
            }
        }

        // Applies the sweeps that are waiting.
        public void Apply()
        {
            for (var strip = 0; strip < _strips.Length && _count > 0; strip += _order * Width)
            {
                ApplyTo(_strips.Slice(strip, _order * Width));
            }

            _count = 0;
        }

        // A sweep can rotate two rows as soon as the sweep before it has finished with both, so each sweep stays one row
        // behind.
        private readonly void ApplyTo(Span<double> strip)
        {
            Span<int> done = stackalloc int[MaxSweeps];
            done.Clear();
            for (var (last, finished) = (_order - 1 - Advance, false); !finished; last -= Advance)
            {
                finished = true;
                for (var k = 0; k < _count; k++)
                {
                    var (row, length) = _sweeps[k];
                    var from = done[k];
                    var to = Math.Clamp(row - last - k, from, length);
                    if (to > from)
                    {
                        var index = k * _order + from;
                        Rotate(strip, row - from, _cosines.Slice(index, to - from), _sines.Slice(index, to - from));
                        done[k] = to;
                    }

                    finished &= to == length;
                }
            }
        }

        // Each rotation leaves one row in registers for the next rotation.
        private static void Rotate(Span<double> strip, int row, ReadOnlySpan<double> cosines, ReadOnlySpan<double> sines)
        {
            const int Count = 4;
            var vectors = AsVectors(strip);
            var width = Width / Vector<double>.Count;
            for (var j = 0; j < width; j += Count)
            {
                var current = vectors.Slice(row * width + j, Count);
                var (x0, x1, x2, x3) = (current[0], current[1], current[2], current[3]);
                for (var i = 0; i < cosines.Length; i++)
                {
                    var cosine = new Vector<double>(cosines[i]);
                    var sine = new Vector<double>(sines[i]);
                    var next = vectors.Slice((row - i - 1) * width + j, Count);
                    var (y0, y1, y2, y3) = (next[0], next[1], next[2], next[3]);
                    current[0] = Vector.MultiplyAddEstimate(sine, y0, cosine * x0);
                    current[1] = Vector.MultiplyAddEstimate(sine, y1, cosine * x1);
                    current[2] = Vector.MultiplyAddEstimate(sine, y2, cosine * x2);
                    current[3] = Vector.MultiplyAddEstimate(sine, y3, cosine * x3);
                    x0 = Vector.MultiplyAddEstimate(-sine, x0, cosine * y0);
                    x1 = Vector.MultiplyAddEstimate(-sine, x1, cosine * y1);
                    x2 = Vector.MultiplyAddEstimate(-sine, x2, cosine * y2);
                    x3 = Vector.MultiplyAddEstimate(-sine, x3, cosine * y3);
                    current = next;
                }

                (current[0], current[1], current[2], current[3]) = (x0, x1, x2, x3);
            }
        }

        [InlineArray(MaxSweeps)]
        private struct SweepList
        {
            private (int Row, int Length) _first;
        }
    }
}
