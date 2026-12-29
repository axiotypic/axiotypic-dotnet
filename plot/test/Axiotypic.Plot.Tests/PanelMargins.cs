// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Plot.Tests;

internal static class PanelMargins
{
    /// <summary>Starts and ends both axes at the data, for a test that places marks by hand.</summary>
    /// <remarks>An axis that is not set becomes a linear one, so this is not for a panel with category columns.</remarks>
    public static Panel WithoutMargins(this Panel panel)
    {
        return panel.WithX((panel.X ?? Axis.Linear()).WithMargin(0)).WithY((panel.Y ?? Axis.Linear()).WithMargin(0));
    }
}
