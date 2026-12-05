namespace NotWin.Core;

/// <summary>
/// One Quick Notes checklist item (2026-12-05): a stable <paramref name="Id"/>, the <paramref name="Text"/>, and
/// <paramref name="Done"/> (the status dot — red when open, dim when done). Shared by the notch's Notes tile and the
/// desktop Notes widget. The text is never logged.
/// </summary>
public sealed record NoteItem(string Id, string Text, bool Done);
