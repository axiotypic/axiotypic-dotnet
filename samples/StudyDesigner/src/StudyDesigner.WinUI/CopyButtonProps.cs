// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using StudyDesigner.Core.Pages;

namespace StudyDesigner.WinUI;

/// <summary>What the button that copies the report needs.</summary>
/// <param name="Label">The text of the button.</param>
/// <param name="Page">The page to copy, or null if it has no results.</param>
internal sealed record CopyButtonProps(string Label, StudyPage? Page);
