// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Statistics.Bayesian;

/// <summary>A number or an expression supplied to a distribution.</summary>
/// <remarks>
/// Pass a number or an <see cref="Expr"/> directly. The distribution checks each input so that an error names
/// the argument in its constructor. A default input has no value and is treated like a null expression.
/// </remarks>
public readonly record struct DistributionInput
{
    private readonly double? _number;
    private readonly Expr? _expression;

    private DistributionInput(double number) => _number = number;
    private DistributionInput(Expr expression) => _expression = expression;

    /// <summary>Supplies a number for the distribution to check.</summary>
    public static implicit operator DistributionInput(double value) => FromDouble(value);

    /// <summary>Supplies an expression without changing its graph or element names.</summary>
    public static implicit operator DistributionInput(Expr value) => FromExpr(value);

    /// <summary>Supplies a number for the distribution to check.</summary>
    public static DistributionInput FromDouble(double value) => new(value);

    /// <summary>Supplies an expression without changing its graph or element names.</summary>
    public static DistributionInput FromExpr(Expr value) => new(value);

    internal (string Name, Expr Value) Named(string name) => (name, AsExpression(name));

    internal Expr AsExpression(string name)
    {
        if (_number is double number)
        {
            return DistributionInputs.Constant(number, name);
        }

        ArgumentNullException.ThrowIfNull(_expression, name);
        return _expression;
    }
}
