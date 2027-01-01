// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using StudyDesigner.Core.Charts;

namespace StudyDesigner.Core.Pages;

/// <summary>One important number.</summary>
/// <param name="Label">What the number is.</param>
/// <param name="Value">The number.</param>
/// <param name="Caption">When it holds.</param>
/// <param name="Color">The color that stands for it in the charts, or null if it is in none.</param>
public sealed record ResultTile(string Label, string Value, string Caption, ChartColor? Color = null);
