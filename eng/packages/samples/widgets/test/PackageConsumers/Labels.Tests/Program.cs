// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using Axiotypic.Widgets;

using var source = typeof(Program).Assembly.GetManifestResourceStream("labels-v1.txt")
    ?? throw new InvalidOperationException("The program does not hold the labels.");
using var reader = new StreamReader(source);
List<string> rows = [];
while (reader.ReadLine() is { } line)
{
    rows.Add(line);
}

foreach (var row in rows)
{
    var fields = row.Split('|');
    if (WidgetLabel.Format(fields[0], int.Parse(fields[1], CultureInfo.InvariantCulture)) != fields[2])
    {
        throw new InvalidOperationException($"The label for {fields[0]} changed.");
    }
}

Console.WriteLine($"Labels checked: {rows.Count}");

#if CHECK_COUNT_TYPE
_ = WidgetLabel.Format("sprocket", "three");
#endif
