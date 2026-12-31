// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Numerics;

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

    // The number that stands for the format in a file. A text has more bytes than one byte can say, so its width stops there.
    internal int Encode(int textWidth) => (Array.IndexOf(Names, Name) << 16)
        | ((Kind != SavKind.Text ? Width : Name == "A" ? Math.Min(textWidth, 255) : 2 * Math.Min(textWidth, 127)) << 8)
        | Decimals;

    // The bytes in a text with this format.
    internal int TextWidth => Name == "AHEX" ? Width / 2 : Width;

    // SPSS allows 40 characters for a number and 16 decimals.
    internal static SavFormat Parse(string text, string parameter)
    {
        int end = text.AsSpan().IndexOfAnyInRange('0', '9');
        if (end > 0 && Array.IndexOf(Names, text[..end].ToUpperInvariant()) is > 0 and var type)
        {
            int point = text.IndexOf('.', StringComparison.Ordinal);
            string decimals = point < 0 ? "0" : text[(point + 1)..];
            if (int.TryParse(text.AsSpan(end, (point < 0 ? text.Length : point) - end), NumberStyles.None, CultureInfo.InvariantCulture, out int width)
                && int.TryParse(decimals, NumberStyles.None, CultureInfo.InvariantCulture, out int places))
            {
                string name = Names[type]!;
                bool isText = name is "A" or "AHEX";
                if (isText ? places == 0 && width is > 0 and <= SavDictionary.MaxWidth && (name == "A" || width % 2 == 0)
                    : width is > 0 and <= 40 && places <= 16 && places < width)
                {
                    return new(name, KindOf(name), width, places);
                }
            }
        }

        throw new ArgumentException($"'{MessageText.Describe(text)}' is not a display format of SPSS, such as F8.2, A20 or DATE11.", parameter);
    }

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

        return new(name, KindOf(name), (packed >> 8) & 0xFF, packed & 0xFF);
    }

    private static SavKind KindOf(string name) => name switch
    {
        "A" or "AHEX" => SavKind.Text,

        // SPSS stores a month, a quarter or a week as a date. That is the first day, unless the format of a full date
        // was changed.
        "DATE" or "ADATE" or "EDATE" or "SDATE" or "JDATE" or "MOYR" or "QYR" or "WKYR" => SavKind.Date,
        "DATETIME" or "YMDHMS" => SavKind.DateTime,
        "TIME" or "DTIME" or "MTIME" => SavKind.Time,
        _ => SavKind.Number,
    };

    public override string ToString() => Decimals > 0 || Name == "F"
        ? string.Create(CultureInfo.InvariantCulture, $"{Name}{Width}.{Decimals}")
        : string.Create(CultureInfo.InvariantCulture, $"{Name}{Width}");
}
