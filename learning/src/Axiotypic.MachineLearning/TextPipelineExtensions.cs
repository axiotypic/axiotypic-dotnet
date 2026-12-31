// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.MachineLearning;

/// <summary>Adds word weights to a pipeline for documents.</summary>
/// <remarks>Open <c>Axiotypic.MachineLearning</c> in F# to bring the extension into scope. If a function passes on the step,
/// give its parameter the type <see cref="WordWeighter"/>. Without a type, F# takes the parameter for a
/// <see cref="SparseScaler"/>.</remarks>
public static class TextPipelineExtensions
{
    // An ordinary overload would stop an F# function from compiling if it passes on a scaler without a type.

    /// <summary>Weights each word by how rare it is and scales each document to length 1.</summary>
    /// <remarks>The best penalty for the final model can be very different from the one for plain counts, so search for
    /// it again. A pipeline cannot also scale the columns, because that would undo the length of 1.</remarks>
    /// <param name="pipeline">The plan for counting the words.</param>
    /// <param name="transform">The step that learns the weights from the training documents.</param>
    /// <exception cref="ArgumentNullException">The pipeline or step is null.</exception>
    /// <exception cref="InvalidOperationException">The pipeline already scales the counts or weights the
    /// words.</exception>
    public static TextPipeline Then(this TextPipeline pipeline, WordWeighter transform)
    {
        ArgumentNullException.ThrowIfNull(pipeline);
        ArgumentNullException.ThrowIfNull(transform);
        return pipeline.WithWeights(transform);
    }
}
