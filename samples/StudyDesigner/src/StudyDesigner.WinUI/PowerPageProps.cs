// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using StudyDesigner.Core;

namespace StudyDesigner.WinUI;

/// <summary>The power and assurance page.</summary>
/// <param name="Inputs">The inputs. The window holds them, because the causal graph page can set them too.</param>
/// <param name="Update">Changes the inputs.</param>
internal sealed record PowerPageProps(StudyInputs Inputs, Action<Func<StudyInputs, StudyInputs>> Update);
