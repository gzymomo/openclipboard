using System;
using System.Collections.Generic;
using System.Linq;
using OpenClipboard.App.Models;

namespace OpenClipboard.App.Services;

public enum PasteSequenceState
{
    Idle,
    Recording,
    Active
}

public enum PasteSequenceStep
{
    Noop,
    Advanced,
    Completed
}

/// <summary>
/// Keeps an in-memory, ordered queue of clipboard history entry IDs that are pasted
/// one by one. The contents always come from the history, so nothing is duplicated.
/// </summary>
public sealed class PasteSequenceService
{
    private readonly List<string> _ids = new();
    private int _totalCount;

    public PasteSequenceState State { get; private set; }

    public bool IsRecording => State == PasteSequenceState.Recording;

    public bool IsActive => State == PasteSequenceState.Active && _ids.Count > 0;

    public int Count => _ids.Count;

    /// <summary>IDs still waiting in the queue (consumed entries are removed).</summary>
    public IReadOnlyList<string> Ids => _ids;

    /// <summary>The item consumed by the last Ctrl+V, used to clear its selection.</summary>
    public string? LastTakenId { get; private set; }

    /// <summary>One-based position of the item currently waiting on the clipboard.</summary>
    public int Position => IsActive ? _totalCount - _ids.Count + 1 : 0;

    public string? CurrentId => IsActive ? _ids[0] : null;

    public event Action? StateChanged;

    public void StartRecording()
    {
        _ids.Clear();
        _totalCount = 0;
        LastTakenId = null;
        SetState(PasteSequenceState.Recording);
    }

    public void OnItemCaptured(string id)
    {
        if (!IsRecording)
        {
            return;
        }

        _ids.Add(id);
        _totalCount++;
        StateChanged?.Invoke();
    }

    public void FinishRecording()
    {
        if (!IsRecording)
        {
            return;
        }

        SetActive();
    }

    public void StartFromItems(IEnumerable<ClipboardHistoryItem> items)
    {
        _ids.Clear();
        _ids.AddRange(items
            .OrderBy(item => item.CreateTime)
            .ThenBy(item => item.Id, StringComparer.Ordinal)
            .Select(item => item.Id));
        LastTakenId = null;
        SetActive();
    }

    /// <summary>
    /// Called after the user pastes the item currently on the clipboard. Removes it
    /// from the queue, or completes the sequence when there is nothing left.
    /// </summary>
    public PasteSequenceStep Advance()
    {
        if (!IsActive)
        {
            return PasteSequenceStep.Noop;
        }

        LastTakenId = _ids[0];
        _ids.RemoveAt(0);
        if (_ids.Count == 0)
        {
            Reset();
            return PasteSequenceStep.Completed;
        }

        StateChanged?.Invoke();
        return PasteSequenceStep.Advanced;
    }

    public void Cancel() => Reset();

    private void SetActive()
    {
        _totalCount = _ids.Count;
        SetState(_ids.Count == 0 ? PasteSequenceState.Idle : PasteSequenceState.Active);
    }

    private void Reset()
    {
        _ids.Clear();
        _totalCount = 0;
        SetState(PasteSequenceState.Idle);
    }

    private void SetState(PasteSequenceState state)
    {
        if (State == state)
        {
            return;
        }

        State = state;
        StateChanged?.Invoke();
    }
}
