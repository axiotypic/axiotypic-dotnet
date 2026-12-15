// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Collections.Immutable;
using Microsoft.CodeAnalysis;

namespace Axiotypic.Values.Generators.Tests;

internal sealed record SourceGenerationResult
{
    public required Compilation NewCompilation { get; init; }

    public ImmutableArray<Diagnostic> Diagnostics { get; init; }
}
