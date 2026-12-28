// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Text;

namespace Axiotypic.Content;

/// <summary>What <see cref="TerminalSettings"/> asks the console. A test can answer without a terminal.</summary>
internal interface IConsole
{
    TextWriter Out { get; }

    bool IsOutputRedirected { get; }

    Encoding OutputEncoding { get; }

    /// <summary>The number of columns, or <see langword="null"/> if the console does not say.</summary>
    int? WindowWidth { get; }

    /// <summary>Asks the console to accept escape sequences, and says whether it does.</summary>
    bool TryUseEscapes();
}
