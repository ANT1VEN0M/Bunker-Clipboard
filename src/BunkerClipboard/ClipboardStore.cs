using System.IO;
using System.Text.Json;

namespace BunkerClipboard;

public sealed class ClipboardStore
{
    private const int MaxUnpinned = 200;
    private const int MaxTextLength = 200_000;
    private static readonly JsonSerializerOptions JsonOptions = new() { WriteIndented = true };

    private readonly string _path;
    private readonly List<ClipboardEntry> _entries = new();

    public ClipboardStore()
    {
        var directory = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
            "BunkerClipboard"
        );
        Directory.CreateDirectory(directory);
        _path = Path.Combine(directory, "history.json");
        Load();
    }

    public IReadOnlyList<ClipboardEntry> Entries => _entries;

    private void Load()
    {
        if (!File.Exists(_path)) return;
        try
        {
            var items = JsonSerializer.Deserialize<List<ClipboardEntry>>(File.ReadAllText(_path), JsonOptions);
            if (items != null) _entries.AddRange(items);
        }
        catch
        {
            // Keep the damaged file aside instead of silently overwriting it on next save.
            try
            {
                var backup = _path + ".corrupt-" + DateTime.Now.ToString("yyyyMMdd-HHmmss");
                File.Copy(_path, backup, overwrite: true);
            }
            catch
            {
                // Backup is best-effort.
            }
        }
    }

    public void Save()
    {
        try
        {
            var json = JsonSerializer.Serialize(_entries, JsonOptions);
            var tempPath = _path + ".tmp";
            File.WriteAllText(tempPath, json);
            File.Move(tempPath, _path, overwrite: true);
        }
        catch
        {
            // History stays in memory even if saving is temporarily unavailable.
        }
    }

    public ClipboardEntry? Add(string text)
    {
        if (string.IsNullOrWhiteSpace(text)) return null;
        if (text.Length > MaxTextLength) text = text[..MaxTextLength];

        var existing = _entries.FirstOrDefault(entry => entry.Text == text);
        if (existing != null)
        {
            existing.CreatedAt = DateTime.Now;
            _entries.Remove(existing);
            _entries.Insert(0, existing);
            Trim();
            Save();
            return existing;
        }

        var created = new ClipboardEntry { Text = text };
        _entries.Insert(0, created);
        Trim();
        Save();
        return created;
    }

    private void Trim()
    {
        var unpinned = _entries.Where(entry => !entry.Pinned).ToList();
        if (unpinned.Count <= MaxUnpinned) return;
        foreach (var old in unpinned.Skip(MaxUnpinned).ToList())
        {
            _entries.Remove(old);
        }
    }

    public void TogglePin(ClipboardEntry entry)
    {
        entry.Pinned = !entry.Pinned;
        Save();
    }

    public void Remove(ClipboardEntry entry)
    {
        _entries.Remove(entry);
        Save();
    }

    public void ClearAll()
    {
        _entries.Clear();
        Save();
    }
}
