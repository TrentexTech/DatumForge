using System.Text;

namespace DatumForge.Infrastructure.Persistence;

public static class CommandScriptFile
{
    public const string Extension = ".dfscript";
    private static readonly UTF8Encoding Utf8 = new(false, true);

    public static async Task<string> ReadAsync(string path)
    {
        var bytes = await File.ReadAllBytesAsync(path);
        var text = Utf8.GetString(bytes).TrimStart('\uFEFF');
        if (text.Contains('\0')) throw new InvalidDataException("Open a UTF-8 text script.");
        return text;
    }

    public static async Task SaveAsync(string path, string script)
    {
        if (!path.EndsWith(Extension, StringComparison.OrdinalIgnoreCase))
            throw new ArgumentException($"Choose a file name ending in {Extension}.");
        var temporary = Path.Combine(Path.GetDirectoryName(Path.GetFullPath(path))!, $"{Guid.NewGuid():N}.tmp");
        try
        {
            await File.WriteAllTextAsync(temporary, script, Utf8);
            File.Move(temporary, path, overwrite: true);
        }
        finally { File.Delete(temporary); }
    }
}
