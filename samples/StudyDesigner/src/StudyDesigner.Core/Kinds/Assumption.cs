// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace StudyDesigner.Core.Kinds;

/// <summary>A row in the first table of a report.</summary>
/// <param name="Name">What the value says.</param>
/// <param name="Value">What a person entered, in words.</param>
public sealed record Assumption(string Name, string Value);
