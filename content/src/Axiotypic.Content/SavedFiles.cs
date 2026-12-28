// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Content;

/// <summary>When a <see cref="ConsoleContentWriter"/> saves the figures that a terminal cannot show.</summary>
public enum SavedFiles
{
    /// <summary>
    /// If the text goes to a terminal, which is when <see cref="ConsoleContentWriter.Terminal"/> has a width or uses escape
    /// sequences. Redirected output has neither, so a pipeline leaves no files behind.
    /// </summary>
    AtTerminal,

    /// <summary>Also if the output is redirected or in memory.</summary>
    Always,

    /// <summary>Not at all.</summary>
    Never,
}
