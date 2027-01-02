// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace StudyDesigner.WinUI;

/// <summary>What the button that copies the report needs.</summary>
/// <param name="Label">The text of the button.</param>
/// <param name="Report">Writes the report as Markdown and HTML. It is null if there are no results.</param>
internal sealed record CopyButtonProps(string Label, Func<(string Text, string Html)>? Report);
