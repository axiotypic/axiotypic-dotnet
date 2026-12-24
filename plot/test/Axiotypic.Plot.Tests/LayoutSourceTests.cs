// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Reflection;
using System.Reflection.Emit;
using Axiotypic.Plot.Svg;
using Axiotypic.Typography.Fonts;

namespace Axiotypic.Plot.Tests;

public class LayoutSourceTests
{
    private const BindingFlags All =
        BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly;

    private static readonly Dictionary<short, OpCode> _codes = typeof(OpCodes).GetFields()
        .Select(field => (OpCode)field.GetValue(null)!)
        .ToDictionary(code => code.Value);

    [Fact]
    public void TheLayoutCannotReachTheFigure()
    {
        // TableEmitterTests checks that nothing inside a prepared figure leads back to the figure. This checks that the code of the
        // layout does not name it either.
        Type[] layout =
        [
            typeof(FigureLayout), typeof(PanelPainter), typeof(Ticks), typeof(TickStep), typeof(PlotScale),
            typeof(TextMeasurer), typeof(LabelLines), typeof(LabelProblems), typeof(PlotLayout), typeof(PanelLayout),
        ];
        Type[] description = [typeof(Figure), typeof(Panel), typeof(Layer), typeof(Axis), typeof(MarkData), typeof(Domain)];

        var seen = layout.SelectMany(FindTypes).ToHashSet();

        Assert.Contains(typeof(PreparedPanel), seen);
        Assert.Contains(typeof(PreparedFigure), seen);
        Assert.All(description, type => Assert.DoesNotContain(type, seen));
    }

    [Fact]
    public void OnlyTheCallsWithNoStyleNameTheDefaultFont()
    {
        // A program that passes its own style everywhere can then leave out the font, which is most of its size.
        var members = typeof(PlotSvg).Assembly.GetTypes().SelectMany(type => type.GetMethods(All).Cast<MethodBase>().Concat(type.GetConstructors(All)));

        var user = Assert.Single(members, member => FindTypes(member).Contains(typeof(DejaVuSans)));

        Assert.Equal(typeof(PlotSvg), user.DeclaringType);
        Assert.Equal([typeof(Figure), typeof(Stream)], user.GetParameters().Select(parameter => parameter.ParameterType));
    }

    [Fact]
    public void TheSearchFindsEveryWayToNameAType()
    {
        Assert.All(
            typeof(Uses).GetNestedTypes(All).Where(type => type.Name.StartsWith("By", StringComparison.Ordinal)),
            type => Assert.Contains(typeof(Axis), FindTypes(type)));
        Assert.DoesNotContain(typeof(Axis), FindTypes(typeof(Uses.None)));
    }

    /// <summary>Lists the types that a type names in its members and in their code, with the types nested in it.</summary>
    private static IEnumerable<Type> FindTypes(Type type)
    {
        var members = type.GetFields(All).Select(field => field.FieldType);
        var methods = type.GetMethods(All).Cast<MethodBase>().Concat(type.GetConstructors(All));
        return members
            .Concat(type.GetInterfaces())
            .Concat(type.BaseType is { } parent ? [parent] : [])
            .Concat(methods.SelectMany(FindTypes))
            .SelectMany(Expand)
            .Concat(type.GetNestedTypes(All).SelectMany(FindTypes));
    }

    private static IEnumerable<Type> FindTypes(MethodBase method)
    {
        var types = method.GetParameters().Select(parameter => parameter.ParameterType).ToList();
        if (method is MethodInfo { ReturnType: var result })
        {
            types.Add(result);
        }

        if (method.GetMethodBody() is not { } body)
        {
            return types;
        }

        types.AddRange(body.LocalVariables.Select(local => local.LocalType));
        var code = body.GetILAsByteArray()!;
        for (var i = 0; i < code.Length;)
        {
            // The instructions of two bytes all start with 0xFE.
            var operation = code[i] == 0xFE ? _codes[unchecked((short)(0xFE00 | code[i + 1]))] : _codes[code[i]];
            i += operation.Size;
            switch (operation.OperandType)
            {
                case OperandType.InlineMethod or OperandType.InlineField or OperandType.InlineType or OperandType.InlineTok:
                    types.AddRange(Resolve(method, BitConverter.ToInt32(code, i)));
                    i += 4;
                    break;
                case OperandType.InlineSwitch:
                    i += 4 + (4 * BitConverter.ToInt32(code, i));
                    break;
                case OperandType.InlineNone:
                    break;
                case OperandType.ShortInlineBrTarget or OperandType.ShortInlineI or OperandType.ShortInlineVar:
                    i++;
                    break;
                case OperandType.InlineVar:
                    i += 2;
                    break;
                case OperandType.InlineI8 or OperandType.InlineR:
                    i += 8;
                    break;
                default:
                    i += 4;
                    break;
            }
        }

        return types;
    }

    /// <summary>Lists the type that an instruction names, or the types in the member that it names.</summary>
    private static IEnumerable<Type> Resolve(MethodBase method, int token)
    {
        var member = method.Module.ResolveMember(
            token, method.DeclaringType!.GetGenericArguments(), method.IsGenericMethod ? method.GetGenericArguments() : null)!;
        IEnumerable<Type> types = member switch
        {
            Type type => [type],
            FieldInfo field => [field.FieldType],
            MethodInfo called => [called.ReturnType, .. called.GetGenericArguments(), .. called.GetParameters().Select(item => item.ParameterType)],
            MethodBase constructor => constructor.GetParameters().Select(item => item.ParameterType),
            _ => [],
        };
        return member.DeclaringType is { } owner ? types.Append(owner) : types;
    }

    /// <summary>Lists a type with the types inside it, such as the items of an array and the arguments of a generic type.</summary>
    private static IEnumerable<Type> Expand(Type type)
    {
        var inner = type.GetGenericArguments().AsEnumerable();
        return (type.GetElementType() is { } element ? inner.Append(element) : inner).SelectMany(Expand).Append(type);
    }

#pragma warning disable CA1812, CA1823, CA1859, CS0169, CS0649, IDE0044, IDE0051 // Nothing uses these. The search reads their code.
    /// <summary>Each class names <see cref="Axis"/> in one way only.</summary>
    private static class Uses
    {
        internal static class None
        {
            private static Type Find()
            {
                return typeof(PreparedPanel);
            }
        }

        internal static class ByCall
        {
            private static void Run()
            {
                _ = Axis.Linear();
            }
        }

        internal static class ByDelegate
        {
            private static Delegate Run()
            {
                return Axis.Linear;
            }
        }

        internal static class ByNew
        {
            private static object Run()
            {
                return new List<Axis>();
            }
        }

        internal static class ByToken
        {
            private static Type Run()
            {
                return typeof(Axis);
            }
        }

        internal static class ByCast
        {
            private static bool Run(object value)
            {
                return value is Axis;
            }
        }

        internal static class ByGenericMethod
        {
            private static object Run()
            {
                return Array.Empty<Axis[]>();
            }
        }

        internal static class ByLambda
        {
            private static Func<object> Run()
            {
                return static () => Axis.Linear();
            }
        }

        internal sealed class ByField
        {
            private Axis? _axis;
        }
    }
#pragma warning restore CA1812, CA1823, CA1859, CS0169, CS0649, IDE0044, IDE0051
}
