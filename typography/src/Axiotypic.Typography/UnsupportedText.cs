// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Typography;

/// <summary>What to do with text that the library cannot set or the fonts lack.</summary>
public enum UnsupportedText
{
    /// <summary>Report the text and set nothing.</summary>
    Reject,

    /// <summary>
    /// Show the glyph of <see cref="TextStyle.Face"/> for a missing character, usually an empty box, and report the text.
    /// A few fonts leave this glyph blank. If a character is present but not in the form that its variation selector asks
    /// for, show its ordinary form.
    /// </summary>
    Replace,
}
