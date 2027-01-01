// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace StudyDesigner.WinUI;

/// <summary>What the dialog with the code needs.</summary>
/// <param name="Code">The code, or null while the dialog is closed.</param>
/// <param name="Close">Closes it.</param>
internal sealed record CodeDialogProps(string? Code, Action Close);
