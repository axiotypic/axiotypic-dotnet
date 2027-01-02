// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Microsoft.CodeAnalysis;

namespace Axiotypic.Values.Generators.Tests;

public sealed class SumConstraintTests
{
    [Theory]
    [InlineData("IAddableValue<TValue, T>", null)]
    [InlineData("IDivisibleValue<TValue, T>", null)]
    [InlineData("IValue<TValue, T>, IAdditionOperators<TValue, TValue, TValue>", null)]
    [InlineData("IValue<TValue, T>", "CS0314")]
    [InlineData("IComparableValue<TValue, T>", "CS0314")]
    public void Sums_and_averages_need_a_wrapper_that_can_be_added(string constraint, string? error)
    {
        var compilation = CompilationHelper.CreateCompilation(
            $$"""
            using System.Collections.Generic;
            using System.Numerics;
            using Axiotypic.Values;

            public static class Caller
            {
                public static TValue Sum<TValue, T>(IEnumerable<TValue> values)
                    where TValue : struct, {{constraint}}
                    where T : struct, INumber<T>
                    => values.Sum<TValue, T>();

                public static T Mean<TValue, T>(IEnumerable<TValue> values)
                    where TValue : struct, {{constraint}}
                    where T : struct, INumber<T>
                    => values.AveragePrimitives<TValue, T, double>();
            }
            """);

        var errors = compilation.GetDiagnostics(TestContext.Current.CancellationToken)
            .Where(static diagnostic => diagnostic.Severity == DiagnosticSeverity.Error)
            .Select(static diagnostic => diagnostic.Id);

        Assert.Equal(error is null ? [] : [error, error], errors);
    }
}
