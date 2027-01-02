// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace StudyDesigner.Core;

/// <summary>An input that a person has to change before there can be results.</summary>
/// <param name="Field">The name of the input.</param>
/// <param name="Message">What to enter.</param>
public sealed record InputProblem(string Field, string Message)
{
    /// <summary>
    /// What to start with, or null. An input that everybody starts without is not a mistake while it is empty, so a form does not
    /// mark it.
    /// </summary>
    public string? Start { get; init; }
}
