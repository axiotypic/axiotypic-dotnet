// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Buffers.Binary;

namespace Axiotypic.MachineLearning.Onnx;

/// <summary>Builds an ONNX file with one chain of operators from the standard domain.</summary>
/// <remarks>The numbers of the fields come from <c>onnx.proto</c>, which never gives a number a new meaning.</remarks>
internal sealed class OnnxModel(OnnxPrecision precision)
{
    private const int IrVersion = 8;
    private const int OperatorSet = 13;

    private readonly ProtobufMessage _graph = new();

    /// <summary>Adds an operator that takes the result of the last one, or the input, and a constant.</summary>
    /// <returns>The name of the result, which is <paramref name="result"/>.</returns>
    public string Apply(string operation, string left, string constant, double[] values, ReadOnlySpan<long> shape,
        string result)
    {
        _graph.Add(1, new ProtobufMessage().Add(1, left).Add(1, constant).Add(2, result).Add(3, result).Add(4, operation));
        var tensor = new ProtobufMessage();
        foreach (var length in shape)
        {
            tensor.Add(1, length);
        }

        _graph.Add(5, tensor.Add(2, ElementType(precision)).Add(8, constant).Add(9, Encode(values)));
        return result;
    }

    /// <summary>Completes the file. The first dimension of the input and the output can have any length.</summary>
    public byte[] ToArray(string input, int inputColumns, string output, int outputColumns)
    {
        _graph.Add(2, "pipeline")
            .Add(11, Matrix(input, inputColumns, precision))
            .Add(12, Matrix(output, outputColumns, precision));
        return new ProtobufMessage()
            .Add(1, IrVersion)
            .Add(2, "Axiotypic.MachineLearning.Onnx")
            .Add(7, _graph)
            .Add(8, new ProtobufMessage().Add(1, "").Add(2, OperatorSet))
            .ToArray();
    }

    /// <summary>Describes a matrix with a variable number of rows.</summary>
    internal static ProtobufMessage Matrix(string name, int columns, OnnxPrecision precision)
    {
        var shape = new ProtobufMessage()
            .Add(1, new ProtobufMessage().Add(2, "N"))
            .Add(1, new ProtobufMessage().Add(1, columns));
        var tensor = new ProtobufMessage().Add(1, ElementType(precision)).Add(2, shape);
        return new ProtobufMessage().Add(1, name).Add(2, new ProtobufMessage().Add(1, tensor));
    }

    private static int ElementType(OnnxPrecision precision) => precision == OnnxPrecision.Single ? 1 : 11;

    // ONNX stores the elements of a tensor in little-endian order on every machine.
    private byte[] Encode(double[] values)
    {
        var size = precision == OnnxPrecision.Single ? sizeof(float) : sizeof(double);
        var bytes = new byte[checked(values.Length * size)];
        for (var i = 0; i < values.Length; i++)
        {
            var element = bytes.AsSpan(i * size);
            if (precision == OnnxPrecision.Single)
            {
                BinaryPrimitives.WriteSingleLittleEndian(element, (float)values[i]);
            }
            else
            {
                BinaryPrimitives.WriteDoubleLittleEndian(element, values[i]);
            }
        }

        return bytes;
    }
}
