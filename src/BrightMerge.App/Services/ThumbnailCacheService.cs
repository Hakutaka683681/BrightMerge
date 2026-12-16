using System.Collections.Concurrent;
using System.Windows.Media.Imaging;
using BrightMerge.Core.Imaging;

namespace BrightMerge.App.Services;

/// <summary>
/// サムネイル画像を非同期でデコード・キャッシュし、UI の応答性を保ちます。
/// </summary>
public sealed class ThumbnailCacheService : IDisposable
{
    private const int ThumbnailMaxDimension = 140;
    private readonly ConcurrentDictionary<string, BitmapSource> _cache = new(StringComparer.OrdinalIgnoreCase);
    private readonly SemaphoreSlim _decodeThrottle = new(4, 4);
    private bool _disposed;

    public async Task<BitmapSource?> GetThumbnailAsync(
        string filePath,
        bool autoOrient,
        CancellationToken cancellationToken = default)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);

        if (_cache.TryGetValue(filePath, out var cached))
        {
            return cached;
        }

        await _decodeThrottle.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            if (_cache.TryGetValue(filePath, out cached))
            {
                return cached;
            }

            var buffer = await ImagePreviewLoader
                .LoadBgraAsync(filePath, autoOrient, ThumbnailMaxDimension, cancellationToken)
                .ConfigureAwait(false);

            var bitmap = WpfBitmapHelper.CreateFrozenBitmap(buffer.Width, buffer.Height, buffer.Pixels);
            _cache[filePath] = bitmap;
            return bitmap;
        }
        finally
        {
            _decodeThrottle.Release();
        }
    }

    public void Remove(string filePath) => _cache.TryRemove(filePath, out _);

    public void Clear() => _cache.Clear();

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _cache.Clear();
        _decodeThrottle.Dispose();
        _disposed = true;
    }
}
