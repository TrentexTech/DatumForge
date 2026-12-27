namespace DatumForge.App.Views;

internal sealed class CommandHistory
{
    private const int Capacity = 20;
    private readonly List<string> _entries = [];
    private int _index = -1;
    private string _draft = "";

    public IReadOnlyList<string> Entries => _entries;

    public void Remember(string input)
    {
        _index = -1;
        _draft = "";
        if (string.IsNullOrWhiteSpace(input) || input.AsSpan().IndexOfAny('\r', '\n') >= 0) return;
        _entries.Remove(input);
        _entries.Insert(0, input);
        if (_entries.Count > Capacity) _entries.RemoveAt(Capacity);
    }

    public string? Recall(string current, bool older)
    {
        SaveDraft(current);
        if (_entries.Count == 0 || !older && _index == -1) return null;
        _index = Math.Min(_index + (older ? 1 : -1), _entries.Count - 1);
        return _index == -1 ? _draft : _entries[_index];
    }

    public string Pick(string current, int index)
    {
        SaveDraft(current);
        _index = index;
        return _entries[index];
    }

    private void SaveDraft(string current)
    {
        if (_index >= 0 && current == _entries[_index]) return;
        _draft = current;
        _index = -1;
    }
}
