// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System;
using System.Globalization;
using System.IO;
using Axiotypic.Widgets;

var rows = File.ReadAllLines(Path.Combine(AppContext.BaseDirectory, "labels-v1.txt"));
foreach (var row in rows)
{
    var fields = row.Split('|');
    if (WidgetLabel.Format(fields[0], int.Parse(fields[1], CultureInfo.InvariantCulture)) != fields[2])
    {
        throw new InvalidOperationException($"The label for {fields[0]} changed.");
    }
}

Console.WriteLine($"Labels checked: {rows.Length}");

#if CHECK_COUNT_TYPE
_ = WidgetLabel.Format("sprocket", "three");
#endif
