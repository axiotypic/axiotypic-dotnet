// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Content;

/// <summary>What a <see cref="CalloutBlock"/> tells the reader.</summary>
public enum CalloutKind
{
    /// <summary>Something that helps to read the result.</summary>
    Note,

    /// <summary>Something that can make the result wrong or easy to misread.</summary>
    Warning,
}
