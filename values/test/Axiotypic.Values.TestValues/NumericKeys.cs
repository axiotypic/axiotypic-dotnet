// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Values.TestValues;

#pragma warning disable CA1034 // Eleven test types that differ only in their number type belong in one file.

/// <summary>
/// One wrapper for each type that <see cref="ValueJson.Number"/> supports. Each accepts every value of its type.
/// </summary>
public static partial class NumericKeys
{
    [EquatableValue(Json = ValueJson.Number)]
    public readonly partial struct SByteKey : IEquatableValue<SByteKey, sbyte>
    {
        public static int MaxSerializedCharLength => 4;

        public static bool IsValidValue(sbyte value)
        {
            return true;
        }
    }

    [EquatableValue(Json = ValueJson.Number)]
    public readonly partial struct ByteKey : IEquatableValue<ByteKey, byte>
    {
        public static int MaxSerializedCharLength => 3;

        public static bool IsValidValue(byte value)
        {
            return true;
        }
    }

    [EquatableValue(Json = ValueJson.Number)]
    public readonly partial struct Int16Key : IEquatableValue<Int16Key, short>
    {
        public static int MaxSerializedCharLength => 6;

        public static bool IsValidValue(short value)
        {
            return true;
        }
    }

    [EquatableValue(Json = ValueJson.Number)]
    public readonly partial struct UInt16Key : IEquatableValue<UInt16Key, ushort>
    {
        public static int MaxSerializedCharLength => 5;

        public static bool IsValidValue(ushort value)
        {
            return true;
        }
    }

    [EquatableValue(Json = ValueJson.Number)]
    public readonly partial struct Int32Key : IEquatableValue<Int32Key, int>
    {
        public static int MaxSerializedCharLength => 11;

        public static bool IsValidValue(int value)
        {
            return true;
        }
    }

    [EquatableValue(Json = ValueJson.Number)]
    public readonly partial struct UInt32Key : IEquatableValue<UInt32Key, uint>
    {
        public static int MaxSerializedCharLength => 10;

        public static bool IsValidValue(uint value)
        {
            return true;
        }
    }

    [EquatableValue(Json = ValueJson.Number)]
    public readonly partial struct Int64Key : IEquatableValue<Int64Key, long>
    {
        public static int MaxSerializedCharLength => 20;

        public static bool IsValidValue(long value)
        {
            return true;
        }
    }

    [EquatableValue(Json = ValueJson.Number)]
    public readonly partial struct UInt64Key : IEquatableValue<UInt64Key, ulong>
    {
        public static int MaxSerializedCharLength => 20;

        public static bool IsValidValue(ulong value)
        {
            return true;
        }
    }

    [EquatableValue(Json = ValueJson.Number)]
    public readonly partial struct SingleKey : IEquatableValue<SingleKey, float>
    {
        public static int MaxSerializedCharLength => 32;

        public static bool IsValidValue(float value)
        {
            return true;
        }
    }

    [EquatableValue(Json = ValueJson.Number)]
    public readonly partial struct DoubleKey : IEquatableValue<DoubleKey, double>
    {
        public static int MaxSerializedCharLength => 32;

        public static bool IsValidValue(double value)
        {
            return true;
        }
    }

    [EquatableValue(Json = ValueJson.Number)]
    public readonly partial struct DecimalKey : IEquatableValue<DecimalKey, decimal>
    {
        public static int MaxSerializedCharLength => 32;

        public static bool IsValidValue(decimal value)
        {
            return true;
        }
    }
}
