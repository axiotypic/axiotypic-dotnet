// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Values;

namespace Axiotypic.Language.Annotations;

internal static class AsciiTag
{
    // The generated parser checks the length before it allocates the ASCII bytes.
    public static T Create<T>(string value)
        where T : struct, IValue<T, AsciiString>
    {
        ArgumentNullException.ThrowIfNull(value);

        if (T.TryParse(value.AsSpan(), CultureInfo.InvariantCulture, out var tag))
        {
            return tag;
        }

        // Constructors distinguish non-ASCII text from an unrecognized ASCII tag.
        if (!System.Text.Ascii.IsValid(value))
        {
            throw new FormatException("Invalid ASCII tag.");
        }

        throw new ArgumentOutOfRangeException(nameof(value), $"Invalid {typeof(T).Name} value.");
    }
}
