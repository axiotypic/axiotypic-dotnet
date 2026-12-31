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
        int treeOrdinal,
        TextSpan textSpan,
        LinePositionSpan lineSpan,
        string typeName,
        string? argument = null)
    {
        Descriptor = descriptor;
        FilePath = filePath;
        TreeOrdinal = treeOrdinal;
        TextSpan = textSpan;
        LineSpan = lineSpan;
        TypeName = typeName;
        Argument = argument;
    }

    public DiagnosticDescriptor Descriptor { get; }
    public string FilePath { get; }

    /// <summary>
    /// The number of earlier syntax trees with the same path. Trees made in memory often have an empty path.
    /// </summary>
    public int TreeOrdinal { get; }

    public TextSpan TextSpan { get; }
    public LinePositionSpan LineSpan { get; }
    public string TypeName { get; }
    public string? Argument { get; }

    public static EquatableDiagnostic Create(
        DiagnosticDescriptor descriptor,
        Location location,
        Compilation compilation,
        string typeName,
        string? argument = null)
    {
        return new EquatableDiagnostic(
            descriptor,
            location.SourceTree?.FilePath ?? string.Empty,
            GetTreeOrdinal(location.SourceTree, compilation),
            location.SourceSpan,
            location.GetLineSpan().Span,
            typeName,
            argument);
    }

    public Diagnostic ToDiagnostic(Compilation compilation)
    {
        object?[] arguments = Argument is null ? [TypeName] : [TypeName, Argument];

        var ordinal = 0;
        foreach (var tree in compilation.SyntaxTrees)
        {
            if (tree.FilePath == FilePath && ordinal++ == TreeOrdinal)
            {
                if (tree.Length >= TextSpan.End)
                {
                    return Diagnostic.Create(Descriptor, Location.Create(tree, TextSpan), arguments);
                }

                break;
            }
        }

        var location = string.IsNullOrEmpty(FilePath)
            ? Location.None
            : Location.Create(FilePath, TextSpan, LineSpan);
        return Diagnostic.Create(Descriptor, location, arguments);
    }

    private static int GetTreeOrdinal(SyntaxTree? sourceTree, Compilation compilation)
    {
        var ordinal = 0;
        foreach (var tree in compilation.SyntaxTrees)
        {
            if (tree == sourceTree)
            {
                return ordinal;
            }

            if (tree.FilePath == sourceTree?.FilePath)
            {
                ordinal++;
            }
        }

        return 0;
    }
}
