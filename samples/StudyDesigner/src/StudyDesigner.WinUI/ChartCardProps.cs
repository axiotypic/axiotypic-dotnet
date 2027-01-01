// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using StudyDesigner.Core.Charts;

namespace StudyDesigner.WinUI;

/// <summary>What a card with a chart needs.</summary>
/// <param name="Chart">The chart.</param>
/// <param name="Palette">Its colors.</param>
internal sealed record ChartCardProps(StudyChart Chart, ChartPalette Palette);
