// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace StudyDesigner.Core.Causal;

/// <summary>A change to the study that makes the question answerable.</summary>
/// <param name="Title">The change.</param>
/// <param name="Message">What to adjust for after it.</param>
/// <param name="Power">The power of the planned study after it.</param>
/// <param name="People">The number of people for the target power after it.</param>
/// <param name="Suggestion">Makes the change.</param>
public sealed record RemedyRow(string Title, string Message, string Power, string People, Suggestion Suggestion);
