// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Collections.Immutable;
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

    /// <summary>Draws a point for each record. Reads the records once, in order.</summary>
    /// <remarks>
    /// Calls <paramref name="x"/> and then <paramref name="y"/> once for each record. If the sequence or a selector throws,
    /// reading stops and the caller gets the same exception, even if disposing of the sequence then fails too.
    /// </remarks>
    /// <typeparam name="T">The type of a record.</typeparam>
    /// <typeparam name="TX">The type of the horizontal positions.</typeparam>
    /// <typeparam name="TY">The type of the vertical positions.</typeparam>
    /// <param name="rows">The records.</param>
    /// <param name="x">Selects the horizontal position of a record.</param>
    /// <param name="y">Selects the vertical position of a record.</param>
    /// <exception cref="ArgumentNullException">An argument is null.</exception>
    public static Layer Points<T, TX, TY>(IEnumerable<T> rows, Func<T, TX> x, Func<T, TY> y)
        where TX : notnull
        where TY : notnull
    {
        return Pair(MarkKind.Points, rows, x, y);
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

    /// <summary>Joins the records with a line, in order. Reads the records once.</summary>
    /// <remarks>
    /// Calls <paramref name="x"/> and then <paramref name="y"/> once for each record. If the sequence or a selector throws,
    /// reading stops and the caller gets the same exception, even if disposing of the sequence then fails too.
    /// </remarks>
    /// <typeparam name="T">The type of a record.</typeparam>
    /// <typeparam name="TX">The type of the horizontal positions.</typeparam>
    /// <typeparam name="TY">The type of the vertical positions.</typeparam>
    /// <param name="rows">The records.</param>
    /// <param name="x">Selects the horizontal position of a record.</param>
    /// <param name="y">Selects the vertical position of a record.</param>
    /// <exception cref="ArgumentNullException">An argument is null.</exception>
    public static Layer Line<T, TX, TY>(IEnumerable<T> rows, Func<T, TX> x, Func<T, TY> y)
        where TX : notnull
        where TY : notnull
    {
        return Pair(MarkKind.Line, rows, x, y);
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

    private static Layer Pair<T, TX, TY>(MarkKind kind, IEnumerable<T> rows, Func<T, TX> x, Func<T, TY> y)
        where TX : notnull
        where TY : notnull
    {
        ArgumentNullException.ThrowIfNull(rows);
        ArgumentNullException.ThrowIfNull(x);
        ArgumentNullException.ThrowIfNull(y);
        var horizontal = ImmutableArray.CreateBuilder<TX>();
        var vertical = ImmutableArray.CreateBuilder<TY>();
        var iterator = rows.GetEnumerator();
        var complete = false;
        try
        {
            while (iterator.MoveNext())
            {
                var row = iterator.Current;
                horizontal.Add(x(row));
                vertical.Add(y(row));
            }

            complete = true;
        }
        finally
        {
            try
            {
                iterator.Dispose();
            }
#pragma warning disable CA1031 // A caller's enumerator can throw any exception from Dispose.
            catch when (!complete)
#pragma warning restore CA1031
            {
                // Keep the exception that stopped the read.
            }
        }

        return Pair(kind, Column.Share(horizontal.DrainToImmutable()), Column.Share(vertical.DrainToImmutable()));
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
