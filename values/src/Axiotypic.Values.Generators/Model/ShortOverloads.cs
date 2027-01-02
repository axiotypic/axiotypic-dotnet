// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Values.Generators.Model;

/// <summary>
/// The overloads without a format or provider. A struct that declares one of these signatures keeps its own.
/// </summary>
[Flags]
internal enum ShortOverloads
{
    None = 0,

    /// <summary><c>Parse(string)</c></summary>
    ParseString = 1,

    /// <summary><c>Parse(ReadOnlySpan&lt;char&gt;)</c></summary>
    ParseSpan = 1 << 1,

    /// <summary><c>TryParse(string, out TSelf)</c></summary>
    TryParseString = 1 << 2,

    /// <summary><c>TryParse(ReadOnlySpan&lt;char&gt;, out TSelf)</c></summary>
    TryParseSpan = 1 << 3,

    /// <summary><c>TryFormat(Span&lt;char&gt;, out int)</c></summary>
    TryFormat = 1 << 4,
}
