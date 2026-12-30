// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.MachineLearning;

// Has a type of its own so that validation can add the number of the fold. Callers catch an InvalidOperationException.
internal sealed class ModelClassesException() : InvalidOperationException(
    "The fitted model does not have the classes of its plan in the same order.")
{
    // The columns of the model would otherwise be read as other classes.
    internal static void ThrowIfDifferent(ClassLabels model, ClassLabels plan)
    {
        if (model != plan)
        {
            throw new ModelClassesException();
        }
    }
}
