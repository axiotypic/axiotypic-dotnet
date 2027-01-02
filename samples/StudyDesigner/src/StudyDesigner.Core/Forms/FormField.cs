// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace StudyDesigner.Core.Forms;

/// <summary>Something that a person can enter.</summary>
/// <param name="Id">A name that is unique in the form and stays the same while its value changes.</param>
/// <param name="Label">What to enter.</param>
public abstract record FormField(string Id, string Label) : FormItem
{
    /// <summary>What is wrong with the value, or null.</summary>
    public string? Problem { get; init; }

    /// <summary>Whether a person can change the value.</summary>
    public bool IsEnabled { get; init; } = true;
}
