// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics;

namespace Axiotypic.Values;

/// <summary>
/// Indicates that unary minus computes the additive inverse of a value when the result is representable.
/// </summary>
/// <typeparam name="TSelf">The type that implements the interface.</typeparam>
/// <remarks>
/// Opt in only when negation is meaningful in the domain. For example, a signed change in temperature
/// can be negated, but a count cannot. Generated operators still check for overflow and validate the result.
/// </remarks>
public interface INegatableValue<TSelf> : IUnaryNegationOperators<TSelf, TSelf>
    where TSelf : struct, INegatableValue<TSelf>;
