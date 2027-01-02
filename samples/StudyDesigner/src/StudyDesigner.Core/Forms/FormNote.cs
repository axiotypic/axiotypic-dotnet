// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace StudyDesigner.Core.Forms;

/// <summary>Quiet text that explains the fields around it.</summary>
/// <param name="Text">The text.</param>
public sealed record FormNote(string Text) : FormItem;
