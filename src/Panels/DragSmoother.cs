using System.Diagnostics;
using System.Numerics;

namespace GodanOverlay.Panels;

/// <summary>
/// 押したまま動かす操作の手ブレ補正。ゆっくり動かしているときほど強く均し、速く動かしているときは遅れないようにする（One Euro Filter）。
/// 位置はパネルのピクセル、しきい値はパネル上の実際の長さ（m）で扱う
/// </summary>
sealed class DragSmoother
{
    /// <summary>押した所からこれだけ動くまでは、動かしていないとみなす（クリックが小さなドラッグにならないように）</summary>
    public const float StartMeters = 0.004f;
    /// <summary>離す瞬間のブレとみなす移動量。これより大きければ、狙って動かしている途中</summary>
    const float ReleaseMeters = 0.012f;
    const float MinCutoffHz = 1.5f, CutoffPerSpeed = 30f, SpeedCutoffHz = 2f;

    readonly Queue<(long ms, Vector2 px)> _history = new();
    Vector2 _press, _pos, _lastRaw, _speed;
    bool _moving;
    float _startMeters;
    long _lastTicks;

    /// <summary>押した位置</summary>
    public Vector2 PressPx => _press;
    /// <summary>押した所から動かし始めたか</summary>
    public bool Moving => _moving;

    public void Start(Vector2 px, float startMeters = StartMeters)
    {
        _startMeters = startMeters;
        _press = _pos = _lastRaw = px;
        _speed = Vector2.Zero;
        _moving = false;
        _lastTicks = Stopwatch.GetTimestamp();
        _history.Clear();
        _history.Enqueue((Environment.TickCount64, px));
    }

    public Vector2 Move(Vector2 raw, float metersPerPx)
    {
        long ticks = Stopwatch.GetTimestamp();
        float dt = Math.Clamp((float)Stopwatch.GetElapsedTime(_lastTicks, ticks).TotalSeconds, 0.001f, 0.1f);
        _lastTicks = ticks;

        _speed += ((raw - _lastRaw) / dt - _speed) * Alpha(SpeedCutoffHz, dt);
        _lastRaw = raw;
        if (!_moving && Vector2.Distance(raw, _press) * metersPerPx >= _startMeters) _moving = true;
        if (_moving) _pos += (raw - _pos) * Alpha(MinCutoffHz + CutoffPerSpeed * _speed.Length() * metersPerPx, dt);

        long now = Environment.TickCount64;
        _history.Enqueue((now, _pos));
        while (_history.Count > 1 && _history.Peek().ms < now - 300) _history.Dequeue();
        return _pos;
    }

    /// <summary>離した位置。トリガーを戻すときも手が動くので、押すときと同じ時間だけ前の位置にする</summary>
    public Vector2 End(float metersPerPx)
    {
        long target = Environment.TickCount64 - App.Config.Input.PressStabilizeMs;
        var before = _pos;
        foreach (var (ms, px) in _history)
        {
            if (ms > target) break;
            before = px;
        }
        return Vector2.Distance(before, _pos) * metersPerPx <= ReleaseMeters ? before : _pos;
    }

    static float Alpha(float cutoffHz, float dt) => 1 - MathF.Exp(-2 * MathF.PI * cutoffHz * dt);
}
