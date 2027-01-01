// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using StudyDesigner.Core.Pages;

namespace StudyDesigner.WinUI;

/// <summary>What the results need.</summary>
/// <param name="Page">The results.</param>
/// <param name="Width">The space that they have.</param>
/// <param name="Simulate">Starts the simulation.</param>
/// <param name="Cancel">Stops it.</param>
internal sealed record ResultsPanelProps(StudyPage Page, double Width, Action Simulate, Action Cancel);
