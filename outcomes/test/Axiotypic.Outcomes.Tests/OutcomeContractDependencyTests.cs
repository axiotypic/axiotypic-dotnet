// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Reflection;
using Axiotypic.Outcomes.Generators;

namespace Axiotypic.Outcomes.Tests;

// The contract stays small: it builds on the notifications and no other library in this repository.
public sealed class OutcomeContractDependencyTests
{
    [Fact]
    public void The_contract_reaches_only_the_notifications_among_Axiotypic_assemblies()
    {
        var reached = new SortedSet<string>(StringComparer.Ordinal);
        Walk(typeof(Outcome).Assembly.GetName(), reached);

        Assert.Equal(["Axiotypic.Notifications", "Axiotypic.Outcomes"], reached);
    }

    [Fact]
    public void The_generator_references_no_Axiotypic_assembly()
    {
        Assert.DoesNotContain(typeof(OutcomeUnionGenerator).Assembly.GetReferencedAssemblies(),
            reference => reference.Name!.StartsWith("Axiotypic.", StringComparison.Ordinal));
    }

    private static void Walk(AssemblyName name, ISet<string> reached)
    {
        if (!name.Name!.StartsWith("Axiotypic.", StringComparison.Ordinal) || !reached.Add(name.Name))
        {
            return;
        }

        foreach (var reference in Assembly.Load(name).GetReferencedAssemblies())
        {
            Walk(reference, reached);
        }
    }
}
