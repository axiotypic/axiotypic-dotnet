// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;
using System.Reflection.Emit;
using System.Reflection.Metadata;
using System.Reflection.Metadata.Ecma335;
using System.Reflection.PortableExecutable;

namespace Axiotypic.Testing;

/// <summary>
/// On Arm64 a garbage collection can make most <see cref="TensorPrimitives"/> functions give a wrong result unless the
/// caller pins the data, as PinnedPrimitives does. That is too rare for a short test to catch, so this test looks for
/// the calls in the compiled libraries instead. Each test project that includes this file checks the libraries it uses.
/// </summary>
public sealed class TensorPrimitivesUseTests
{
    // These search one span and pin nothing, so they are safe to call. Min, Max and MaxMagnitude have other overloads
    // that are not.
    private static readonly string[] s_safe =
    [
        "IndexOfMax", "IndexOfMaxMagnitude", "IsFiniteAll", "IsInfinityAny", "IsNaNAll", "IsNaNAny", "IsNormalAll",
        "Max", "MaxMagnitude", "Min",
    ];

    private static readonly Dictionary<short, OperandType> s_operands = typeof(OpCodes).GetFields()
        .Select(field => field.GetValue(null)).OfType<OpCode>()
        .ToDictionary(code => code.Value, code => code.OperandType);

    [Fact]
    public void Libraries_CallTensorPrimitivesOnlyWhereACollectionCannotAffectTheResult()
    {
        var found = 0;
        var wrong = new List<string>();
        foreach (var path in Directory.EnumerateFiles(AppContext.BaseDirectory, "Axiotypic.*.dll"))
        {
            if (Path.GetFileNameWithoutExtension(path).EndsWith(".Tests", StringComparison.Ordinal))
            {
                continue;
            }

            using var file = File.OpenRead(path);
            using var image = new PEReader(file);
            var metadata = image.GetMetadataReader();
            foreach (var handle in metadata.MethodDefinitions)
            {
                var method = metadata.GetMethodDefinition(handle);
                var type = metadata.GetString(metadata.GetTypeDefinition(method.GetDeclaringType()).Name);
                if (method.RelativeVirtualAddress == 0 || type == "PinnedPrimitives")
                {
                    continue;
                }

                foreach (var (name, parameters) in Calls(metadata, image.GetMethodBody(method.RelativeVirtualAddress)))
                {
                    found++;
                    if (parameters != 1 || !s_safe.Contains(name))
                    {
                        wrong.Add($"{type}.{metadata.GetString(method.Name)} uses TensorPrimitives.{name}. "
                            + $"Use PinnedPrimitives.{name} instead.");
                    }
                }
            }
        }

        // The libraries do call some of them, so none at all would mean that the search is wrong.
        Assert.NotEqual(0, found);
        Assert.True(wrong.Count == 0, string.Join(Environment.NewLine, wrong));
    }

    // Lists the TensorPrimitives functions that a method calls or makes a delegate for, with their parameter counts.
    private static IEnumerable<(string Name, int Parameters)> Calls(MetadataReader metadata, MethodBodyBlock body)
    {
        var instructions = body.GetILReader();
        while (instructions.RemainingBytes > 0)
        {
            // An instruction of two bytes starts with 0xFE.
            int code = instructions.ReadByte();
            if (code == 0xFE)
            {
                code = (code << 8) | instructions.ReadByte();
            }

            switch (s_operands[unchecked((short)code)])
            {
                case OperandType.InlineNone:
                    break;
                case OperandType.ShortInlineBrTarget or OperandType.ShortInlineI or OperandType.ShortInlineVar:
                    instructions.Offset++;
                    break;
                case OperandType.InlineVar:
                    instructions.Offset += 2;
                    break;
                case OperandType.InlineI8 or OperandType.InlineR:
                    instructions.Offset += 8;
                    break;
                case OperandType.InlineSwitch:
                    // Read the count first, because that moves the offset.
                    var targets = instructions.ReadInt32();
                    instructions.Offset += 4 * targets;
                    break;
                case OperandType.InlineMethod:
                    if (Find(metadata, MetadataTokens.EntityHandle(instructions.ReadInt32())) is { } call)
                    {
                        yield return call;
                    }

                    break;
                default:
                    instructions.Offset += 4;
                    break;
            }
        }
    }

    private static (string Name, int Parameters)? Find(MetadataReader metadata, EntityHandle handle)
    {
        if (handle.Kind == HandleKind.MethodSpecification)
        {
            handle = metadata.GetMethodSpecification((MethodSpecificationHandle)handle).Method;
        }

        if (handle.Kind != HandleKind.MemberReference)
        {
            return null;
        }

        var member = metadata.GetMemberReference((MemberReferenceHandle)handle);
        if (member.Parent.Kind != HandleKind.TypeReference
            || !metadata.StringComparer.Equals(
                metadata.GetTypeReference((TypeReferenceHandle)member.Parent).Name, nameof(TensorPrimitives)))
        {
            return null;
        }

        // A signature starts with its header, the number of type parameters if there are any, and the number of
        // parameters.
        var signature = metadata.GetBlobReader(member.Signature);
        if (signature.ReadSignatureHeader().IsGeneric)
        {
            signature.ReadCompressedInteger();
        }

        return (metadata.GetString(member.Name), signature.ReadCompressedInteger());
    }
}
