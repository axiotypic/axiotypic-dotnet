// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics;
using Axiotypic.DataFrames;

namespace Axiotypic.Plot;

/// <summary>Makes a panel in a single call.</summary>
/// <remarks>
/// <c>Plots.Points(x, y)</c> gives the same panel as <c>Panel.Create(Mark.Points(x, y))</c>. A method that does not
/// take columns first copies its values into them.
/// </remarks>
public static partial class Plots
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

    /// <summary>Draws a point for each pair of values in two series. Keeps the names and categories of the series.</summary>
    /// <typeparam name="TX">The type of the horizontal positions.</typeparam>
    /// <typeparam name="TY">The type of the vertical positions.</typeparam>
    /// <exception cref="ArgumentNullException">A series is null.</exception>
    /// <exception cref="ArgumentException">
    /// The series have different lengths, or <see cref="Column.FromSeries{T}"/> rejects one.
    /// </exception>
    public static Panel Points<TX, TY>(IReadOnlySeries<TX> x, IReadOnlySeries<TY> y)
        where TX : IEquatable<TX>
        where TY : IEquatable<TY>
    {
        ArgumentNullException.ThrowIfNull(x);
        ArgumentNullException.ThrowIfNull(y);
        return Points(Column.CopySeries(x, x.Name, nameof(x)), Column.CopySeries(y, y.Name, nameof(y)));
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
    public static Panel Points<T, TX, TY>(IEnumerable<T> rows, Func<T, TX> x, Func<T, TY> y)
        where TX : notnull
        where TY : notnull
    {
        return Panel.Create(Mark.Points(rows, x, y));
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
        return Line(Column.Copy(x), Column.Copy(y));
    }

    /// <summary>Joins the rows of two columns with a line, in order.</summary>
    /// <typeparam name="TX">The type of the horizontal positions.</typeparam>
    /// <typeparam name="TY">The type of the vertical positions.</typeparam>
    /// <exception cref="ArgumentNullException">A column is null.</exception>
    /// <exception cref="ArgumentException">The columns have different lengths.</exception>
    public static Panel Line<TX, TY>(Column<TX> x, Column<TY> y)
        where TX : notnull
        where TY : notnull
    {
        return Panel.Create(Mark.Line(x, y));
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
        return Line(Column.CopySeries(x, x.Name, nameof(x)), Column.CopySeries(y, y.Name, nameof(y)));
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
    public static Panel Line<T, TX, TY>(IEnumerable<T> rows, Func<T, TX> x, Func<T, TY> y)
        where TX : notnull
        where TY : notnull
    {
        return Panel.Create(Mark.Line(rows, x, y));
    }
}
