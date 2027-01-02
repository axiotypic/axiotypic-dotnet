// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Collections.Immutable;

namespace StudyDesigner.Core.Forms;

/// <summary>A small table of numbers. Another field can say how many rows it has.</summary>
/// <param name="Id">The name of the field in the form.</param>
/// <param name="Label">What the table is about.</param>
/// <param name="Columns">The names of the columns with numbers.</param>
/// <param name="Rows">The name of each row and a number for each column.</param>
/// <param name="Change">
/// Puts another number into a row and a column of the inputs. It gets the latest inputs, which can be newer than this form.
/// </param>
public sealed record TableField(
    string Id, string Label, ImmutableArray<string> Columns, ImmutableArray<(string Name, ImmutableArray<double> Values)> Rows,
    Func<StudyInputs, int, int, double, StudyInputs> Change) : FormField(Id, Label);
