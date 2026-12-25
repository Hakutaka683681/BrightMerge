namespace BrightMerge.Core.Models;

/// <summary>
/// 彗星モード（フェード合成）における軌跡の減衰方向を表します。
/// </summary>
public enum CometFadeDirection
{
    /// <summary>先頭コマから末尾コマにかけて徐々に明るくします（標準の彗星表現）。</summary>
    TailToHead,

    /// <summary>先頭コマを最も明るくし、末尾コマにかけて徐々に減衰させます（逆彗星表現）。</summary>
    HeadToTail,

    /// <summary>中央コマを最も明るくし、先頭・末尾の両端へ向かって減衰させます。</summary>
    BothEnds
}

/// <summary>
/// 比較明合成時に星の軌跡の先端から尾にかけて滑らかに減衰させる彗星モード（フェード合成）の設定です。
/// </summary>
public sealed class CometOptions
{
    /// <summary>最小の減衰率（フェード強度）。</summary>
    public const float MinStrength = 0.10f;

    /// <summary>最大の減衰率（フェード強度）。</summary>
    public const float MaxStrength = 1.00f;

    /// <summary>既定の減衰率（フェード強度）。</summary>
    public const float DefaultStrength = 0.85f;

    /// <summary>最小の減衰カーブ指数。</summary>
    public const float MinCurve = 0.50f;

    /// <summary>最大の減衰カーブ指数。</summary>
    public const float MaxCurve = 3.00f;

    /// <summary>既定の減衰カーブ指数。</summary>
    public const float DefaultCurve = 1.50f;

    /// <summary>彗星モード（フェード合成）を有効にするかどうか。</summary>
    public bool Enabled { get; set; }

    /// <summary>軌跡のフェード方向（既定値：先頭→末尾へ明るく）。</summary>
    public CometFadeDirection Direction { get; set; } = CometFadeDirection.TailToHead;

    /// <summary>減衰率（0.10〜1.00）。値が大きいほど尾側が暗くなります。</summary>
    public float FadeStrength { get; set; } = DefaultStrength;

    /// <summary>尾の減衰カーブ（0.50〜3.00）。値が大きいほど先端が際立ち尾が素早く淡くなります。</summary>
    public float FadeCurve { get; set; } = DefaultCurve;

    /// <summary>
    /// パラメータを有効な境界内へ正規化します。
    /// </summary>
    public void Normalize()
    {
        if (!Enum.IsDefined(Direction))
        {
            Direction = CometFadeDirection.TailToHead;
        }

        if (float.IsNaN(FadeStrength) || float.IsInfinity(FadeStrength))
        {
            FadeStrength = DefaultStrength;
        }
        else
        {
            FadeStrength = Math.Clamp(FadeStrength, MinStrength, MaxStrength);
        }

        if (float.IsNaN(FadeCurve) || float.IsInfinity(FadeCurve))
        {
            FadeCurve = DefaultCurve;
        }
        else
        {
            FadeCurve = Math.Clamp(FadeCurve, MinCurve, MaxCurve);
        }
    }

    /// <summary>
    /// 現在の設定値を正規化して複製します。
    /// </summary>
    public CometOptions Clone()
    {
        var copy = new CometOptions
        {
            Enabled = Enabled,
            Direction = Direction,
            FadeStrength = FadeStrength,
            FadeCurve = FadeCurve
        };
        copy.Normalize();
        return copy;
    }

    /// <summary>
    /// 指定されたフレーム位置に対する輝度重み係数（0.0〜1.0）を計算します。
    /// 静止背景・前景の明るさを維持するため、いずれの方向・枚数でも最大重みは常に 1.0 になります。
    /// </summary>
    /// <param name="frameIndex">有効フレーム内の 0 始まりインデックス。</param>
    /// <param name="totalFrames">有効フレームの総枚数。</param>
    public float ComputeFrameWeight(int frameIndex, int totalFrames)
    {
        if (!Enabled || totalFrames <= 1)
        {
            return 1.0f;
        }

        var clampedIndex = Math.Clamp(frameIndex, 0, totalFrames - 1);
        var direction = Enum.IsDefined(Direction) ? Direction : CometFadeDirection.TailToHead;
        var strength = float.IsNaN(FadeStrength) || float.IsInfinity(FadeStrength)
            ? DefaultStrength
            : Math.Clamp(FadeStrength, MinStrength, MaxStrength);
        var curve = float.IsNaN(FadeCurve) || float.IsInfinity(FadeCurve)
            ? DefaultCurve
            : Math.Clamp(FadeCurve, MinCurve, MaxCurve);

        float u;
        switch (direction)
        {
            case CometFadeDirection.TailToHead:
                u = (float)clampedIndex / (totalFrames - 1);
                break;

            case CometFadeDirection.HeadToTail:
                u = 1.0f - (float)clampedIndex / (totalFrames - 1);
                break;

            case CometFadeDirection.BothEnds:
                if (totalFrames <= 2)
                {
                    return 1.0f;
                }

                if (totalFrames % 2 == 1)
                {
                    var center = (totalFrames - 1) / 2;
                    u = 1.0f - (float)Math.Abs(clampedIndex - center) / center;
                }
                else
                {
                    var leftCenter = totalFrames / 2 - 1;
                    var rightCenter = totalFrames / 2;
                    var dist = clampedIndex < leftCenter
                        ? leftCenter - clampedIndex
                        : (clampedIndex > rightCenter ? clampedIndex - rightCenter : 0);
                    u = 1.0f - (float)dist / leftCenter;
                }
                break;

            default:
                return 1.0f;
        }

        var shaped = u <= 0.0f ? 0.0f : (u >= 1.0f ? 1.0f : MathF.Pow(u, curve));
        return Math.Clamp((1.0f - strength) + strength * shaped, 0.0f, 1.0f);
    }
}
