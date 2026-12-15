namespace BrightMerge.Core.Imaging;

/// <summary>
/// 高階調（32bit 浮動小数点 RGB）の合成バッファおよび関連メタデータを保持する結果オブジェクトです。
/// </summary>
public sealed class CompositeResult : ICompositeResult
{
    private float[] _rgbBuffer;
    private byte[]? _referenceExifBytes;
    private bool _disposed;

    /// <summary>
    /// 合成結果の各データを指定して初期化します。
    /// </summary>
    public CompositeResult(
        int width,
        int height,
        int mergedFrameCount,
        IReadOnlyList<string> skippedFiles,
        string? referenceFramePath,
        float[] rgbBuffer,
        byte[]? referenceExifBytes)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(width);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(height);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(mergedFrameCount);
        ArgumentNullException.ThrowIfNull(skippedFiles);
        ArgumentNullException.ThrowIfNull(rgbBuffer);

        var expectedLength = checked(width * height * 3);
        if (rgbBuffer.Length != expectedLength)
        {
            throw new ArgumentException(
                $"RGB バッファ長が画像寸法と一致しません（期待値: {expectedLength}, 実際: {rgbBuffer.Length}）。",
                nameof(rgbBuffer));
        }

        Width = width;
        Height = height;
        MergedFrameCount = mergedFrameCount;
        SkippedFiles = skippedFiles;
        ReferenceFramePath = referenceFramePath;
        _rgbBuffer = rgbBuffer;
        _referenceExifBytes = referenceExifBytes;
    }

    /// <inheritdoc />
    public int Width { get; }

    /// <inheritdoc />
    public int Height { get; }

    /// <inheritdoc />
    public int MergedFrameCount { get; }

    /// <inheritdoc />
    public IReadOnlyList<string> SkippedFiles { get; }

    /// <inheritdoc />
    public string? ReferenceFramePath { get; }

    /// <summary>
    /// 正規化済み（0.0f〜1.0f）インターリーブ RGB バッファへの読み取り専用ビュー。
    /// </summary>
    public ReadOnlyMemory<float> RgbBuffer
    {
        get
        {
            ThrowIfDisposed();
            return _rgbBuffer;
        }
    }

    /// <summary>基準フレームから抽出された生 EXIF プロファイルバイト列。</summary>
    public byte[]? ReferenceExifBytes
    {
        get
        {
            ThrowIfDisposed();
            return _referenceExifBytes;
        }
    }

    /// <summary>
    /// WPF プレビュー表示向けの 32bit BGRA（B, G, R, A）バイト配列へ変換します。
    /// </summary>
    public byte[] ToBgra32Bytes()
    {
        ThrowIfDisposed();

        var width = Width;
        var height = Height;
        var src = _rgbBuffer;
        var dst = new byte[checked(width * height * 4)];

        Parallel.For(0, height, y =>
        {
            var srcRow = y * width * 3;
            var dstRow = y * width * 4;
            for (var x = 0; x < width; x++)
            {
                var si = srcRow + x * 3;
                var di = dstRow + x * 4;

                dst[di] = FloatToByte(src[si + 2]);     // B
                dst[di + 1] = FloatToByte(src[si + 1]); // G
                dst[di + 2] = FloatToByte(src[si]);     // R
                dst[di + 3] = 255;                      // A
            }
        });

        return dst;
    }

    /// <summary>
    /// 16bit 書き出し向けのインターリーブ RGB（0〜65535）配列へ変換します。
    /// </summary>
    public ushort[] ToRgb16Array()
    {
        ThrowIfDisposed();

        var width = Width;
        var height = Height;
        var src = _rgbBuffer;
        var dst = new ushort[src.Length];

        Parallel.For(0, height, y =>
        {
            var rowStart = y * width * 3;
            var rowEnd = rowStart + width * 3;
            for (var i = rowStart; i < rowEnd; i++)
            {
                dst[i] = FloatToUInt16(src[i]);
            }
        });

        return dst;
    }

    /// <inheritdoc />
    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _rgbBuffer = [];
        _referenceExifBytes = null;
        _disposed = true;
    }

    private void ThrowIfDisposed()
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
    }

    private static byte FloatToByte(float value)
    {
        var clamped = Math.Clamp(value, 0.0f, 1.0f);
        return (byte)(clamped * 255.0f + 0.5f);
    }

    private static ushort FloatToUInt16(float value)
    {
        var clamped = Math.Clamp(value, 0.0f, 1.0f);
        return (ushort)(clamped * 65535.0f + 0.5f);
    }
}
