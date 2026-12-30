// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System;
using System.IO;
using Axiotypic;
using Axiotypic.DataFrames;
using Axiotypic.DataFrames.Arrow;
using Axiotypic.Numerics;

NaInt<long>[] ids = [42, NaInt<long>.Na, -1];
NaValue<DateOnly>[] visits = [new DateOnly(2024, 2, 29), default, new DateOnly(1960, 1, 1)];
NaValue<string>[] grades = ["low", default, "high"];
ReadOnlyDataFrame frame = [
    new ReadOnlySeries<NaInt<long>>(ids, "id"),
    new ReadOnlySeries<NaValue<DateOnly>>(visits, "visit"),
    new ReadOnlySeries<NaValue<string>>(grades, "grade",
        ReadOnlyCategorySet.CreateOrdered<NaValue<string>>("low", "medium", "high"),
        [new("low", "Below target")])
];

using var file = new MemoryStream();
ArrowFrame.WriteFile(frame, file);
file.Position = 0;
var copy = ArrowFrame.ReadFile(file);
var grade = (ReadOnlySeries<NaValue<string>>)copy["grade"]!;
if (!copy.Column<NaInt<long>>("id").AsReadOnlySpan().SequenceEqual(ids)
    || !copy.Column<NaValue<DateOnly>>("visit").AsReadOnlySpan().SequenceEqual(visits)
    || !grade.AsReadOnlySpan().SequenceEqual(grades)
    || !grade.IsOrdinal || !grade.Categories[1].Equals("medium")
    || grade.ValueLabels["low"] != "Below target")
{
    throw new InvalidOperationException("The Arrow round trip changed the frame.");
}

if (args.Length == 1)
{
    File.WriteAllBytes(args[0], file.ToArray());
}

Console.WriteLine($"{copy.RowCount} rows, {grade.Categories.Count} levels, {grade.ValueLabels["low"]}");
