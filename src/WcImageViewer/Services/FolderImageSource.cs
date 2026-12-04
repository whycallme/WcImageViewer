using System.IO;
using WcImageViewer.Models;

namespace WcImageViewer.Services;

public sealed class FolderImageSource : IImageSource
{
    private readonly ImageEntry[] _entries;

    private FolderImageSource(string displayName, string id, IEnumerable<ImageEntry> entries)
    {
        DisplayName = displayName;
        Id = id;
        _entries = entries.ToArray();
    }

    public string Id { get; }

    public string DisplayName { get; }

    public int Count => _entries.Length;

    public ImageEntry GetEntry(int index) => _entries[index];

    // Read the whole file once into memory. Decoding then never touches the network share again,
    // which avoids repeated slow SMB reads when the share is busy.
    public async Task<Stream> OpenEntryAsync(int index, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var path = _entries[index].Key;
        await using var file = new FileStream(
            path,
            FileMode.Open,
            FileAccess.Read,
            FileShare.ReadWrite | FileShare.Delete,
            1024 * 1024,
            FileOptions.Asynchronous | FileOptions.SequentialScan);
        var memory = new MemoryStream(checked((int)Math.Min(file.Length, int.MaxValue)));
        await file.CopyToAsync(memory, 1024 * 1024, cancellationToken).ConfigureAwait(false);
        memory.Position = 0;
        return memory;
    }

    public Func<Stream>? CreateReopenFactory(int index) => () => ImageLoader.OpenFile(_entries[index].Key);

    public string? GetFilePath(int index) => _entries[index].Key;

    public int IndexOf(string filePath)
    {
        for (var i = 0; i < _entries.Length; i++)
        {
            if (string.Equals(_entries[i].Key, filePath, StringComparison.OrdinalIgnoreCase))
            {
                return i;
            }
        }

        return -1;
    }

    public void Dispose()
    {
    }

    public static FolderImageSource Create(string folder)
    {
        // Size and date come from the directory listing (no per-file stat), and they are part of the
        // image cache key, so an edited file is reloaded.
        var entries = ImageFileEnumerator.EnumerateEntries(folder)
            .Select(e => new ImageEntry(e.Name, e.Path, e.Size, e.Modified));
        var name = Path.GetFileName(Path.TrimEndingDirectorySeparator(folder));
        return new FolderImageSource(
            string.IsNullOrEmpty(name) ? folder : name,
            Path.GetFullPath(folder),
            entries);
    }

    public static FolderImageSource CreateForFile(string file)
    {
        return new FolderImageSource(
            Path.GetFileName(file),
            Path.GetFullPath(file),
            new[] { CreateEntry(file) });
    }

    private static ImageEntry CreateEntry(string path)
    {
        long size = 0;
        DateTime? modified = null;

        try
        {
            var info = new FileInfo(path);
            size = info.Length;
            modified = info.LastWriteTimeUtc;
        }
        catch (IOException)
        {
        }
        catch (UnauthorizedAccessException)
        {
        }

        return new ImageEntry(Path.GetFileName(path), path, size, modified);
    }
}
