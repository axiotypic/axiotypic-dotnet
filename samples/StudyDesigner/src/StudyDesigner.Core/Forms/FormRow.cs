// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Collections.Immutable;

namespace StudyDesigner.Core.Forms;

/// <summary>Fields next to each other.</summary>
/// <param name="Fields">The fields, from left to right.</param>
public sealed record FormRow(ImmutableArray<FormField> Fields) : FormItem;
