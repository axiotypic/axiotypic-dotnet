// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.IO.Compression;
using System.Xml;
using System.Xml.Linq;

namespace Axiotypic.Sql;

/// <summary>Reads the same DACPAC parts for deployment and for model comparison.</summary>
internal static class DacpacParts
{
    // Bound the expanded part before building an XML tree or a script string.
    internal const int MaximumSize = 256 * 1024 * 1024;

    public static bool Flag(string? value, string name, bool defaultValue = false) => value switch
    {
        null => defaultValue,
        "True" or "true" or "1" => true,
        "False" or "false" or "0" => false,
        _ => throw new InvalidDataException($"The {name} flag must be true or false."),
    };

    public static XDocument ReadXml(ZipArchive archive, string name)
    {
        using var stream = Open(archive, name) ?? throw new InvalidDataException($"The DACPAC has no {name}.");
        try
        {
            using var reader = XmlReader.Create(stream, new XmlReaderSettings
            {
                DtdProcessing = DtdProcessing.Prohibit,
                MaxCharactersInDocument = MaximumSize,
            });
            return XDocument.Load(reader);
        }
        catch (XmlException exception)
        {
            throw new InvalidDataException($"The DACPAC's {name} is not valid XML: {exception.Message}", exception);
        }
    }

    public static Stream? Open(ZipArchive archive, string name)
    {
        // ZIP permits duplicate names. Two readers could then use different models or deployment scripts.
        ZipArchiveEntry? found = null;
        foreach (var entry in archive.Entries)
        {
            if (entry.FullName.Equals(name, StringComparison.OrdinalIgnoreCase))
            {
                if (found is not null || entry.FullName != name)
                {
                    throw new InvalidDataException($"The DACPAC must have at most one {name}, with that exact spelling.");
                }

                found = entry;
            }
        }

        return found?.Length > MaximumSize
            ? throw new InvalidDataException($"The DACPAC's {name} exceeds the limit of {MaximumSize} bytes.")
            : found?.Open();
    }
}
