// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Text;

namespace Axiotypic.Values.Generators;

/// <summary>
/// A diagnostic captured in a pipeline step without holding a syntax tree, so that the incremental
/// pipeline can compare it by value. <see cref="ToDiagnostic"/> restores the source location.
/// </summary>
internal readonly record struct EquatableDiagnostic
{
    public EquatableDiagnostic(
        DiagnosticDescriptor descriptor,
        string filePath,
        TextSpan textSpan,
        LinePositionSpan lineSpan,
        string typeName,
        string? argument = null)
    {
        Descriptor = descriptor;
        FilePath = filePath;
        TextSpan = textSpan;
        LineSpan = lineSpan;
        TypeName = typeName;
        Argument = argument;
    }

    public DiagnosticDescriptor Descriptor { get; }
    public string FilePath { get; }
    public TextSpan TextSpan { get; }
    public LinePositionSpan LineSpan { get; }
    public string TypeName { get; }
    public string? Argument { get; }

    public static EquatableDiagnostic Create(
        DiagnosticDescriptor descriptor,
        Location location,
        string typeName,
        string? argument = null)
    {
        return new EquatableDiagnostic(
            descriptor,
            location.SourceTree?.FilePath ?? string.Empty,
            location.SourceSpan,
            location.GetLineSpan().Span,
            typeName,
            argument);
    }

    public Diagnostic ToDiagnostic(Compilation compilation)
    {
        object?[] arguments = Argument is null ? [TypeName] : [TypeName, Argument];

        foreach (var tree in compilation.SyntaxTrees)
        {
            if (tree.FilePath == FilePath && tree.Length >= TextSpan.End)
            {
                return Diagnostic.Create(Descriptor, Location.Create(tree, TextSpan), arguments);
            }
        }

        var location = string.IsNullOrEmpty(FilePath)
            ? Location.None
            : Location.Create(FilePath, TextSpan, LineSpan);
        return Diagnostic.Create(Descriptor, location, arguments);
    }
}
