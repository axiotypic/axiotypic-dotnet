// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Numerics.RandomNumbers;

public sealed partial class SobolSequence
{
    // Store each bit's directions together. Moving to the next point reads just one such row.
    private static long[] CreateDirections()
    {
        var directions = new long[Bits * MaxDimension];
        for (var bit = 0; bit < Bits; bit++)
        {
            directions[bit * MaxDimension] = 1L << (Bits - bit - 1);
        }

        // Joe and Kuo, new-joe-kuo-6.21201 (2008 copyright, BSD terms in THIRD-PARTY-NOTICES.txt).
        // Keep the source's one-based dimension, coefficient bits and initial numerators in order.
        Set(2, 0, [1]);
        Set(3, 1, [1, 3]);
        Set(4, 1, [1, 3, 1]);
        Set(5, 2, [1, 1, 1]);
        Set(6, 1, [1, 1, 3, 3]);
        Set(7, 4, [1, 3, 5, 13]);
        Set(8, 2, [1, 1, 5, 5, 17]);
        Set(9, 4, [1, 1, 5, 5, 5]);
        Set(10, 7, [1, 1, 7, 11, 19]);
        Set(11, 11, [1, 1, 5, 1, 1]);
        Set(12, 13, [1, 1, 1, 3, 11]);
        Set(13, 14, [1, 3, 5, 5, 31]);
        Set(14, 1, [1, 3, 3, 9, 7, 49]);
        Set(15, 13, [1, 1, 1, 15, 21, 21]);
        Set(16, 16, [1, 3, 1, 13, 27, 49]);
        Set(17, 19, [1, 1, 1, 15, 7, 5]);
        Set(18, 22, [1, 3, 1, 15, 13, 25]);
        Set(19, 25, [1, 1, 5, 5, 19, 61]);
        Set(20, 1, [1, 3, 7, 11, 23, 15, 103]);
        Set(21, 4, [1, 3, 7, 13, 13, 15, 69]);
        Set(22, 7, [1, 1, 3, 13, 7, 35, 63]);
        Set(23, 8, [1, 3, 5, 9, 1, 25, 53]);
        Set(24, 14, [1, 3, 1, 13, 9, 35, 107]);
        Set(25, 19, [1, 3, 1, 5, 27, 61, 31]);
        Set(26, 21, [1, 1, 5, 11, 19, 41, 61]);
        Set(27, 28, [1, 3, 5, 3, 3, 13, 69]);
        Set(28, 31, [1, 1, 7, 13, 1, 19, 1]);
        Set(29, 32, [1, 3, 7, 5, 13, 19, 59]);
        Set(30, 37, [1, 1, 3, 9, 25, 29, 41]);
        Set(31, 41, [1, 3, 5, 13, 23, 1, 55]);
        Set(32, 42, [1, 3, 7, 3, 13, 59, 17]);
        Set(33, 50, [1, 3, 1, 3, 5, 53, 69]);
        Set(34, 55, [1, 1, 5, 5, 23, 33, 13]);
        Set(35, 56, [1, 1, 7, 7, 1, 61, 123]);
        Set(36, 59, [1, 1, 7, 9, 13, 61, 49]);
        Set(37, 62, [1, 3, 3, 5, 3, 55, 33]);
        Set(38, 14, [1, 3, 1, 15, 31, 13, 49, 245]);
        Set(39, 21, [1, 3, 5, 15, 31, 59, 63, 97]);
        Set(40, 22, [1, 3, 1, 11, 11, 11, 77, 249]);
        Set(41, 38, [1, 3, 1, 11, 27, 43, 71, 9]);
        Set(42, 47, [1, 1, 7, 15, 21, 11, 81, 45]);
        Set(43, 49, [1, 3, 7, 3, 25, 31, 65, 79]);
        Set(44, 50, [1, 3, 1, 1, 19, 11, 3, 205]);
        Set(45, 52, [1, 1, 5, 9, 19, 21, 29, 157]);
        Set(46, 56, [1, 3, 7, 11, 1, 33, 89, 185]);
        Set(47, 67, [1, 3, 3, 3, 15, 9, 79, 71]);
        Set(48, 70, [1, 3, 7, 11, 15, 39, 119, 27]);
        Set(49, 84, [1, 1, 3, 1, 11, 31, 97, 225]);
        Set(50, 97, [1, 1, 1, 3, 23, 43, 57, 177]);
        Set(51, 103, [1, 3, 7, 7, 17, 17, 37, 71]);
        Set(52, 115, [1, 3, 1, 5, 27, 63, 123, 213]);
        Set(53, 122, [1, 1, 3, 5, 11, 43, 53, 133]);
        Set(54, 8, [1, 3, 5, 5, 29, 17, 47, 173, 479]);
        Set(55, 13, [1, 3, 3, 11, 3, 1, 109, 9, 69]);
        Set(56, 16, [1, 1, 1, 5, 17, 39, 23, 5, 343]);
        Set(57, 22, [1, 3, 1, 5, 25, 15, 31, 103, 499]);
        Set(58, 25, [1, 1, 1, 11, 11, 17, 63, 105, 183]);
        Set(59, 44, [1, 1, 5, 11, 9, 29, 97, 231, 363]);
        Set(60, 47, [1, 1, 5, 15, 19, 45, 41, 7, 383]);
        Set(61, 52, [1, 3, 7, 7, 31, 19, 83, 137, 221]);
        Set(62, 55, [1, 1, 1, 3, 23, 15, 111, 223, 83]);
        Set(63, 59, [1, 1, 5, 13, 31, 15, 55, 25, 161]);
        Set(64, 62, [1, 1, 3, 13, 25, 47, 39, 87, 257]);
        return directions;

        // Joe and Kuo, equations (1) and (2), https://web.maths.unsw.edu.au/~fkuo/sobol/joe-kuo-notes.pdf.
        // Scale every direction to the same denominator 2^Bits before applying the recurrence.
        void Set(int dimension, int coefficients, ReadOnlySpan<int> initial)
        {
            var degree = initial.Length;
            var column = dimension - 1;
            for (var bit = 0; bit < degree; bit++)
            {
                directions[bit * MaxDimension + column] = (long)initial[bit] << (Bits - bit - 1);
            }

            for (var bit = degree; bit < Bits; bit++)
            {
                var oldest = directions[(bit - degree) * MaxDimension + column];
                var value = oldest ^ (oldest >> degree);
                for (var lag = 1; lag < degree; lag++)
                {
                    if ((coefficients & (1 << (degree - 1 - lag))) != 0)
                    {
                        value ^= directions[(bit - lag) * MaxDimension + column];
                    }
                }

                directions[bit * MaxDimension + column] = value;
            }
        }
    }
}
