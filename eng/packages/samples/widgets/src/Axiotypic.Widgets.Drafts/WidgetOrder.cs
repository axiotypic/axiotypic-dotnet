// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Widgets.Drafts;

public static class WidgetOrder
{
    public static string Describe(string name, int count) => $"Order {WidgetLabel.Format(name, count)}";
}
