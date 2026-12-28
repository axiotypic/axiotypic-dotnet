// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Plot;

public static partial class Plots
{
    /// <inheritdoc cref="Mark.Area{TX, TY}(TX[], TY[], TY)"/>
    public static Panel Area<TX, TY>(TX[] x, TY[] y, TY baseline)
        where TX : notnull
        where TY : notnull
    {
        return Panel.Create(Mark.Area(x, y, baseline));
    }

    /// <inheritdoc cref="Mark.Area{TX, TY}(Column{TX}, Column{TY}, TY)"/>
    public static Panel Area<TX, TY>(Column<TX> x, Column<TY> y, TY baseline)
        where TX : notnull
        where TY : notnull
    {
        return Panel.Create(Mark.Area(x, y, baseline));
    }
}
