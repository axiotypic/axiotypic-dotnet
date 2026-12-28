// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;
using System.Reflection.Metadata;
using System.Reflection.PortableExecutable;

namespace Axiotypic.Bayesian;

/// <summary>
/// On Arm64 a garbage collection can make most <see cref="TensorPrimitives"/> functions give a wrong result unless the
/// caller pins the data. That is too rare for a short test to catch, so this test looks for the calls instead.
/// </summary>
public sealed class PinnedPrimitivesUseTests
{
    // These search one span and pin nothing, so they are safe to call. Min and Max have other overloads that are not.
    private static readonly string[] s_safe = ["IndexOfMax", "IsFiniteAll", "Max", "MaxMagnitude", "Min"];

    [Fact]
    public void Library_CallsTensorPrimitivesOnlyWhereACollectionCannotAffectTheResult()
    {
        using var file = File.OpenRead(typeof(Model).Assembly.Location);
        using var image = new PEReader(file);
        var metadata = image.GetMetadataReader();
        var calls = new List<(string Name, int Parameters)>();
        foreach (var handle in metadata.MemberReferences)
        {
            var member = metadata.GetMemberReference(handle);
            if (member.Parent.Kind != HandleKind.TypeReference
                || !metadata.StringComparer.Equals(
                    metadata.GetTypeReference((TypeReferenceHandle)member.Parent).Name, nameof(TensorPrimitives)))
            {
                continue;
            }

            // A signature starts with its header, the number of type parameters if there are any, and the number of
            // parameters.
            var signature = metadata.GetBlobReader(member.Signature);
            if (signature.ReadSignatureHeader().IsGeneric)
            {
                signature.ReadCompressedInteger();
            }

            calls.Add((metadata.GetString(member.Name), signature.ReadCompressedInteger()));
        }

        // The library does call some of them, so an empty list would mean that the search is wrong.
        Assert.NotEmpty(calls);
        Assert.All(calls, call => Assert.True(call.Parameters == 1 && s_safe.Contains(call.Name),
            $"Call PinnedPrimitives.{call.Name} instead of TensorPrimitives.{call.Name}."));
    }
}
