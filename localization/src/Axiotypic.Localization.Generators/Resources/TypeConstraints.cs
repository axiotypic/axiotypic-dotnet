// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Collections.Frozen;

namespace Axiotypic.Localization.Generators.Resources;

internal static class TypeConstraints
{
    private const string SystemNamespace = "global::System";

    public static readonly FrozenDictionary<string, string> Lookup =
        new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
            {
                // C# Keywords
                { "object", "object" },

                { "string", "string" },
                { "bool", "bool" },
                { "byte", "byte" },
                { "sbyte", "sbyte" },
                { "short", "short" },
                { "ushort", "ushort" },
                { "int", "int" },
                { "uint", "uint" },
                { "long", "long" },
                { "ulong", "ulong" },
                { "float", "float" },
                { "double", "double" },
                { "decimal", "decimal" },
                { "char", "char" },

                // Common .NET Types
                { "Guid", $"{SystemNamespace}.Guid" },
                { "Uri", $"{SystemNamespace}.Uri" },

                { "DateTime", $"{SystemNamespace}.DateTime" },
                { "DateTimeOffset", $"{SystemNamespace}.DateTimeOffset" },
                { "DateOnly", $"{SystemNamespace}.DateOnly" },
                { "TimeOnly", $"{SystemNamespace}.TimeOnly" },
                { "TimeSpan", $"{SystemNamespace}.TimeSpan" },

                { "ReadOnlySpan<char>", $"{SystemNamespace}.ReadOnlySpan<char>" },
            }
            .ToFrozenDictionary(StringComparer.OrdinalIgnoreCase);
}
