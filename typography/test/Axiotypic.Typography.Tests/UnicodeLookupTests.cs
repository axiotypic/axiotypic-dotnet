// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Reflection;
using System.Runtime.Versioning;
using Axiotypic.Typography.Internal.Unicode;

namespace Axiotypic.Typography.Tests;

public class UnicodeLookupTests
{
    [Fact]
    public void ProviderResolvesToItsNet11Assembly()
    {
        // The net10.0 assembly in the same package declares a native import.
        var framework = Assembly.Load("Meziantou.Framework.Unicode").GetCustomAttribute<TargetFrameworkAttribute>();

        Assert.Equal(".NETCoreApp,Version=v11.0", framework?.FrameworkName);
    }

    [Theory]
    [InlineData('A', (int)JoiningType.NonJoining)]
    [InlineData('\u064E', (int)JoiningType.Transparent)] // Fatha
    [InlineData('\u0628', (int)JoiningType.DualJoining)] // Beh
    [InlineData('\u0627', (int)JoiningType.RightJoining)] // Alef
    [InlineData('\uA872', (int)JoiningType.LeftJoining)] // Phags-pa superfixed letter ra
    [InlineData('\u0640', (int)JoiningType.JoinCausing)] // Tatweel
    public void JoiningTypeFollowsUnicode(char character, int expected)
    {
        Assert.Equal((JoiningType)expected, UnicodeLookup.GetJoiningType(character));
    }

    [Theory]
    [InlineData('A', 0)]
    [InlineData('\u0301', 230)] // Acute accent, above the letter
    [InlineData('\u0323', 220)] // Dot below the letter
    public void CombiningClassFollowsUnicode(char character, int expected)
    {
        Assert.Equal(expected, UnicodeLookup.GetCombiningClass(character));
    }

    [Theory]
    [InlineData('(', ')')]
    [InlineData(')', '(')]
    [InlineData('A', 'A')]
    public void MirrorIsTheOriginalCharacterWhenThereIsNone(char character, char expected)
    {
        Assert.Equal(expected, UnicodeLookup.GetMirror(character));
    }

    [Fact]
    public void PropertiesCoverCharactersOutsideTheBasicPlane()
    {
        // Adlam letters join on both sides, and U+1E94A is an Adlam mark of class 7.
        Assert.Equal(JoiningType.DualJoining, UnicodeLookup.GetJoiningType(0x1E900));
        Assert.Equal(7, UnicodeLookup.GetCombiningClass(0x1E94A));
    }
}
