// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace StudyDesigner.Core.Pages;

/// <summary>A message above the results.</summary>
/// <param name="IsWarning">Whether something is wrong with the plan, and not only worth knowing.</param>
/// <param name="Title">The message in a few words.</param>
/// <param name="Message">The rest of it.</param>
/// <param name="Action">What a person can do.</param>
public sealed record StudyNotice(bool IsWarning, string Title, string Message, NoticeAction Action = NoticeAction.None);
