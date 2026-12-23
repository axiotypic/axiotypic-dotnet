// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Typography.Internal.Unicode;

/// <summary>
/// A part of a text in one script. It holds whole clusters.
/// </summary>
/// <param name="Source">Where the run is in the original text.</param>
/// <param name="Script">
/// The ISO 15924 code of the script, such as <c>Latn</c>. It is <c>Zyyy</c> for a run of characters that several scripts
/// share, such as digits alone, and <c>Zzzz</c> for characters with no script.
/// </param>
internal readonly record struct ScriptRun(SourceRange Source, string Script);
