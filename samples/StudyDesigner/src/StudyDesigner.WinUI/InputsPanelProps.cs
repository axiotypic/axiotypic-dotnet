// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using StudyDesigner.Core;

namespace StudyDesigner.WinUI;

/// <summary>What the form needs.</summary>
/// <param name="Inputs">The inputs that it shows.</param>
/// <param name="Update">Changes them.</param>
internal sealed record InputsPanelProps(StudyInputs Inputs, Action<Func<StudyInputs, StudyInputs>> Update);
