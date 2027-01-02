// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace StudyDesigner.Core.Kinds;

/// <summary>The words for the size of a study.</summary>
/// <param name="Name">The name of the size, for an axis or a field: "People per group".</param>
/// <param name="Unit">The words that follow a size: "per group".</param>
/// <param name="Verb">The verb after the unit: 64 per group "is" enough, but 64 people "are".</param>
public sealed record SizeWords(string Name, string Unit, string Verb)
{
    /// <summary>The size is the number of people in each of several groups.</summary>
    public static SizeWords PerGroup { get; } = new("People per group", "per group", "is");

    /// <summary>The size is the number of people in the study.</summary>
    public static SizeWords People { get; } = new("People", "people", "are");

    /// <summary>A size with its unit: "64 per group" or "64 people".</summary>
    /// <param name="size">The size.</param>
    public string Describe(int size) => $"{StudyText.Count(size)} {Unit}";
}
