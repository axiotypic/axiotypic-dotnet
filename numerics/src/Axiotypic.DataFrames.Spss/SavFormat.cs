// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.DataFrames.Spss;

// What a cell holds, which decides the type of its column.
internal enum SavKind
{
    Number,
    Text,
    Date,
    DateTime,
    Time,
}

// The display format of a variable. The numbers of the types are in "Variable Record" in the PSPP developer manual:
// https://www.gnu.org/software/pspp/pspp-dev/html_node/Variable-Record.html
internal readonly record struct SavFormat(string Name, SavKind Kind, int Width, int Decimals)
{
    private static readonly string?[] Names =
    [
        null, "A", "AHEX", "COMMA", "DOLLAR", "F", "IB", "PIBHEX", "P", "PIB", "PK", "RB", "RBHEX", null, null, "Z", "N", "E",
        null, null, "DATE", "TIME", "DATETIME", "ADATE", "JDATE", "DTIME", "WKDAY", "MONTH", "MOYR", "QYR", "WKYR", "PCT",
        "DOT", "CCA", "CCB", "CCC", "CCD", "CCE", "EDATE", "SDATE", "MTIME", "YMDHMS",
    ];

    // One byte each for the type, the width and the decimals, after a byte that is not used. Some programs write a format
    // that is not valid.
    internal static SavFormat Decode(int packed, int textWidth)
    {
        int type = (packed >> 16) & 0xFF;
        string? name = type < Names.Length ? Names[type] : null;
        bool isText = name is "A" or "AHEX";
        if (name is null || isText != textWidth > 0)
        {
            return textWidth > 0 ? new("A", SavKind.Text, textWidth, 0) : new("F", SavKind.Number, 8, 2);
        }

        if (isText)
        {
            // A long text has more bytes than the format can say. AHEX shows each byte as two digits.
            return new(name, SavKind.Text, name == "A" ? textWidth : 2 * textWidth, 0);
        }

        var kind = name switch
        {
            // SPSS stores a month, a quarter or a week as a date. That is the first day, unless the format of a full date
            // was changed.
            "DATE" or "ADATE" or "EDATE" or "SDATE" or "JDATE" or "MOYR" or "QYR" or "WKYR" => SavKind.Date,
            "DATETIME" or "YMDHMS" => SavKind.DateTime,
            "TIME" or "DTIME" or "MTIME" => SavKind.Time,
            _ => SavKind.Number,
        };
        return new(name, kind, (packed >> 8) & 0xFF, packed & 0xFF);
    }

    public override string ToString() => Decimals > 0 || Name == "F"
        ? string.Create(CultureInfo.InvariantCulture, $"{Name}{Width}.{Decimals}")
        : string.Create(CultureInfo.InvariantCulture, $"{Name}{Width}");
}
