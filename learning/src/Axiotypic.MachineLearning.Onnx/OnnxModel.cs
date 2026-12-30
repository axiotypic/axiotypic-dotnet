// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Buffers.Binary;

namespace Axiotypic.MachineLearning.Onnx;

/// <summary>Builds one chain of standard ONNX operators and the constant tensors they use.</summary>
/// <param name="precision">The element type to declare for matrices and use when writing constants.</param>
/// <remarks>
/// A node names an operation and connects its inputs and output by name. Each node here reads
/// a matrix and a constant. The matrix comes from the caller or the preceding node. The graph
/// stores the constant as an initializer so the caller supplies only the original features.
/// <para>Field numbers are local to the enclosing message in the
/// <see href="https://github.com/onnx/onnx/blob/main/onnx/onnx.proto">ONNX schema</see>.
/// Field 1 of <c>GraphProto</c> holds nodes. Field 1 of each <c>NodeProto</c> lists its inputs.</para>
/// </remarks>
internal sealed class OnnxModel(OnnxPrecision precision)
{
    private const int IrVersion = 8;
    private const int OperatorSet = 13;

    private readonly ProtobufMessage _graph = new();

    /// <summary>Appends a two-input operator and stores its right operand as a named constant in the graph.</summary>
    /// <param name="operation">The ONNX operator name, such as <c>Sub</c> or <c>MatMul</c>.</param>
    /// <param name="left">The graph input name or the result name returned by the preceding call.</param>
    /// <param name="constant">The name of the tensor that supplies the second input.</param>
    /// <param name="values">Row-major doubles. The writer converts them to the graph's precision.</param>
    /// <param name="shape">The tensor dimensions. Their product must equal the number of elements.</param>
    /// <param name="result">The name to give the node and its output.</param>
    /// <returns><paramref name="result"/>, ready to use as the next operator's left input.</returns>
    /// <remarks>For <c>P</c> features, the standardizer uses vectors of shape <c>[P]</c> that apply
    /// to each row. The slopes have shape <c>[P, 1]</c> so matrix multiplication keeps a column
    /// dimension even for a single prediction. Adding a one-element intercept preserves that shape.</remarks>
    public string Apply(string operation, string left, string constant, double[] values, ReadOnlySpan<long> shape,
        string result)
    {
        _graph.Add(1, new ProtobufMessage().Add(1, left).Add(1, constant).Add(2, result).Add(3, result).Add(4, operation));
        var tensor = new ProtobufMessage();
        foreach (var length in shape)
        {
            tensor.Add(1, length);
        }

        // GraphProto.initializer holds a TensorProto. Its name links this constant to the node above.
        _graph.Add(5, tensor.Add(2, ElementType(precision)).Add(8, constant).Add(9, Encode(values)));
        return result;
    }

    /// <summary>Finishes the graph and wraps it in an ONNX model. Call once after adding all operators.</summary>
    /// <param name="input">The name used as the first operator's left input.</param>
    /// <param name="inputColumns">The number of original features per row.</param>
    /// <param name="output">The name returned by the final operator.</param>
    /// <param name="outputColumns">The number of predictions per row, one for ridge regression.</param>
    /// <returns>The serialized model including the graph, format version and operator set.</returns>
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

    /// <summary>Describes a matrix without storing any rows. The shared symbol <c>N</c> gives the input
    /// and output the same variable batch size.</summary>
    /// <param name="name">The name used to connect the matrix to an operator.</param>
    /// <param name="columns">The fixed second dimension.</param>
    /// <param name="precision">The floating-point type of each element.</param>
    /// <returns>A <c>ValueInfoProto</c> with the name, element type and shape.</returns>
    internal static ProtobufMessage Matrix(string name, int columns, OnnxPrecision precision)
    {
        var shape = new ProtobufMessage()
            .Add(1, new ProtobufMessage().Add(2, "N"))
            .Add(1, new ProtobufMessage().Add(1, columns));
        var tensor = new ProtobufMessage().Add(1, ElementType(precision)).Add(2, shape);
        return new ProtobufMessage().Add(1, name).Add(2, new ProtobufMessage().Add(1, tensor));
    }

    // TensorProto.DataType assigns 1 to FLOAT and 11 to DOUBLE.
    private static int ElementType(OnnxPrecision precision) => precision == OnnxPrecision.Single ? 1 : 11;

    // TensorProto.raw_data stores these floating-point values in little-endian order on every machine.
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
