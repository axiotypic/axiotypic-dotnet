// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using StudyDesigner.Core.Kinds;

namespace StudyDesigner.WinUI;

/// <summary>What the form needs.</summary>
/// <param name="Draft">The study that it shows.</param>
/// <param name="Update">Changes the study.</param>
internal sealed record InputsPanelProps(StudyDraft Draft, Action<Func<StudyDraft, StudyDraft>> Update);
