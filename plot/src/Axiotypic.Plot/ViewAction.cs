// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Plot;

/// <summary>An action that needs no pointer. An app chooses the key for each and passes it to <see cref="ViewState.Apply"/>.</summary>
/// <remarks>
/// Each action concerns the current panel, unless it says otherwise. An action that cannot go further leaves the view as it is.
/// </remarks>
public enum ViewAction
{
    /// <summary>Selects the next visible item of the layer, in the order of its rows. With no selection in the panel, selects the first.</summary>
    SelectNext,

    /// <summary>Selects the item before. With no selection in the panel, selects the first.</summary>
    SelectPrevious,

    /// <summary>Selects the first visible item of the layer.</summary>
    SelectFirst,

    /// <summary>Selects the last visible item of the layer.</summary>
    SelectLast,

    /// <summary>Selects the first visible item of the next layer that has one.</summary>
    SelectNextLayer,

    /// <summary>Selects the first visible item of the layer before that has one.</summary>
    SelectPreviousLayer,

    /// <summary>Clears the selection, in any panel.</summary>
    ClearSelection,

    /// <summary>Makes the next panel the current one and keeps the selection.</summary>
    NextPanel,

    /// <summary>Makes the panel before the current one and keeps the selection.</summary>
    PreviousPanel,

    /// <summary>Shows what is to the left, by a tenth of the plot area.</summary>
    PanLeft,

    /// <summary>Shows what is to the right, by a tenth of the plot area.</summary>
    PanRight,

    /// <summary>Shows what is above, by a tenth of the plot area.</summary>
    PanUp,

    /// <summary>Shows what is below, by a tenth of the plot area.</summary>
    PanDown,

    /// <summary>Makes everything 1.25 times as large around the middle of the plot area.</summary>
    ZoomIn,

    /// <summary>Undoes <see cref="ZoomIn"/>.</summary>
    ZoomOut,

    /// <summary>Restores the range of every axis in every panel and keeps the selection.</summary>
    Reset,
}
