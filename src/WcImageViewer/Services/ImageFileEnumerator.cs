using System.IO;

namespace WcImageViewer.Services;

public static class ImageFileEnumerator
{
    private static readonly HashSet<string> Extensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ".jpg", ".jpeg", ".jpe", ".png", ".bmp", ".gif", ".tif", ".tiff", ".ico",
        ".webp", ".avif", ".heic", ".heif"
    };

    public static bool IsImage(string path) => Extensions.Contains(Path.GetExtension(path));

    /// <summary>
    /// Image entries in natural name order with size and last-write time taken from the directory listing itself.
    /// No per-file stat call is made, which matters on slow network shares.
    /// </summary>
    public static IReadOnlyList<ListSorter.ImageEntry> EnumerateEntries(string folder)
    {
        try
        {
            return new DirectoryInfo(folder).EnumerateFiles("*", new EnumerationOptions
            {
                IgnoreInaccessible = true,
                RecurseSubdirectories = false,
                MatchCasing = MatchCasing.CaseInsensitive,
                AttributesToSkip = FileAttributes.System
            })
            .Where(f => Extensions.Contains(f.Extension))
            .OrderBy(f => f.Name, NaturalStringComparer.Instance)
            .Select(f => new ListSorter.ImageEntry(f.FullName, f.Name, f.Length, f.LastWriteTimeUtc, f.Extension))
            .ToArray();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            return Array.Empty<ListSorter.ImageEntry>();
        }
    }
}
