namespace Gokko.Core;

/// <summary>
/// 鳴っているパッドの音を足し合わせる（48kHz・ステレオ・float。±1に切り詰め）。UI のスレッドから Start/Stop、音の出力側のスレッドから Read を呼ぶ。
/// 同じパッドをもう一度鳴らすと、前の音は短く（約5ms）フェードアウトして止まる（プツッという音を防ぐ）。
/// </summary>
public sealed class PadMixer
{
    public const int FadeOutFrames = 240;
    public const int FadeInFrames = 96;

    private sealed class Voice
    {
        public int Id;
        public PadClip Clip = null!;
        public int Pos;
        public bool Loop;
        public float Gain;
        public int FadeInTotal = FadeInFrames;
        public int FadeInLeft = FadeInFrames;
        public int EndFade;
        public bool Stopping;
        public int FadeOutTotal = FadeOutFrames;
        public int FadeOutLeft;
    }

    private readonly List<Voice> _voices = new();
    private readonly object _lock = new();
    private double _masterDb;
    private long _lastReadTick;
    private string? _lastError;

    /// <summary>最後に <see cref="Read"/> が呼ばれた時刻（Environment.TickCount64）。出力が止まっていないかの監視用。</summary>
    public long LastReadTick => Interlocked.Read(ref _lastReadTick);

    /// <summary>音を作る側で起きた例外の内容（読み出すと消える）。</summary>
    public string? TakeError() => Interlocked.Exchange(ref _lastError, null);

    /// <summary>全体の音量（dB）。左端（<see cref="PadConfig.MinDb"/>）はミュート。</summary>
    public double MasterDb
    {
        get => Volatile.Read(ref _masterDb);
        set => Volatile.Write(ref _masterDb, value);
    }

    /// <summary>鳴らす。同じ id が鳴っていれば、そちらはフェードアウトさせて新しく頭から。</summary>
    /// <param name="fadeIn">頭のフェードイン（フレーム数）。</param>
    /// <param name="endFade">ループしないとき、曲の終わりにかけるフェードアウト（フレーム数。0＝なし）。</param>
    public void Start(int id, PadClip clip, bool loop, double volumeDb, int fadeIn = FadeInFrames, int endFade = 0)
    {
        if (clip.Frames == 0) return;
        lock (_lock)
        {
            foreach (var v in _voices) if (v.Id == id) BeginFadeOut(v, FadeOutFrames);
            var fade = Math.Max(1, fadeIn);
            _voices.Add(new Voice { Id = id, Clip = clip, Loop = loop, Gain = PadConfig.ToGain(volumeDb), FadeInTotal = fade, FadeInLeft = fade, EndFade = loop ? 0 : Math.Max(0, endFade) });
        }
    }

    public void Stop(int id, int fadeFrames = FadeOutFrames)
    {
        lock (_lock) foreach (var v in _voices) if (v.Id == id) BeginFadeOut(v, fadeFrames);
    }

    public void StopAll()
    {
        lock (_lock) foreach (var v in _voices) BeginFadeOut(v, FadeOutFrames);
    }

    /// <summary>フェードなしで、すべて即座に止める（「全停止」・設定の変更・異常時の最後の手段）。</summary>
    public void StopAllNow()
    {
        lock (_lock) _voices.Clear();
    }

    /// <summary>そのパッドの音だけ、フェードなしで即座に止める。</summary>
    public void StopNow(int id)
    {
        lock (_lock) _voices.RemoveAll(v => v.Id == id);
    }

    private static void BeginFadeOut(Voice v, int frames)
    {
        frames = Math.Max(1, frames);
        if (v.Stopping)
        {
            if (frames >= v.FadeOutLeft) return;   // もっと早く消える予定ならそのまま
            v.Gain *= (float)v.FadeOutLeft / v.FadeOutTotal;   // いまの大きさから短いフェードへ
        }
        v.Stopping = true;
        v.FadeOutTotal = frames;
        v.FadeOutLeft = frames;
    }

    public bool IsPlaying(int id)
    {
        lock (_lock) return _voices.Any(v => v.Id == id && !v.Stopping);
    }

    /// <summary>フェードアウト中も含めて、まだ音が残っているか。</summary>
    public bool IsAlive(int id)
    {
        lock (_lock) return _voices.Any(v => v.Id == id);
    }

    /// <summary>いま鳴っているパッドの進み具合（0〜1）。鳴っていなければ 0。</summary>
    public double Progress(int id)
    {
        lock (_lock)
        {
            var v = _voices.FirstOrDefault(x => x.Id == id && !x.Stopping);
            return v == null ? 0 : Math.Clamp((double)v.Pos / v.Clip.Frames, 0, 1);
        }
    }

    /// <summary>buffer の offset から count 個（L,R のインターリーブ）を埋める。無音でも必ず count 個ぶん返す。</summary>
    public int Read(float[] buffer, int offset, int count)
    {
        Interlocked.Exchange(ref _lastReadTick, Environment.TickCount64);
        Array.Clear(buffer, offset, count);
        var master = PadConfig.ToGain(MasterDb);
        if (!float.IsFinite(master)) master = 0f;
        var frames = count / 2;
        lock (_lock)
        {
            try
            {
            for (var vi = _voices.Count - 1; vi >= 0; vi--)
            {
                var v = _voices[vi];
                var pcm = v.Clip.Pcm;
                var done = false;
                for (var f = 0; f < frames; f++)
                {
                    if (v.Pos >= v.Clip.Frames)
                    {
                        if (v.Loop && !v.Stopping) v.Pos = 0;
                        else { done = true; break; }
                    }
                    var env = v.Gain * master;
                    if (v.FadeInLeft > 0) { env *= 1f - (float)v.FadeInLeft / v.FadeInTotal; v.FadeInLeft--; }
                    if (v.EndFade > 0 && v.Clip.Frames - v.Pos < v.EndFade) env *= (float)(v.Clip.Frames - v.Pos) / v.EndFade;
                    if (v.Stopping)
                    {
                        env *= (float)v.FadeOutLeft / v.FadeOutTotal;
                        v.FadeOutLeft--;
                    }
                    var o = offset + f * 2;
                    buffer[o] += pcm[v.Pos * 2] / 32768f * env;
                    buffer[o + 1] += pcm[v.Pos * 2 + 1] / 32768f * env;
                    v.Pos++;
                    if (v.Stopping && v.FadeOutLeft <= 0) { done = true; break; }
                }
                if (done) _voices.RemoveAt(vi);
            }
            }
            catch (Exception ex)
            {
                Interlocked.Exchange(ref _lastError, ex.GetType().Name + ": " + ex.Message);
                _voices.Clear();   // 音を出す側のスレッドで例外を出さない（出力が止まったままになるのを防ぐ）
                Array.Clear(buffer, offset, count);
            }
        }
        for (var i = 0; i < count; i++)
        {
            var s = buffer[offset + i];
            if (!float.IsFinite(s)) buffer[offset + i] = 0f;   // NaN・無限大はノイズ（ブーという音）の原因になる
            else if (s > 1f) buffer[offset + i] = 1f;
            else if (s < -1f) buffer[offset + i] = -1f;
        }
        return count;
    }
}
