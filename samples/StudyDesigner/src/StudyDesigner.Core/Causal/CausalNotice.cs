// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace StudyDesigner.Core.Causal;

/// <summary>The message above the results.</summary>
/// <param name="Level">How serious it is.</param>
/// <param name="Title">The message in a few words.</param>
/// <param name="Message">The rest of it.</param>
/// <param name="Suggestion">What a person can do about it, or null.</param>
public sealed record CausalNotice(NoticeLevel Level, string Title, string Message, Suggestion? Suggestion = null);
