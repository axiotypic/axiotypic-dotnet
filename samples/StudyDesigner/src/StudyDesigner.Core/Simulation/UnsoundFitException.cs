// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace StudyDesigner.Core.Simulation;

/// <summary>Says that the sampler ran but its draws did not pass the checks, so the study has no answer.</summary>
public sealed class UnsoundFitException() : Exception("The fit did not pass its checks.");
