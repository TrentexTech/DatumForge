using System.Text.Json;
using DatumForge.Core.Models;

namespace DatumForge.Infrastructure.Persistence;

// Each untitled drawing owns a separate lease so another running instance skips it.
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

    public async Task<IReadOnlyList<DrawingDocument>> RecoverAsync()
    {
        var recovered = new List<DrawingDocument>();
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
                var drawing = await JsonSerializer.DeserializeAsync<DrawingDocument>(stream, RecoveryOptions);
                if (drawing is null || drawing.Id != id || drawing.ProjectId is not null ||
                    drawing.FormatVersion > DrawingDocument.ExtendedPrecisionFormatVersion ||
                    drawing.Layers is not { Count: > 0 } || drawing.Layers.Any(layer => layer is null) ||
                    drawing.Entities is null || drawing.Entities.Any(entity => entity?.Points is null))
                    throw new InvalidDataException("Invalid temporary drawing.");
                ProjectStore.ValidateHatches(drawing);
                recovered.Add(drawing);
            }
            catch (Exception exception) when (exception is JsonException or IOException or InvalidDataException or UnauthorizedAccessException)
            {
                Release(id);
                RecoveryNotice = $"Could not recover {Path.GetFileName(path)}. The file was preserved.";
            }
        }
        return recovered;
    }

    private static readonly JsonSerializerOptions RecoveryOptions = new() { PropertyNameCaseInsensitive = true };

    public async Task WriteAsync(DrawingDocument drawing)
    {
        if (_disposed) return;
        var id = drawing.Id;
        if (!_leases.TryGetValue(id, out var lease)) lease = Acquire(id);
        // Capture the live model before yielding. Slow disk writes must not race edits.
        var snapshot = JsonSerializer.SerializeToUtf8Bytes(drawing);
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
        try { File.Delete(DraftPath(id)); }
        finally { Release(id); }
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
