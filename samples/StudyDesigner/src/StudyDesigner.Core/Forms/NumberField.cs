// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace StudyDesigner.Core.Forms;

/// <summary>A number.</summary>
/// <param name="Id">The name of the field in the form.</param>
/// <param name="Label">What to enter.</param>
/// <param name="Value">The number, or <see cref="double.NaN"/> if the field is empty.</param>
/// <param name="Change">Puts another number into the inputs. It gets the latest inputs, which can be newer than this form.</param>
public sealed record NumberField(string Id, string Label, double Value, Func<StudyInputs, double, StudyInputs> Change)
    : FormField(Id, Label)
{
    /// <summary>Whether only a whole number makes sense. The field can still hold any other number, and then it has a problem.</summary>
    public bool IsWhole { get; init; }

    /// <summary>The first and the last value of a slider next to the field, or null for no slider. The field accepts others too.</summary>
    public (int First, int Last)? Slider { get; init; }
}
