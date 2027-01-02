// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.Json.Serialization.Metadata;

namespace Axiotypic.Collections.Generic;

/// <summary>
/// Extends the resolvers that describe types to System.Text.Json.
/// </summary>
public static class JsonTypeInfoResolverExtensions
{
    /// <summary>
    /// Describes the read-only value collections as JSON arrays and objects, so that System.Text.Json can see what they
    /// hold.
    /// </summary>
    /// <param name="resolver">
    /// The resolver that describes every other type, such as a generated context or a
    /// <see cref="DefaultJsonTypeInfoResolver"/>.
    /// </param>
    /// <returns>A resolver to assign to <see cref="JsonSerializerOptions.TypeInfoResolver"/>.</returns>
    /// <remarks>
    /// <para>
    /// The collections have a converter, and System.Text.Json treats a type with a converter as a single value. JSON
    /// schemas then leave out the items, and <see cref="JsonException.Path"/> starts at the collection. This resolver
    /// corrects both, and the collections still reject changes.
    /// </para>
    /// <para>
    /// The JSON changes in two cases. A <see cref="JsonNumberHandlingAttribute"/> on a property or on its declaring type
    /// then applies to the numbers in a collection, as it does to those in an array. If the options preserve references,
    /// an item that also appears elsewhere is written as a reference. In that case, JSON written with this resolver can
    /// fail to read without it, and JSON written without it can fail to read with it.
    /// </para>
    /// <para>
    /// It covers <see cref="ReadOnlyValueList{T}"/>, <see cref="ReadOnlyValueSet{T}"/>,
    /// <see cref="ReadOnlyValueDictionary{TKey, TValue}"/>, <see cref="ReadOnlySortedValueDictionary{TKey, TValue}"/> and
    /// any type that uses <see cref="JsonKeyedValueCollectionConverter{TCollection, TKey, TValue}"/>. A collection for
    /// which <paramref name="resolver"/> chose another converter keeps that converter.
    /// </para>
    /// <para>
    /// If the options contain a converter with a comparer, such as
    /// <see cref="JsonReadOnlyValueDictionaryConverter{TKey, TValue}(IEqualityComparer{TKey})"/>, the collections that it
    /// reads have that comparer. A dictionary with a comparer other than the default is described only if its keys are
    /// strings that a <see cref="JsonConverter{T}"/> for strings reads. Others keep their converter, because
    /// System.Text.Json would merge keys by their own equality first. They then behave as they do without this resolver,
    /// also for <see cref="JsonNumberHandlingAttribute"/> and preserved references.
    /// </para>
    /// <para>
    /// A generated context still needs a <c>[JsonSerializable]</c> entry for each custom item, key or value type. If
    /// <paramref name="resolver"/> does not describe a built-in value type such as <see cref="int"/>, this resolver does.
    /// If you add a context to <see cref="JsonSerializerOptions.TypeInfoResolverChain"/>, do so before you call this
    /// method.
    /// </para>
    /// </remarks>
    /// <exception cref="ArgumentNullException"><paramref name="resolver"/> is null.</exception>
    public static IJsonTypeInfoResolver WithValueCollections(this IJsonTypeInfoResolver resolver)
    {
        ArgumentNullException.ThrowIfNull(resolver);
        return new Resolver(resolver);
    }

    private sealed class Resolver(IJsonTypeInfoResolver inner) : IJsonTypeInfoResolver
    {
        public JsonTypeInfo? GetTypeInfo(Type type, JsonSerializerOptions options)
        {
            var info = inner.GetTypeInfo(type, options);
            if (info is null && type.IsValueType)
            {
                // The contract for a collection of int? is complete only if the options can also describe int.
                return CollectionJsonContext.ResolveBuiltIn(type, options);
            }

            if (info?.Converter is not ICollectionJsonConverter converter)
            {
                return info;
            }

            // The converter already has the item types, so this needs no reflection and works with Native AOT.
            if (converter.CreateContentsInfo(options) is not { } contents)
            {
                return info;
            }

            // A type that holds the collection keeps its generated writer only if every type inside it names a
            // resolver that is compatible with the options.
            contents.OriginatingResolver = info.OriginatingResolver;
            return contents;
        }

        // System.Text.Json names the resolver when a type has no metadata. Name the one that the caller can change.
        public override string? ToString()
        {
            return inner.ToString();
        }
    }
}
