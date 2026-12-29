// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics;
using Axiotypic.Values.TestValues;

namespace Axiotypic.Values;

public class ArithmeticContractTests
{
    [Fact]
    public void Addition_accepts_signed_and_unsigned_values()
    {
        Assert.Equal((AddableInt32Value)3, Add((AddableInt32Value)5, (AddableInt32Value)(-2)));
        Assert.Equal(UInt16Value.FromValue(7), Add(UInt16Value.FromValue(5), UInt16Value.FromValue(2)));
        Assert.Throws<OverflowException>(() => Add(UInt16Value.FromValue(ushort.MaxValue), UInt16Value.FromValue(1)));
    }

    [Fact]
    public void Negation_requires_an_explicit_promise_from_the_wrapper()
    {
        Assert.Equal((AddableInt32Value)(-5), Negate((AddableInt32Value)5));
        Assert.Throws<OverflowException>(() => Negate((AddableInt32Value)int.MinValue));
        Assert.Equal(new Change(-5), Negate(new Change(5)));
        Assert.DoesNotContain(typeof(UInt16Value).GetInterfaces(), IsNegatable);
        Assert.DoesNotContain(typeof(Percentage).GetInterfaces(), IsNegatable);

        static bool IsNegatable(Type contract) =>
            contract.IsGenericType && contract.GetGenericTypeDefinition() == typeof(INegatableValue<>);
    }

    [Fact]
    public void Negation_of_an_unsigned_value_overflows_unless_it_is_zero()
    {
        var zero = UInt16Value.FromValue(0);
        var one = UInt16Value.FromValue(1);

        Assert.Equal(zero, -zero);
        Assert.Equal(zero, NegateOperator(zero));
        Assert.Throws<OverflowException>(() => -one);
        Assert.Throws<OverflowException>(() => unchecked(-one));
        Assert.Throws<OverflowException>(() => NegateOperator(one));

        // IAddableValue requires unary minus, so this constraint accepts values that do not implement INegatableValue.
        static T NegateOperator<T>(T value) where T : IUnaryNegationOperators<T, T> => -value;
    }

    private static T Add<T>(T left, T right) where T : IAdditionOperators<T, T, T> => left + right;

    private static T Negate<T>(T value) where T : struct, INegatableValue<T> => -value;

    // A hand-written type needs neither the generator nor an addition operator.
    private readonly record struct Change(int Amount) : INegatableValue<Change>
    {
        public static Change operator -(Change value) => new(checked(-value.Amount));
    }
}
