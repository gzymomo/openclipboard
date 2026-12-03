using System;
using OpenClipboard.App.Models;
using OpenClipboard.App.Services;
using Xunit;

namespace OpenClipboard.App.Tests;

public sealed class PasteSequenceServiceTests
{
    [Fact]
    public void RecordingKeepsCaptureOrderAndDuplicates()
    {
        var service = new PasteSequenceService();

        service.StartRecording();
        service.OnItemCaptured("a");
        service.OnItemCaptured("a");
        service.OnItemCaptured("b");
        service.FinishRecording();

        Assert.Equal(PasteSequenceState.Active, service.State);
        Assert.Equal(3, service.Count);
        Assert.Equal(1, service.Position);
        Assert.Equal("a", service.CurrentId);

        Assert.Equal(PasteSequenceStep.Advanced, service.Advance());
        Assert.Equal(2, service.Position);
        Assert.Equal("a", service.CurrentId);

        Assert.Equal(PasteSequenceStep.Advanced, service.Advance());
        Assert.Equal("b", service.CurrentId);

        Assert.Equal(PasteSequenceStep.Completed, service.Advance());
        Assert.Equal(PasteSequenceState.Idle, service.State);
        Assert.Null(service.CurrentId);
    }

    [Fact]
    public void SelectionIsOrderedByCreateTimeRatherThanSelectionOrder()
    {
        var service = new PasteSequenceService();
        var older = new ClipboardHistoryItem { Id = "older", CreateTime = new DateTime(2025, 1, 1) };
        var newer = new ClipboardHistoryItem { Id = "newer", CreateTime = new DateTime(2025, 1, 2) };

        service.StartFromItems(new[] { newer, older });

        Assert.Equal("older", service.CurrentId);
        Assert.Equal(PasteSequenceStep.Advanced, service.Advance());
        Assert.Equal("newer", service.CurrentId);
    }

    [Fact]
    public void ConsumedEntriesLeaveTheQueue()
    {
        var service = new PasteSequenceService();
        service.StartFromItems(new[]
        {
            new ClipboardHistoryItem { Id = "first" },
            new ClipboardHistoryItem { Id = "second" }
        });

        Assert.Equal(new[] { "first", "second" }, service.Ids);
        Assert.Null(service.LastTakenId);

        Assert.Equal(PasteSequenceStep.Advanced, service.Advance());
        Assert.Equal("first", service.LastTakenId);
        Assert.Equal(new[] { "second" }, service.Ids);
        Assert.Equal(2, service.Position);

        Assert.Equal(PasteSequenceStep.Completed, service.Advance());
        Assert.Equal("second", service.LastTakenId);
        Assert.Empty(service.Ids);
    }

    [Fact]
    public void EmptyRecordingStaysIdle()
    {
        var service = new PasteSequenceService();

        service.StartRecording();
        service.FinishRecording();

        Assert.Equal(PasteSequenceState.Idle, service.State);
        Assert.Equal(PasteSequenceStep.Noop, service.Advance());
    }

    [Fact]
    public void CancelClearsTheQueue()
    {
        var service = new PasteSequenceService();
        service.StartFromItems(new[] { new ClipboardHistoryItem { Id = "only" } });

        service.Cancel();

        Assert.Equal(PasteSequenceState.Idle, service.State);
        Assert.Equal(0, service.Count);
        Assert.Equal(PasteSequenceStep.Noop, service.Advance());
    }

    [Fact]
    public void CapturesOutsideRecordingAreIgnored()
    {
        var service = new PasteSequenceService();

        service.OnItemCaptured("ignored");
        service.StartRecording();
        service.FinishRecording();

        Assert.Equal(PasteSequenceState.Idle, service.State);
    }
}
