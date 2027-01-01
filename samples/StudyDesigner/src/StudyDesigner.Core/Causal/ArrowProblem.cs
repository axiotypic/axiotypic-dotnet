// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Collections.Immutable;

namespace StudyDesigner.Core.Causal;

/// <summary>Why a graph cannot have an arrow.</summary>
/// <param name="Title">The problem in a few words.</param>
/// <param name="Message">What it is about.</param>
/// <param name="Advice">What to do instead, or an empty text.</param>
/// <param name="Loop">The arrows of the loop that it would close, with the new one last. It is empty for another problem.</param>
public sealed record ArrowProblem(string Title, string Message, string Advice, ImmutableArray<(int From, int To)> Loop);
