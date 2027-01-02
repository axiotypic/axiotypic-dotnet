// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Collections.Immutable;

namespace StudyDesigner.Core.Forms;

/// <summary>One of several options.</summary>
/// <param name="Id">The name of the field in the form.</param>
/// <param name="Label">What the options are about.</param>
/// <param name="Options">The names of the options.</param>
/// <param name="Selected">The index of the chosen option.</param>
/// <param name="Change">Puts another index into the inputs. It gets the latest inputs, which can be newer than this form.</param>
public sealed record ChoiceField(
    string Id, string Label, ImmutableArray<string> Options, int Selected, Func<StudyInputs, int, StudyInputs> Change)
    : FormField(Id, Label)
{
    /// <summary>Whether a person sees every option at once. Otherwise the options are in a list that opens.</summary>
    public bool ShowsAllOptions { get; init; }
}
