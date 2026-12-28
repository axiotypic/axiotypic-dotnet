// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Statistics.Bayesian;

/// <summary>Checks shared by every distribution. They run before a name is reserved.</summary>
internal static class DistributionInputs
{
    internal static Expr Constant(double value, string parameter) => double.IsFinite(value)
        ? Expr.Constant(value)
        : throw new ArgumentOutOfRangeException(parameter);

    internal static void CheckPositive(Expr value, string parameter)
    {
        ArgumentNullException.ThrowIfNull(value, parameter);
        if (value.Operation == Operation.Constant && Array.Exists(value.Data!, x => x <= 0))
        {
            throw new ArgumentOutOfRangeException(parameter);
        }
    }

    internal static void CheckNotNegative(Expr value, string parameter, string? message = null)
    {
        ArgumentNullException.ThrowIfNull(value, parameter);
        if (value.Operation == Operation.Constant && Array.Exists(value.Data!, x => x < 0))
        {
            throw new ArgumentOutOfRangeException(parameter, message);
        }
    }

    internal static void Validate(object? owner, int count, Dimension? dimension, string parameter,
        params ReadOnlySpan<(string Name, Expr Value)> inputs)
    {
        var groups = dimension?.Groups;
        foreach (var (_, input) in inputs)
        {
            // A standalone likelihood has no declaring model. Its first nonconstant input sets the owner.
            owner ??= input.Owner;
            if (input.Owner is not null && input.Owner != owner)
            {
                throw new ArgumentException("The distribution refers to another model.", parameter);
            }

            if (input.Length != 1 && input.Length != count)
            {
                throw new ArgumentException("The distribution must match the number of values.", parameter);
            }

            if (input.GroupDimension?.Groups is { } inputGroups)
            {
                groups ??= inputGroups;
                if (!groups.SharesLevels(inputGroups))
                {
                    throw new ArgumentException(
                        "Use the same fitted group dimension for the parameter and its distribution.", parameter);
                }
            }
        }

        CheckOrder(dimension, parameter, inputs);
    }

    // The density pairs elements by position, so the same names in another order would pair the wrong ones. Arithmetic can
    // combine two orders in one input. That input has no order to compare with another input, but each of its orders must
    // still match a new parameter.
    private static void CheckOrder(Dimension? dimension, string parameter, ReadOnlySpan<(string Name, Expr Value)> inputs)
    {
        const string Fix = "Use the same order, or change the order of an input with Functions.Gather.";
        var hasLabels = dimension is { HasLabels: true };
        var vectors = 0;
        foreach (var (_, input) in inputs)
        {
            vectors += input.Length == 1 ? 0 : 1;
        }

        if (vectors == 0 || (vectors == 1 && !hasLabels))
        {
            return;
        }

        var found = new List<(string Name, ElementOrders Orders)>(vectors);
        foreach (var (name, input) in inputs)
        {
            // One value pairs with every element.
            if (input.Length == 1)
            {
                continue;
            }

            var orders = new ElementOrders(input);
            if (hasLabels && orders.Reorders(dimension!))
            {
                throw new ArgumentException(
                    $"The input '{name}' has the element names of the new parameter in another order. {Fix}", parameter);
            }

            foreach (var (other, earlier) in found)
            {
                if (orders.Reorders(earlier))
                {
                    throw new ArgumentException(
                        $"The inputs '{other}' and '{name}' have the same element names in different orders. {Fix}", parameter);
                }
            }

            found.Add((name, orders));
        }
    }
}
