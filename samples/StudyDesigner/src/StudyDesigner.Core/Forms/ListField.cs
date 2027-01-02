// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace StudyDesigner.Core.Forms;

/// <summary>Several numbers in one line of text, separated by commas.</summary>
/// <param name="Id">The name of the field in the form.</param>
/// <param name="Label">What to enter.</param>
/// <param name="Text">The text as a person entered it.</param>
/// <param name="Change">Puts another text into the inputs. It gets the latest inputs, which can be newer than this form.</param>
public sealed record ListField(string Id, string Label, string Text, Func<StudyInputs, string, StudyInputs> Change)
    : FormField(Id, Label);
