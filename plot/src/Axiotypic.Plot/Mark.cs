// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics;
using Axiotypic.Statistics;

namespace Axiotypic.Plot;

/// <summary>Makes the layers of a panel.</summary>
/// <remarks>Preparation calculates statistics. A function layer samples its function when you create the layer.</remarks>
public static partial class Mark
{
    /// <summary>Copies two arrays and draws a point for each pair of values.</summary>
    /// <typeparam name="TX">The type of the horizontal positions.</typeparam>
    /// <typeparam name="TY">The type of the vertical positions.</typeparam>
    /// <exception cref="ArgumentNullException">An array is null.</exception>
    /// <exception cref="ArgumentException">The arrays have different lengths.</exception>
    public static Layer Points<TX, TY>(TX[] x, TY[] y)
        where TX : notnull
        where TY : notnull
    {
        ArgumentNullException.ThrowIfNull(x);
        ArgumentNullException.ThrowIfNull(y);
        return Points(Column.Copy(x), Column.Copy(y));
    }

    /// <summary>Draws a point for each row of two columns.</summary>
    /// <typeparam name="TX">The type of the horizontal positions.</typeparam>
    /// <typeparam name="TY">The type of the vertical positions.</typeparam>
    /// <exception cref="ArgumentNullException">A column is null.</exception>
    /// <exception cref="ArgumentException">The columns have different lengths.</exception>
    public static Layer Points<TX, TY>(Column<TX> x, Column<TY> y)
        where TX : notnull
        where TY : notnull
    {
        return Pair(MarkKind.Points, x, y);
    }

    /// <summary>Copies two arrays and joins the pairs of values with a line, in order.</summary>
    /// <typeparam name="TX">The type of the horizontal positions.</typeparam>
    /// <typeparam name="TY">The type of the vertical positions.</typeparam>
    /// <exception cref="ArgumentNullException">An array is null.</exception>
    /// <exception cref="ArgumentException">The arrays have different lengths.</exception>
    public static Layer Line<TX, TY>(TX[] x, TY[] y)
        where TX : notnull
        where TY : notnull
    {
        ArgumentNullException.ThrowIfNull(x);
        ArgumentNullException.ThrowIfNull(y);
        return Line(Column.Copy(x), Column.Copy(y));
    }

    /// <summary>Joins the rows of two columns with a line, in row order.</summary>
    /// <typeparam name="TX">The type of the horizontal positions.</typeparam>
    /// <typeparam name="TY">The type of the vertical positions.</typeparam>
    /// <exception cref="ArgumentNullException">A column is null.</exception>
    /// <exception cref="ArgumentException">The columns have different lengths.</exception>
    public static Layer Line<TX, TY>(Column<TX> x, Column<TY> y)
        where TX : notnull
        where TY : notnull
    {
        return Pair(MarkKind.Line, x, y);
    }

    /// <summary>Draws the straight line of a fit that the caller already has.</summary>
    /// <typeparam name="T">The type of the horizontal limits.</typeparam>
    /// <param name="fit">The fit. The layer never fits again, so hiding the points cannot change the line.</param>
    /// <param name="domain">Where the line starts and ends on the horizontal axis.</param>
    /// <exception cref="ArgumentException"><paramref name="domain"/> is empty or has an infinite limit.</exception>
    public static Layer FittedLine<T>(LinearRegressionResult fit, Range<T> domain)
        where T : INumber<T>, IMinMaxValue<T>
    {
        return new(new FittedLineData(fit, Domain.Create(domain, nameof(domain))));
    }

    private static Layer Pair<TX, TY>(MarkKind kind, Column<TX> x, Column<TY> y)
        where TX : notnull
        where TY : notnull
    {
        CheckPair(x, y);
        return new(new PairData<TX, TY>(kind, x, y));
    }

    private static void CheckPair<TX, TY>(Column<TX> x, Column<TY> y)
        where TX : notnull
        where TY : notnull
    {
        ArgumentNullException.ThrowIfNull(x);
        ArgumentNullException.ThrowIfNull(y);
        if (x.Values.Length != y.Values.Length)
        {
            throw new ArgumentException(
                $"The columns need the same length, but x has {x.Values.Length} values and y has {y.Values.Length}.",
                nameof(y));
        }
    }
}
