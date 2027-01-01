// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Text.Json;
using System.Text.Json.Serialization;
using Axiotypic.Values.TestValues;

namespace Axiotypic.Values.Generators.Tests;

/// <summary>
/// Uses metadata from the System.Text.Json generator. It is here because that generator needs the wrappers compiled in
/// another project, and <c>AXVG0005</c> refuses a context in a project that generates a JSON wrapper.
/// </summary>
public sealed class NumericKeySourceGenerationTests
{
    [Fact]
    public void EachNumericWrapperIsADictionaryKeyWithSourceGeneratedMetadata()
    {
        Check<NumericKeys.SByteKey, sbyte>([sbyte.MinValue, sbyte.MaxValue]);
        Check<NumericKeys.ByteKey, byte>([byte.MinValue, byte.MaxValue]);
        Check<NumericKeys.Int16Key, short>([short.MinValue, short.MaxValue]);
        Check<NumericKeys.UInt16Key, ushort>([ushort.MinValue, ushort.MaxValue]);
        Check<NumericKeys.Int32Key, int>([int.MinValue, int.MaxValue]);
        Check<NumericKeys.UInt32Key, uint>([uint.MinValue, uint.MaxValue]);
        Check<NumericKeys.Int64Key, long>([long.MinValue, long.MaxValue]);
        Check<NumericKeys.UInt64Key, ulong>([ulong.MinValue, ulong.MaxValue]);
        Check<NumericKeys.SingleKey, float>([float.MinValue, float.Epsilon, float.MaxValue]);
        Check<NumericKeys.DoubleKey, double>([double.MinValue, double.Epsilon, double.MaxValue]);
        Check<NumericKeys.DecimalKey, decimal>([decimal.MinValue, 1.50m, decimal.MaxValue]);
        Check<AgreementLevel, int>([-2, 0, 2]);
    }

    private static void Check<TKey, T>(T[] numbers)
        where TKey : struct, IValue<TKey, T>
        where T : notnull, IEquatable<T>
    {
        var type = NumericKeyContext.Default.GetTypeInfo(typeof(Dictionary<TKey, int>));
        Assert.NotNull(type);
        Assert.Same(NumericKeyContext.Default, type.OriginatingResolver);

        var counts = numbers.Select((number, i) => (Key: TValue(number), i)).ToDictionary(item => item.Key, item => item.i);
        var json = JsonSerializer.Serialize(counts, type);

        // The plain type gives the expected text.
        Assert.Equal(JsonSerializer.Serialize(numbers.Select((number, i) => (number, i)).ToDictionary(item => item.number, item => item.i)), json);
        Assert.Equal(counts, JsonSerializer.Deserialize(json, type));

        static TKey TValue(T number)
        {
            Assert.True(TKey.TryFromValue(number, out var key));
            return key;
        }
    }
}

[JsonSerializable(typeof(Dictionary<NumericKeys.SByteKey, int>))]
[JsonSerializable(typeof(Dictionary<NumericKeys.ByteKey, int>))]
[JsonSerializable(typeof(Dictionary<NumericKeys.Int16Key, int>))]
[JsonSerializable(typeof(Dictionary<NumericKeys.UInt16Key, int>))]
[JsonSerializable(typeof(Dictionary<NumericKeys.Int32Key, int>))]
[JsonSerializable(typeof(Dictionary<NumericKeys.UInt32Key, int>))]
[JsonSerializable(typeof(Dictionary<NumericKeys.Int64Key, int>))]
[JsonSerializable(typeof(Dictionary<NumericKeys.UInt64Key, int>))]
[JsonSerializable(typeof(Dictionary<NumericKeys.SingleKey, int>))]
[JsonSerializable(typeof(Dictionary<NumericKeys.DoubleKey, int>))]
[JsonSerializable(typeof(Dictionary<NumericKeys.DecimalKey, int>))]
[JsonSerializable(typeof(Dictionary<AgreementLevel, int>))]
internal sealed partial class NumericKeyContext : JsonSerializerContext;
