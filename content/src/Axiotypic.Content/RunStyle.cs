// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Content;

/// <summary>How a <see cref="TextRun"/> looks.</summary>
public enum RunStyle
{
    /// <summary>Ordinary text.</summary>
    Plain,

    /// <summary>Important text, which is usually bold.</summary>
    Strong,

    /// <summary>Stressed text, which is usually italic.</summary>
    Emphasis,

    /// <summary>A name or a value from a program.</summary>
    Code,
}
