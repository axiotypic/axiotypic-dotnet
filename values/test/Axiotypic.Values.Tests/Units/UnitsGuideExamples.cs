// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

#pragma warning disable IDE0005 // The project imports these for every file, but the examples must name them.
using System;
using System.Globalization;
using System.Linq;
#pragma warning restore IDE0005
using Axiotypic.Values;
using Axiotypic.Values.Units;

namespace Axiotypic.Guides;

/// <summary>
/// The C# examples of <c>values/Units-and-missing-values.md</c>, in its order. <see cref="UnitsGuideTests"/> fails if an
/// example there is not here, word for word, or if its output differs.
/// </summary>
/// <param name="output">Gets what an example writes to the console.</param>
internal sealed class UnitsGuideExamples(TextWriter output)
{
    // An example that writes to the console writes here instead, so no test depends on the console that runs it.
    private TextWriter Console { get; } = output;

    public void AverageVolumes()
    {
        Volume[] volumes = [Volume.FromLiters(1), Volume.FromMilliliters(1000)];

        Console.WriteLine(volumes[0] == volumes[1]); // True
        Console.WriteLine(volumes.Average(v => v.Amount)); // 500.5, which has no meaning
        Console.WriteLine(volumes.Average(v => v.GetValueIn(UnitOfVolume.Liter))); // 1, in liters
    }

    public void ReadMissingVolumes()
    {
        Volume?[] volumes = [Read("1 L"), Read("1000 mL"), Read("")];
        double?[] liters = [.. volumes.Select(v => v?.GetValueIn(UnitOfVolume.Liter))];

        Console.WriteLine($"{liters.Count(v => v is not null)} of {liters.Length} observed"); // 2 of 3 observed
        Console.WriteLine(liters.Average()); // 1, the mean of the two observed volumes
        Console.WriteLine(liters.Contains(null) ? null : liters.Average()); // An empty line, because one is missing
        Console.WriteLine(liters.Average(v => v ?? 0)); // 0.666..., which reads the missing volume as zero

        static Volume? Read(string cell) =>
            string.IsNullOrWhiteSpace(cell) ? null : Volume.Parse(cell, CultureInfo.InvariantCulture);
    }

    public void LeaveOutUnsetVolumes()
    {
        Volume[] loaded = [Volume.FromLiters(1), default, Volume.FromLiters(0)];
        Volume?[] volumes = [.. loaded.Select(v => v.Units is null ? (Volume?)null : v)];

        Console.WriteLine(volumes.Average(v => v?.GetValueIn(UnitOfVolume.Liter))); // 0.5, the mean of 1 and 0
    }

    public void OrderVolumes()
    {
        Volume[] volumes = [Volume.FromLiters(1), Volume.FromMilliliters(250)];

        Console.WriteLine(volumes[1] < volumes[0]); // True
        Console.WriteLine(string.Join(", ", volumes.Order())); // 250 mL, 1 L
    }

    public void CompareLengths()
    {
        Console.WriteLine(Length.FromMeters(1.001) == Length.FromMillimeters(1001)); // False, because of rounding

        var meters = new DecimalQuantity(1.001m, KnownUnits.Meter);
        var millimeters = new DecimalQuantity(1001m, KnownUnits.Millimeter);

        Console.WriteLine(meters == millimeters); // False, because the units differ
        Console.WriteLine(UnitConverter.ConvertExact(meters, KnownUnits.Millimeter) == millimeters); // True
    }

    public void ConvertDecimals()
    {
        var dose = new DecimalQuantity(250m, KnownUnits.Gram);
        Console.WriteLine(UnitConverter.ConvertExact(dose, KnownUnits.Kilogram).Amount); // 0.25

        var visit = new DecimalQuantity(20m, KnownUnits.Minute);
        if (!UnitConverter.TryConvertExact(visit, KnownUnits.Hour, out _, out var repeating))
        {
            Console.WriteLine(repeating); // Inexact
        }

        var hours = UnitConverter.ConvertRounded(visit, KnownUnits.Hour, 2, MidpointRounding.ToEven);
        Console.WriteLine(hours.Amount); // 0.33

        if (!UnitConverter.TryConvertExact(dose, KnownUnits.Meter, out _, out var mismatch))
        {
            Console.WriteLine(mismatch); // WrongKind
        }
    }

    public void ReadDates()
    {
        string[] cells = ["2024-05-17", "2024", ""];
        YearDate[] dates = [.. cells.Select(cell => YearDate.Parse(cell, CultureInfo.InvariantCulture))];

        Console.WriteLine(dates.Count(date => !date.IsEmpty)); // 2 rows with a year
        Console.WriteLine(dates.Count(date => date.FullDate is not null)); // 1 row with a day
        Console.WriteLine(dates[1].ToDateOnly() == new DateOnly(2024, 1, 1)); // True, but nobody recorded that day
    }
}
