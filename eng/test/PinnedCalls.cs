// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Buffers.Binary;
using System.Numerics.Tensors;
using System.Reflection;
using System.Reflection.Metadata;
using System.Reflection.Metadata.Ecma335;
using System.Reflection.PortableExecutable;

namespace Axiotypic.Testing;

/// <summary>Reads the compiled code of a library to find the <see cref="TensorPrimitives"/> calls that need a pin.</summary>
/// <remarks>
/// On Arm64 a garbage collection can make most of those functions give a wrong result unless the caller pins the data.
/// That is too rare for a short test to catch, so a test looks for the calls instead. PinnedPrimitives.cs explains the
/// fault.
/// </remarks>
internal static class PinnedCalls
{
    private const string Pinned = "PinnedPrimitives";

    // These search one span and pin nothing, so they are safe to call. Min and Max have other overloads that are not.
    private static readonly string[] s_safe =
    [
        "IndexOfMax", "IndexOfMaxMagnitude", "IsFiniteAll", "IsInfinityAny", "IsNaNAll", "IsNaNAny", "IsNormalAll", "Max",
        "MaxMagnitude", "Min",
    ];

    /// <summary>
    /// Fails if a method of the library, other than those of PinnedPrimitives, calls an affected function directly.
    /// </summary>
    public static void AssertPinned(Assembly library)
    {
        using var file = File.OpenRead(library.Location);
        using var image = new PEReader(file);
        var metadata = image.GetMetadataReader();
        var direct = new List<string>();
        var pinned = 0;
        foreach (var handle in metadata.MethodDefinitions)
        {
            var method = metadata.GetMethodDefinition(handle);
            var type = metadata.GetString(metadata.GetTypeDefinition(method.GetDeclaringType()).Name);
            if (method.RelativeVirtualAddress == 0 || type == Pinned)
            {
                continue;
            }

            foreach (var called in Calls(image.GetMethodBody(method.RelativeVirtualAddress).GetILBytes()!, metadata))
            {
                if (called.Type == Pinned)
                {
                    pinned++;
                }
                else if (called.Type == nameof(TensorPrimitives)
                    && !(called.Parameters == 1 && s_safe.Contains(called.Name)))
                {
                    direct.Add($"{type}.{metadata.GetString(method.Name)} calls {called.Name}");
                }
            }
        }

        Assert.True(direct.Count == 0,
            $"Call PinnedPrimitives instead of TensorPrimitives: {string.Join(", ", direct)}.");

        // Each library that has this test uses PinnedPrimitives, so finding no call would mean that the search is wrong.
        Assert.True(pinned > 0, "The library never calls PinnedPrimitives.");
    }

    // Looks at every position for an instruction that names a method, without decoding the ones between. Other bytes can
    // look like one only if they also hold the number of a method in the library.
    private static IEnumerable<(string Type, string Name, int Parameters)> Calls(byte[] code, MetadataReader metadata)
    {
        for (var i = 1; i + 4 <= code.Length; i++)
        {
            // The one-byte instruction call, and the two-byte instruction ldftn, which makes a delegate.
            var names = code[i - 1] == 0x28 || (i > 1 && code[i - 2] == 0xFE && code[i - 1] == 0x06);
            if (names && Method(BinaryPrimitives.ReadInt32LittleEndian(code.AsSpan(i)), metadata) is { } method)
            {
                yield return method;
            }
        }
    }

    private static (string Type, string Name, int Parameters)? Method(int token, MetadataReader metadata)
    {
        // The high byte is the table, and the rest is the row, which starts at one.
        var row = token & 0xFFFFFF;
        var table = (TableIndex)(token >>> 24);
        if (table is not (TableIndex.MethodSpec or TableIndex.MemberRef or TableIndex.MethodDef)
            || row == 0 || row > metadata.GetTableRowCount(table))
        {
            return null;
        }

        var handle = MetadataTokens.EntityHandle(token);
        if (handle.Kind == HandleKind.MethodSpecification)
        {
            handle = metadata.GetMethodSpecification((MethodSpecificationHandle)handle).Method;
        }

        if (handle.Kind == HandleKind.MethodDefinition)
        {
            var definition = metadata.GetMethodDefinition((MethodDefinitionHandle)handle);
            return (metadata.GetString(metadata.GetTypeDefinition(definition.GetDeclaringType()).Name),
                metadata.GetString(definition.Name), Parameters(definition.Signature, metadata));
        }

        var member = metadata.GetMemberReference((MemberReferenceHandle)handle);
        return member.Parent.Kind == HandleKind.TypeReference && member.GetKind() == MemberReferenceKind.Method
            ? (metadata.GetString(metadata.GetTypeReference((TypeReferenceHandle)member.Parent).Name),
                metadata.GetString(member.Name), Parameters(member.Signature, metadata))
            : null;
    }

    private static int Parameters(BlobHandle signature, MetadataReader metadata)
    {
        // A signature starts with its header, the number of type parameters if there are any, and the number of
        // parameters.
        var reader = metadata.GetBlobReader(signature);
        if (reader.ReadSignatureHeader().IsGeneric)
        {
            reader.ReadCompressedInteger();
        }

        return reader.ReadCompressedInteger();
    }
}
