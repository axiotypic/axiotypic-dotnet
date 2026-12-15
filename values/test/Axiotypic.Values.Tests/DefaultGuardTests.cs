// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Text.Json;
using Axiotypic.Values.TestValues;

namespace Axiotypic.Values;

/// <summary>
/// Covers <see cref="ValueAttribute.RejectDefault"/>. <c>TagTests</c> and the Observations tests check that
/// types which do not opt in, such as <see cref="Tag.Empty"/>, still read their default.
/// </summary>
public class DefaultGuardTests
{
    [Fact]
    public void Opted_in_type_refuses_to_read_its_invalid_default()
    {
        var uninitialised = default(OneBasedIndex);

        _ = Assert.Throws<InvalidOperationException>(() => uninitialised.ToString());
        _ = Assert.Throws<InvalidOperationException>(() => (int)uninitialised);
        _ = Assert.Throws<InvalidOperationException>(() => uninitialised.TryFormat(new char[11], out _, default, null));
        _ = Assert.Throws<InvalidOperationException>(() => JsonSerializer.Serialize(uninitialised));
    }

    [Fact]
    public void Opted_in_type_still_compares_and_hashes_its_default()
    {
        var uninitialised = default(OneBasedIndex);

        Assert.Equal(default, uninitialised);
        Assert.NotEqual(OneBasedIndex.FromValue(1), uninitialised);
        Assert.Equal(default(OneBasedIndex).GetHashCode(), uninitialised.GetHashCode());
    }

    [Fact]
    public void Opted_in_type_reads_valid_values()
    {
        var third = OneBasedIndex.FromValue(3);

        Assert.Equal("3", third.ToString());
        Assert.Equal(3, (int)third);
        Assert.Equal("3", JsonSerializer.Serialize(third));
        Assert.Equal(third, JsonSerializer.Deserialize<OneBasedIndex>("3"));
        _ = Assert.Throws<JsonException>(() => JsonSerializer.Deserialize<OneBasedIndex>("0"));
    }

    [Fact]
    public void Types_that_do_not_opt_in_read_their_default()
    {
        Assert.Equal("0", default(AgreementLevel).ToString());
        Assert.Equal("0", JsonSerializer.Serialize(default(AgreementLevel)));
        Assert.Equal(0, (int)default(BinaryInt32Value));
    }
}
