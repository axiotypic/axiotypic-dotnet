// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Collections.Immutable;

namespace StudyDesigner.Core.Causal;

/// <summary>Why a choice of variables makes an analysis biased.</summary>
/// <param name="Kind">What is wrong.</param>
/// <param name="Variable">The variable that it is about.</param>
/// <param name="Sources">
/// What the variable follows from, for <see cref="ChoiceFaultKind.Result"/>, <see cref="ChoiceFaultKind.Collider"/> and
/// <see cref="ChoiceFaultKind.MediatorResult"/>.
/// </param>
/// <param name="Arrows">The arrows that show it.</param>
/// <param name="Fix">
/// A variable to stop adjusting for, or to start with if the analysis does not adjust for it. It is null if no such change helps.
/// </param>
public sealed record ChoiceFault(ChoiceFaultKind Kind, int Variable, ImmutableArray<int> Sources,
    ImmutableArray<(int From, int To)> Arrows, int? Fix);
