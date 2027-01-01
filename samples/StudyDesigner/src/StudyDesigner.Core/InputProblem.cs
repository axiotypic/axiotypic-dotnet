// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace StudyDesigner.Core;

/// <summary>Something that a person has to change before there can be results.</summary>
/// <param name="Field">The name of the property of <see cref="StudyInputs"/>.</param>
/// <param name="Message">What to enter instead.</param>
public sealed record InputProblem(string Field, string Message);
