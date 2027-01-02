// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using StudyDesigner.Core.Kinds;

namespace StudyDesigner.WinUI;

/// <summary>The power and assurance page.</summary>
/// <param name="Draft">The study. The window holds it, because the causal graph page can hand over one too.</param>
/// <param name="Update">Changes the study.</param>
internal sealed record PowerPageProps(StudyDraft Draft, Action<Func<StudyDraft, StudyDraft>> Update);
