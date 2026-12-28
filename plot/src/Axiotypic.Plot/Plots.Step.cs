// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Plot;

public static partial class Plots
{
    /// <inheritdoc cref="Mark.Step{TX, TY}(TX[], TY[], StepPosition)"/>
    public static Panel Step<TX, TY>(TX[] x, TY[] y, StepPosition position)
        where TX : notnull
        where TY : notnull
    {
        return Panel.Create(Mark.Step(x, y, position));
    }

    /// <inheritdoc cref="Mark.Step{TX, TY}(Column{TX}, Column{TY}, StepPosition)"/>
    public static Panel Step<TX, TY>(Column<TX> x, Column<TY> y, StepPosition position)
        where TX : notnull
        where TY : notnull
    {
        return Panel.Create(Mark.Step(x, y, position));
    }
}
