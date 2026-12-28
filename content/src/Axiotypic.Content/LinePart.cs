// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Content;

/// <summary>Part of the text that a caller gives to a writer. Only the caller's own text can start a new line.</summary>
internal readonly record struct LinePart(RichText Text, bool IsLiteral);
