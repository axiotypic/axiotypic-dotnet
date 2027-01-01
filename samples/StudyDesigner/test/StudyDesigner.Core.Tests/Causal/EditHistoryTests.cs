// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace StudyDesigner.Core.Causal;

public class EditHistoryTests
{
    [Fact]
    public void UndoAndRedo_GoThroughTheValues()
    {
        var history = new EditHistory<int>(1).Edit(2).Edit(3);

        Assert.Equal(2, history.Undo().Value);
        Assert.Equal(1, history.Undo().Undo().Value);
        Assert.False(history.Undo().Undo().CanUndo);
        Assert.Equal(3, history.Undo().Undo().Redo().Redo().Value);
        Assert.False(history.CanRedo);
        Assert.Same(history, history.Redo());
    }

    [Fact]
    public void OneAction_IsUndoneTogether()
    {
        var history = new EditHistory<int>(0).Edit(1, "drag").Edit(2, "drag").Edit(3, "drag").Finish().Edit(4, "drag").Edit(5, "type");

        Assert.Equal(4, history.Undo().Value);
        Assert.Equal(3, history.Undo().Undo().Value);
        Assert.Equal(0, history.Undo().Undo().Undo().Value);
    }

    [Fact]
    public void Edit_AfterUndo_DropsWhatWasUndone()
    {
        var history = new EditHistory<int>(1).Edit(2).Undo().Edit(3);

        Assert.False(history.CanRedo);
        Assert.Equal(1, history.Undo().Value);

        // An undo also ends the action, so the next edit with its name is a new one.
        Assert.Equal(1, new EditHistory<int>(0).Edit(1, "a").Edit(2).Undo().Edit(3, "a").Undo().Value);
    }

    [Fact]
    public void Cancel_TakesBackTheOpenActionOnly()
    {
        var history = new EditHistory<int>(0).Edit(1, "type").Edit(2, "type");

        Assert.Equal(0, history.Cancel("type").Value);
        Assert.False(history.Cancel("type").CanUndo);
        Assert.False(history.Cancel("type").CanRedo);
        Assert.Same(history, history.Cancel("drag"));
        Assert.Equal(2, history.Finish().Cancel("type").Value);
        Assert.Equal(3, history.Edit(3).Cancel("type").Value);
    }
}
