// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace StudyDesigner.Core.Causal;

/// <summary>A row of the table that compares the choices.</summary>
/// <param name="Name">The variables to adjust for.</param>
/// <param name="IsCurrent">Whether it is the choice that the inputs make.</param>
/// <param name="Finds">What the analysis finds.</param>
/// <param name="Power">The power of the planned study, or an empty text if the choice is not valid.</param>
/// <param name="People">The number of people for the target power, or an empty text if the choice is not valid.</param>
/// <param name="Reason">Why the choice is not valid, or null if it is.</param>
/// <param name="IsKey">Whether the short table shows it.</param>
public sealed record ChoiceRow(
    string Name, bool IsCurrent, string Finds, string Power, string People, string? Reason, bool IsKey);
