using System.Text.Json;
using DatumForge.Core.Models;

namespace DatumForge.Infrastructure.Persistence;

// Each tab owns a separate lease, even when two processes edit the same file.
public sealed class DrawingRecoveryStore(string settingsDirectory) : IDisposable
{
    private readonly string _directory = Path.Combine(settingsDirectory, "Temp");
    private readonly Dictionary<Guid, FileStream> _leases = [];
    private bool _disposed;
    public string? RecoveryNotice { get; private set; }

    private string DraftPath(Guid id) => Path.Combine(_directory, $"{id:N}.draft");

    private FileStream Acquire(Guid id)
    {
        Directory.CreateDirectory(_directory);
        var lease = new FileStream(DraftPath(id) + ".lock", FileMode.OpenOrCreate, FileAccess.ReadWrite,
            FileShare.None, 1, FileOptions.DeleteOnClose);
        _leases.Add(id, lease);
        return lease;
    }

    public async Task<IReadOnlyList<RecoveryCopy>> DiscoverAsync()
    {
        var recovered = new List<RecoveryCopy>();
        if (!Directory.Exists(_directory)) return recovered;
        foreach (var path in Directory.EnumerateFiles(_directory, "*.draft"))
        {
            if (_disposed) break;
            if (!Guid.TryParseExact(Path.GetFileNameWithoutExtension(path), "N", out var id) ||
                _leases.ContainsKey(id)) continue;
            try { Acquire(id); }
            catch (IOException) { continue; }
            try
            {
                await using var stream = File.OpenRead(path);
                using var json = await JsonDocument.ParseAsync(stream);
                if (json.RootElement.ValueKind != JsonValueKind.Object) throw new InvalidDataException();
                RecoveryCopy? copy;
                if (json.RootElement.TryGetProperty(nameof(RecoveryCopy.Snapshot), out _))
                    copy = json.Deserialize<RecoveryCopy>(RecoveryOptions);
                else
                {
                    // Legacy drafts were raw untitled drawings keyed by drawing ID.
                    var drawing = json.Deserialize<DrawingDocument>(RecoveryOptions);
                    if (drawing?.Id != id || drawing.ProjectId is not null) throw new InvalidDataException();
                    copy = new(id, "", File.GetLastWriteTimeUtc(path), new(null, [drawing]));
                }
                if (copy?.Key != id || copy.Snapshot is null || copy.SourcePath is null ||
                    (copy.SourcePath.Length > 0 && !Path.IsPathFullyQualified(copy.SourcePath)))
                    throw new InvalidDataException();
                copy.Snapshot.Validate();
                recovered.Add(copy);
            }
            catch (Exception exception) when (exception is JsonException or IOException or InvalidDataException or UnauthorizedAccessException)
            {
                Release(id);
                RecoveryNotice = $"Could not recover {Path.GetFileName(path)}. The file was preserved.";
            }
        }
        return recovered.OrderByDescending(c => c.SavedAtUtc).ToArray();
    }

    private static readonly JsonSerializerOptions RecoveryOptions = new() { PropertyNameCaseInsensitive = true };

    public async Task<IReadOnlyList<DrawingDocument>> RecoverAsync() =>
        (await DiscoverAsync()).Where(c => c.Snapshot.Project is null).Select(c => c.Snapshot.Drawings.Single()).ToArray();

    public Task WriteAsync(DrawingDocument drawing) =>
        WriteAsync(drawing.Id, "", new(null, [drawing]));

    public async Task WriteAsync(Guid id, string sourcePath, DocumentSnapshot document)
    {
        if (_disposed) return;
        if (!_leases.TryGetValue(id, out var lease)) lease = Acquire(id);
        // Capture the live model before yielding. Slow disk writes must not race edits.
        var snapshot = JsonSerializer.SerializeToUtf8Bytes(new RecoveryCopy(id, sourcePath, DateTimeOffset.UtcNow, document));
        var path = DraftPath(id);
        var pending = Path.Combine(_directory, $"{Guid.NewGuid():N}.tmp");
        try
        {
            await File.WriteAllBytesAsync(pending, snapshot);
            // Save or Discard may have released the drawing during the write.
            if (_leases.GetValueOrDefault(id) == lease) File.Move(pending, path, true);
        }
        finally { File.Delete(pending); }
    }

    public void Remove(Guid id)
    {
        if (!_leases.ContainsKey(id)) return;
        File.Delete(DraftPath(id));
        Release(id);
    }

    private void Release(Guid id)
    {
        if (_leases.Remove(id, out var lease)) lease.Dispose();
    }

    public void Dispose()
    {
        _disposed = true;
        foreach (var lease in _leases.Values) lease.Dispose();
        _leases.Clear();
    }
}
