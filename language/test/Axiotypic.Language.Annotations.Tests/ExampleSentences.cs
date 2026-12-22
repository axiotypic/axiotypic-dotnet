// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Language.Annotations;

internal static class ExampleSentences
{
    public static Sentence HeCanSwimAndMustPractiseEveryDay =>
        Sentence.FromConllu(ExampleSentenceDefinitions.HeCanSwimAndMustPractiseEveryDay);

    public static Sentence TheDogIsRunningAndTheHorseIsWalking =>
        Sentence.FromConllu(ExampleSentenceDefinitions.TheDogIsRunningAndTheHorseIsWalking);

    public static Sentence TheCakeWasEatenByTheChildren =>
        Sentence.FromConllu(ExampleSentenceDefinitions.TheCakeWasEatenByTheChildren);
}
