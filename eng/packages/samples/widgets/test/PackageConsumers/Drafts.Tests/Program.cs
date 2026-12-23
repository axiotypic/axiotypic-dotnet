// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System;
using Axiotypic.Widgets.Drafts;

if (WidgetOrder.Describe("cog", 2) != "Order cog x2")
{
    throw new InvalidOperationException("The order changed.");
}
