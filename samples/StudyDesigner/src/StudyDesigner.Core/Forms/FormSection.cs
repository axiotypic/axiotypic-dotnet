// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Collections.Immutable;

namespace StudyDesigner.Core.Forms;

/// <summary>A part of a form with a heading. A form is a list of sections, and a user interface only has to draw them.</summary>
/// <param name="Title">The heading.</param>
/// <param name="Items">The fields and notes, in the order in which the Tab key visits them.</param>
public sealed record FormSection(string Title, ImmutableArray<FormItem> Items);
