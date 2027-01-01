// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using StudyDesigner.Core.Charts;

namespace StudyDesigner.WinUI;

/// <summary>What decides the pixels of a chart.</summary>
/// <param name="Chart">The chart.</param>
/// <param name="Palette">Its colors.</param>
/// <param name="Width">Its width.</param>
/// <param name="Scale">The number of pixels for each unit of width.</param>
internal sealed record ChartRequest(StudyChart Chart, ChartPalette Palette, double Width, double Scale);
