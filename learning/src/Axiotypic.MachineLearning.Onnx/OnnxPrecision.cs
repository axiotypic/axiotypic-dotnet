// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.MachineLearning.Onnx;

/// <summary>The floating-point type of every input, constant and output of an exported graph.</summary>
public enum OnnxPrecision
{
    /// <summary>64 bits, the type that the pipeline itself uses.</summary>
    Double,

    /// <summary>32 bits. The export rounds the learned constants.</summary>
    Single,
}
