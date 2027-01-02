// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace StudyDesigner.Core.Forms;

/// <summary>Something that is so or not.</summary>
/// <param name="Id">The name of the field in the form.</param>
/// <param name="Label">What is so if the switch is on.</param>
/// <param name="IsOn">Whether it is on.</param>
/// <param name="Change">Sets it in the inputs. It gets the latest inputs, which can be newer than this form.</param>
public sealed record SwitchField(string Id, string Label, bool IsOn, Func<StudyInputs, bool, StudyInputs> Change)
    : FormField(Id, Label);
