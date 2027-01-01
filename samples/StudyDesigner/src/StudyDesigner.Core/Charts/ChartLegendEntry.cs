// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace StudyDesigner.Core.Charts;

/// <summary>One line of a legend. The app draws it as text above the chart.</summary>
/// <param name="Label">What the color shows.</param>
/// <param name="Color">The color.</param>
public sealed record ChartLegendEntry(string Label, ChartColor Color);
