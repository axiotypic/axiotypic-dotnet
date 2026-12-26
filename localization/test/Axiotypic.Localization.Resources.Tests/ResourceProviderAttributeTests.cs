// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Localization.Resources;

public class ResourceProviderAttributeTests
{
    [Fact]
    public void Ctor_RejectsNullResourceType()
    {
        _ = Assert.Throws<ArgumentNullException>("resource", () => new ResourceProviderAttribute(null!));
    }

    [Fact]
    public void Ctor_CapturesResourceType()
    {
        var attr = new ResourceProviderAttribute(typeof(string));
        Assert.Equal(typeof(string), attr.Resource);
    }

    [Fact]
    public void AttributeUsage_TargetsClassesOnly()
    {
        var usage = typeof(ResourceProviderAttribute)
            .GetCustomAttributes(typeof(AttributeUsageAttribute), false)
            .Cast<AttributeUsageAttribute>()
            .Single();

        Assert.Equal(AttributeTargets.Class, usage.ValidOn);
    }
}
