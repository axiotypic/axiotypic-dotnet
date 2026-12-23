// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Widgets;

/// <summary>Labels for boxes of widgets.</summary>
public static class WidgetLabel
{
    /// <summary>Returns the label of a box.</summary>
    /// <param name="name">The name of the widget.</param>
    /// <param name="count">How many the box holds.</param>
    /// <returns>The label.</returns>
    public static string Format(string name, int count) => $"{name} x{count}";
}
