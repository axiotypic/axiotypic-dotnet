// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Values.Generators;

internal static class TypeNames
{
    public const string ValueTypesNamespace = "Axiotypic.Values";

    public const string EquatableValueAttributeName = "EquatableValueAttribute";
    public const string ComparableValueAttributeName = "ComparableValueAttribute";
    public const string AddableValueAttributeName = "AddableValueAttribute";
    public const string DivisibleValueAttributeName = "DivisibleValueAttribute";

    public const string EquatableValueAttributeFullName = $"Axiotypic.Values.{EquatableValueAttributeName}";
    public const string ComparableValueAttributeFullName = $"Axiotypic.Values.{ComparableValueAttributeName}";
    public const string AddableValueAttributeFullName = $"Axiotypic.Values.{AddableValueAttributeName}";
    public const string DivisibleValueAttributeFullName = $"Axiotypic.Values.{DivisibleValueAttributeName}";

    public const string IEquatableValueInterfaceName = "IEquatableValue";
    public const string IComparableValueInterfaceName = "IComparableValue";
    public const string AddableValueInterfaceName = "IAddableValue";
    public const string IDivisibleValueInterfaceName = "IDivisibleValue";

    public const string EfCoreValueConverterAttributeMetadataName = "Axiotypic.Values.EfCoreValueConverterAttribute`2";

    public const string TypeConverterAttributeFullName = "System.ComponentModel.TypeConverterAttribute";

    public const string JsonConverterAttributeFullName = "System.Text.Json.Serialization.JsonConverterAttribute";
    public const string JsonSerializableAttributeFullName = "System.Text.Json.Serialization.JsonSerializableAttribute";

    public const string EfCoreValueConverterMetadataName = "Microsoft.EntityFrameworkCore.Storage.ValueConversion.ValueConverter`2";
    public const string EfCoreValueConverter = "global::Microsoft.EntityFrameworkCore.Storage.ValueConversion.ValueConverter";
}
