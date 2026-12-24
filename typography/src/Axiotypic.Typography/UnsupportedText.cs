// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Typography;

/// <summary>What to do with text that the library cannot set or the font lacks.</summary>
public enum UnsupportedText
{
    /// <summary>Report the text and set nothing.</summary>
    Reject,

    /// <summary>Show a replacement glyph and report the text.</summary>
    Replace,
}
