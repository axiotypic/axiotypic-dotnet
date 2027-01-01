// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace StudyDesigner.Core.Causal;

/// <summary>How serious a message is.</summary>
public enum NoticeLevel
{
    /// <summary>It says what to do first.</summary>
    Information,

    /// <summary>The analysis answers the question.</summary>
    Success,

    /// <summary>The analysis does not answer it.</summary>
    Problem,
}
