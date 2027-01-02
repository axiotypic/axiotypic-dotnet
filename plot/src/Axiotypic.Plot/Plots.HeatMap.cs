// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;

namespace Axiotypic.Plot;

public static partial class Plots
{
    /// <inheritdoc cref="Mark.HeatMap{TX, TY, T}(TX[], TY[], T[])"/>
    public static Panel HeatMap<TX, TY, T>(TX[] x, TY[] y, T[] values)
        where TX : notnull
        where TY : notnull
        where T : notnull
    {
        return Panel.Create(Mark.HeatMap(x, y, values));
    }

    /// <inheritdoc cref="Mark.HeatMap{TX, TY, T}(Column{TX}, Column{TY}, Column{T})"/>
    public static Panel HeatMap<TX, TY, T>(Column<TX> x, Column<TY> y, Column<T> values)
        where TX : notnull
        where TY : notnull
        where T : notnull
    {
        return Panel.Create(Mark.HeatMap(x, y, values));
    }

    /// <inheritdoc cref="Mark.HeatMap{TX, TY, T}(TX[], TY[], in ReadOnlyTensorSpan{T})"/>
    public static Panel HeatMap<TX, TY, T>(TX[] x, TY[] y, in ReadOnlyTensorSpan<T> values)
        where TX : notnull
        where TY : notnull
        where T : notnull
    {
        return Panel.Create(Mark.HeatMap(x, y, values));
    }
}
