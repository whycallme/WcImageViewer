using System.IO;
using System.Windows.Media.Imaging;

namespace WcImageViewer.Services;

public sealed record ThumbnailFile(string Path, long Size, long MtimeTicks);

public readonly record struct ThumbnailState(long Size, long MtimeTicks, int Width, int Height, bool HasThumbnail);

/// <summary>
/// Builds thumbnails for one folder in the background. Each result is written to the disk cache
/// as soon as it is ready. The builder is process-wide: it keeps running when the list window is
/// closed (for example when a file is opened in the viewer), and it only stops when another folder
/// is selected or the app exits.
/// </summary>
public sealed class ThumbnailBuilder
{
    private const int Parallelism = 3;

    public static ThumbnailBuilder Shared { get; } = new();

    private readonly ThumbnailDiskCache _disk = ThumbnailDiskCache.Shared;
    private readonly object _gate = new();
    private readonly Dictionary<string, ThumbnailState> _states = new(StringComparer.OrdinalIgnoreCase);
    private CancellationTokenSource? _cts;
    private Task? _job;
    private string? _folder;
    private IReadOnlyList<ThumbnailFile> _files = Array.Empty<ThumbnailFile>();

    /// <summary>Raised on a worker thread whenever an item finishes or the folder changes.</summary>
    public event Action? Changed;

    public void SetFolder(string folder, IReadOnlyList<ThumbnailFile> files)
    {
        lock (_gate)
        {
            if (_job is { IsCompleted: false } && _folder is not null &&
                string.Equals(_folder, folder, StringComparison.OrdinalIgnoreCase) &&
                _files.SequenceEqual(files))
            {
                return; // this folder is already being processed with the same files
            }

            _cts?.Cancel();
            _cts = new CancellationTokenSource();
            _folder = folder;
            _files = files;
            _states.Clear();
            var token = _cts.Token;
            _job = Task.Run(() => PrepareAndRunAsync(folder, files, token));
        }

        Changed?.Invoke();
    }

    // The disk lookup happens here, not on the UI thread that calls SetFolder.
    private async Task PrepareAndRunAsync(string folder, IReadOnlyList<ThumbnailFile> files, CancellationToken token)
    {
        var known = _disk.LoadFolderInfos(folder);
        if (files.Count > 0)
        {
            // An empty listing may just mean the folder is unreachable, so only prune when files exist.
            var present = new HashSet<string>(files.Select(f => f.Path), StringComparer.OrdinalIgnoreCase);
            var gone = known.Keys.Where(path => !present.Contains(path)).ToList();
            if (gone.Count > 0)
            {
                _disk.Delete(gone);
            }
        }

        var pending = new List<ThumbnailFile>();
        lock (_gate)
        {
            if (token.IsCancellationRequested)
            {
                return;
            }

            foreach (var file in files)
            {
                if (known.TryGetValue(file.Path, out var info) &&
                    info.Size == file.Size && info.MtimeTicks == file.MtimeTicks)
                {
                    _states[file.Path] = new ThumbnailState(file.Size, file.MtimeTicks, info.Width, info.Height, info.HasThumbnail);
                }
                else
                {
                    pending.Add(file);
                }
            }
        }

        Changed?.Invoke();
        await RunAsync(pending, token).ConfigureAwait(false);
    }

    public bool TryGetState(string path, out ThumbnailState state)
    {
        lock (_gate)
        {
            return _states.TryGetValue(path, out state);
        }
    }

    /// <summary>Loads a finished thumbnail from disk. Returns null while the item is still pending.</summary>
    public async Task<BitmapSource?> GetThumbnailAsync(string path, CancellationToken ct)
    {
        ThumbnailState state;
        lock (_gate)
        {
            if (!_states.TryGetValue(path, out state) || !state.HasThumbnail)
            {
                return null;
            }
        }

        return await Task.Run<BitmapSource?>(() =>
        {
            var stored = _disk.Get(path, state.Size, state.MtimeTicks);
            return stored is null ? null : ThumbnailDiskCache.DecodeJpeg(stored.Data);
        }, ct).ConfigureAwait(false);
    }

    private async Task RunAsync(List<ThumbnailFile> pending, CancellationToken token)
    {
        using var gate = new SemaphoreSlim(Parallelism);
        var tasks = new List<Task>(pending.Count);
        foreach (var file in pending)
        {
            var current = file;
            tasks.Add(Task.Run(async () =>
            {
                try
                {
                    await gate.WaitAsync(token).ConfigureAwait(false);
                }
                catch (OperationCanceledException)
                {
                    return;
                }

                try
                {
                    if (!token.IsCancellationRequested)
                    {
                        ProcessOne(current, token);
                    }
                }
                finally
                {
                    gate.Release();
                }
            }));
        }

        try
        {
            await Task.WhenAll(tasks).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is OperationCanceledException)
        {
        }

        _disk.Trim();
    }

    private void ProcessOne(ThumbnailFile file, CancellationToken token)
    {
        var width = 0;
        var height = 0;
        byte[] jpeg = Array.Empty<byte>();
        var persist = true;

        try
        {
            using var stream = new MemoryStream(File.ReadAllBytes(file.Path), writable: false);
            var (thumb, w, h) = ImageLoader.LoadThumbnailWithSize(stream, ThumbnailDiskCache.CacheSide, token);
            width = w;
            height = h;
            jpeg = ThumbnailDiskCache.EncodeJpeg(thumb);
        }
        catch (OperationCanceledException)
        {
            return;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Read failure (share offline, locked file): shown without a thumbnail now, retried next time.
            persist = false;
        }
        catch (Exception)
        {
            // Undecodable file: stored as a row without data, so it is not decoded again until it changes.
        }

        if (persist)
        {
            _disk.Put(file.Path, file.Size, file.MtimeTicks, width, height, jpeg);
        }

        lock (_gate)
        {
            if (!token.IsCancellationRequested)
            {
                _states[file.Path] = new ThumbnailState(file.Size, file.MtimeTicks, width, height, jpeg.Length > 0);
            }
        }

        Changed?.Invoke();
    }
}
