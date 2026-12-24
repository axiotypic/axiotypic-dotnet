// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Collections.Immutable;
using System.Numerics;
using Axiotypic.Numerics;

namespace Axiotypic.Plot;

/// <summary>Makes a panel with one layer in a single call.</summary>
/// <remarks>
/// <c>Plot.Points(x, y)</c> gives the same panel as <c>Panel.Create(Mark.Points(x, y))</c>. A method that does not
/// take columns first copies its values into them.
/// </remarks>
public static class Plot
{
    /// <summary>Draws a point for each pair of values.</summary>
    /// <typeparam name="TX">The type of the horizontal positions.</typeparam>
    /// <typeparam name="TY">The type of the vertical positions.</typeparam>
    /// <exception cref="ArgumentNullException">An array is null.</exception>
    /// <exception cref="ArgumentException">The arrays have different lengths.</exception>
    public static Panel Points<TX, TY>(TX[] x, TY[] y)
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
    public static Panel Points<TX, TY>(Column<TX> x, Column<TY> y)
        where TX : notnull
        where TY : notnull
    {
        return Panel.Create(Mark.Points(x, y));
    }

    /// <summary>Draws a point for each pair of coordinates.</summary>
    /// <typeparam name="T">The type of both coordinates.</typeparam>
    /// <exception cref="ArgumentNullException"><paramref name="points"/> is null.</exception>
    public static Panel Points<T>(DataPoint<T>[] points)
        where T : struct, INumber<T>
    {
        ArgumentNullException.ThrowIfNull(points);
        return Points(points, point => point.X, point => point.Y);
    }

    /// <summary>Draws a point for each record. Reads the records once, in order.</summary>
    /// <typeparam name="T">The type of a record.</typeparam>
    /// <typeparam name="TX">The type of the horizontal positions.</typeparam>
    /// <typeparam name="TY">The type of the vertical positions.</typeparam>
    /// <param name="rows">The records.</param>
    /// <param name="x">Selects the horizontal position of a record.</param>
    /// <param name="y">Selects the vertical position of a record.</param>
    /// <exception cref="ArgumentNullException">An argument is null.</exception>
    public static Panel Points<T, TX, TY>(IEnumerable<T> rows, Func<T, TX> x, Func<T, TY> y)
        where TX : notnull
        where TY : notnull
    {
        ArgumentNullException.ThrowIfNull(rows);
        ArgumentNullException.ThrowIfNull(x);
        ArgumentNullException.ThrowIfNull(y);
        var horizontal = ImmutableArray.CreateBuilder<TX>();
        var vertical = ImmutableArray.CreateBuilder<TY>();
        foreach (var row in rows)
        {
            horizontal.Add(x(row));
            vertical.Add(y(row));
        }

        return Points(Column.Share(horizontal.DrainToImmutable()), Column.Share(vertical.DrainToImmutable()));
    }

    /// <summary>Joins the pairs of values with a line, in order.</summary>
    /// <typeparam name="TX">The type of the horizontal positions.</typeparam>
    /// <typeparam name="TY">The type of the vertical positions.</typeparam>
    /// <exception cref="ArgumentNullException">An array is null.</exception>
    /// <exception cref="ArgumentException">The arrays have different lengths.</exception>
    public static Panel Line<TX, TY>(TX[] x, TY[] y)
        where TX : notnull
        where TY : notnull
    {
        ArgumentNullException.ThrowIfNull(x);
        ArgumentNullException.ThrowIfNull(y);
        return Panel.Create(Mark.Line(Column.Copy(x), Column.Copy(y)));
    }

    /// <summary>Joins the pairs of values with a line, in order. Keeps the names and categories of the series.</summary>
    /// <typeparam name="TX">The type of the horizontal positions.</typeparam>
    /// <typeparam name="TY">The type of the vertical positions.</typeparam>
    /// <exception cref="ArgumentNullException">A series is null.</exception>
    /// <exception cref="ArgumentException">
    /// The series have different lengths, or <see cref="Column.FromSeries{T}"/> rejects one.
    /// </exception>
    public static Panel Line<TX, TY>(IReadOnlySeries<TX> x, IReadOnlySeries<TY> y)
        where TX : IEquatable<TX>
        where TY : IEquatable<TY>
    {
        ArgumentNullException.ThrowIfNull(x);
        ArgumentNullException.ThrowIfNull(y);
        return Panel.Create(Mark.Line(Column.FromSeries(x), Column.FromSeries(y)));
    }

    /// <summary>Draws a bar for each category, from zero to its height. Copies both arrays.</summary>
    /// <typeparam name="TX">The type of the categories.</typeparam>
    /// <typeparam name="TY">The type of the heights.</typeparam>
    /// <exception cref="ArgumentNullException">An array is null.</exception>
    /// <exception cref="ArgumentException">The arrays have different lengths.</exception>
    public static Panel Bars<TX, TY>(TX[] categories, TY[] heights)
        where TX : notnull
        where TY : notnull
    {
        ArgumentNullException.ThrowIfNull(categories);
        ArgumentNullException.ThrowIfNull(heights);
        return Bars(Column.Copy(categories), Column.Copy(heights));
    }

    /// <summary>Draws a bar for each category, from zero to its height. See <see cref="Mark.Bars"/>.</summary>
    /// <typeparam name="TX">The type of the categories.</typeparam>
    /// <typeparam name="TY">The type of the heights.</typeparam>
    /// <exception cref="ArgumentNullException">A column is null.</exception>
    /// <exception cref="ArgumentException">The columns have different lengths.</exception>
    public static Panel Bars<TX, TY>(Column<TX> categories, Column<TY> heights)
        where TX : notnull
        where TY : notnull
    {
        return Panel.Create(Mark.Bars(categories, heights));
    }

    /// <summary>
    /// Draws a bar for each category of a series, as high as the number of rows that have it. See <see cref="Mark.Counts"/>.
    /// </summary>
    /// <typeparam name="T">The type of the categories.</typeparam>
    /// <exception cref="ArgumentNullException"><paramref name="values"/> is null.</exception>
    /// <exception cref="ArgumentException"><see cref="Column.FromSeries{T}"/> rejects the series.</exception>
    public static Panel Counts<T>(IReadOnlySeries<T> values)
        where T : IEquatable<T>
    {
        ArgumentNullException.ThrowIfNull(values);
        return Panel.Create(Mark.Counts(Column.FromSeries(values)));
    }
}
