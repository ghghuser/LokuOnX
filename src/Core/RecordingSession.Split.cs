namespace Recorder.Core;

/// <summary>RecordingSession のうち、分割（トラックの切り替え）の部分。</summary>
public sealed partial class RecordingSession
{
    private static readonly object FinalizeLock = new();

    /// <summary>1つのファイル（トラック）。</summary>
    private sealed class Track
    {
        public Track(int index, string tempPath, FfmpegEncoder encoder, TimeSpan start, DateTime time)
        {
            Index = index;
            TempPath = tempPath;
            Encoder = encoder;
            Start = start;
            Time = time;
        }

        public int Index { get; }
        public string TempPath { get; }
        public FfmpegEncoder Encoder { get; }
        public TimeSpan Start { get; set; }
        /// <summary>このファイルを始めた実際の時刻（ファイル名の {Date}/{Time} 用）。</summary>
        public DateTime Time { get; set; }
        public TimeSpan End { get; set; }
        public FinalizeResult? Result { get; set; }
        public string? Failure { get; set; }
        /// <summary>このファイルへ書いたPCMのバイト数（実際の音声の長さの確認用）。</summary>
        public long Bytes { get; set; }
        /// <summary>書き出し中にFFmpegが止まったが、新しいファイルで録音を続けた（失敗として扱わない）。</summary>
        public bool Recovered { get; set; }
    }

    // ---- FFmpeg が止まったときの継続 ----
    private const int MaxRecoveries = 3;                       // この回数を超えて短時間に続けて止まるときは、録音を止めて知らせる
    private static readonly TimeSpan RecoveryWindow = TimeSpan.FromMinutes(1);
    private readonly List<DateTime> _recoveries = new();

    /// <summary>いま書いているファイルのFFmpegが止まった（別スレッドから）。新しいファイルへ切り替えて録音を続ける。続けられなければ Error。</summary>
    private void OnCurrentFailed(Track failed, string msg)
    {
        if (_stopped) { Error?.Invoke(msg); return; }
        Task.Run(() =>
        {
            bool ok = false;
            lock (_splitLock)
            {
                if (_stopped || !ReferenceEquals(failed, _current)) return;   // 停止済み、またはすでに切り替わっている
                var now = DateTime.Now;
                _recoveries.RemoveAll(t => now - t > RecoveryWindow);
                if (_recoveries.Count < MaxRecoveries)
                {
                    _recoveries.Add(now);
                    ok = SwitchAfterFailure(failed);
                }
            }
            if (ok) Notice?.Invoke(Loc.Get("recordingsession.recovered"));
            else Error?.Invoke(msg);
        });
    }

    /// <summary>止まったファイルを閉じ、いまの位置から新しいファイルへ切り替える（_splitLock を持って呼ぶ）。</summary>
    private bool SwitchAfterFailure(Track failed)
    {
        failed.Recovered = true;
        var pos = _filler.Position;
        var ready = _pending;   // 自動分割の準備済みがあればそれを使う
        if (ready != null && _filler.CancelCut())
        {
            ready.Start = Splitter.Floor(pos);
            ready.Time = DateTime.Now;
            _filler.CutNow(() => Swap(ready, pos));
            return true;
        }
        var next = Prepare(pos, DateTime.Now);
        if (next == null) { failed.Recovered = false; return false; }
        _filler.CutNow(() => Swap(next, pos));
        return true;
    }

    // ---- 分割 ----
    private volatile Track? _pending;   // 準備済みで、切り替えを待っている次のトラック

    /// <summary>手動で分割する。途切れずに次のファイルへ移る。直前の分割から1秒未満なら何もしない。UIスレッドを止めないよう Task.Run 経由で呼ぶこと。</summary>
    public bool Split()
    {
        lock (_splitLock)
        {
            if (_stopped) return false;
            // 実際に書き込んだ位置で分ける（音源の出力は壁時計より少し遅れるため。名前の時間と音声の長さが一致する）
            var now = _filler.Position;
            if (now - _splitter.TrackStart < TimeSpan.FromSeconds(1)) return false;
            // 自動分割の準備中（境界の1秒前から）なら、その準備済みのファイルを手動分割にそのまま使う（捨てない）
            var ready = _pending;
            if (ready != null && _filler.CancelCut())
            {
                ready.Start = Splitter.Floor(now);
                ready.Time = DateTime.Now;
                _filler.CutNow(() => Swap(ready, now));
                return true;
            }
            var next = Prepare(now, DateTime.Now);
            if (next == null) return false;
            _filler.CutNow(() => Swap(next, now));
            return true;
        }
    }

    /// <summary>自動分割の準備（Tick から。境界の1秒前から）。次のFFmpegを先に起動し、境界ちょうどのフレームで切り替わるよう予約する。</summary>
    private void PrepareAuto(TimeSpan now)
    {
        lock (_splitLock)
        {
            if (_stopped || _pending != null) return;
            var boundary = _splitter.NextSplitAt;
            var wall = DateTime.Now + (boundary - now);   // 境界の実時刻（ファイル名の {Date}/{Time} 用）
            var next = Prepare(boundary, wall);
            if (next == null) { _splitter.Retry(now); return; }
            _pending = next;
            _filler.ScheduleCut(_filler.FramesFor(boundary), () => Swap(next, boundary));
        }
    }

    /// <summary>次のトラックを作ってFFmpegを起動する（起動中の音は標準入力のパイプに溜まる）。</summary>
    private Track? Prepare(TimeSpan boundary, DateTime wall)
    {
        Track? next = null;
        try
        {
            next = NewTrack(_current.Index + 1, Splitter.Floor(boundary), wall);
            _tracks.Add(next);
            next.Encoder.Start();
            return next;
        }
        catch (Exception ex)
        {
            if (next != null)
            {
                _tracks.Remove(next);
                next.Encoder.Dispose();
            }
            Notice?.Invoke((Loc.Get("recordingsession.split.s01") + " ") + ex.Message);
            return null;
        }
    }

    /// <summary>切り替え（SilenceFiller のロック内で呼ばれる）。前のファイルを閉じる作業は別タスクへ。</summary>
    private void Swap(Track next, TimeSpan boundary)
    {
        Track old;
        lock (_sinkLock)
        {
            old = _current;
            old.End = Splitter.Floor(boundary);
            _current = next;
        }
        _splitter.Rolled(boundary);
        _pending = null;
        var task = Task.Run(() => Close(old, announce: true));
        lock (_closing) _closing.Add(task);
    }

    /// <summary>切り替え待ちの次のトラックを捨てる（停止時・手動分割時）。_splitLock を持って呼ぶ。</summary>
    private void CancelPending()
    {
        var p = _pending;
        if (p == null) return;
        if (!_filler.CancelCut()) return;   // すでに切り替わっていた
        _pending = null;
        _tracks.Remove(p);
        try { p.Encoder.Abort(); } catch (Exception) { }
        if (!TryDelete(p.TempPath, 10)) _abandoned.Add(p.TempPath);   // 消せなければ停止時にもう一度試す
    }

    private readonly List<string> _abandoned = new();

    /// <summary>FFmpegがファイルを放すまで少し待ちながら消す（消し損ねると _rec_ のファイルが残る）。</summary>
    private static bool TryDelete(string path, int tries)
    {
        for (int i = 0; i < tries; i++)
        {
            try { if (File.Exists(path)) File.Delete(path); return true; }
            catch (Exception) { Thread.Sleep(150); }
        }
        return !File.Exists(path);
    }

    /// <summary>トラックのFFmpegを終わらせ、最終名へ確定する。</summary>
    private void Close(Track t, bool announce)
    {
        try
        {
            t.Encoder.Finish();
            t.Failure = t.Encoder.Failure;
            // 名前の確定は1つずつ（同名の取り合いを避ける）
            lock (FinalizeLock)
                t.Result = _plan.FinishTrack(t.TempPath, t.Index, t.Time, t.Start, t.End, _ffmpeg);
            if ((t.Failure == null || t.Recovered) && File.Exists(t.Result.Path)) Saved?.Invoke(t.Result.Path);
            if (announce && t.Failure == null)
            {
                var msg = (Loc.Get("recordingsession.split.s02") + " ") + t.Result.Path + Loc.Get("recordingsession.split.s03", (SecondsOf(t)).ToString("0.00"));
                if (t.Result.Warning != null) msg += (Loc.Get("recordingsession.split.s04") + " ") + t.Result.Warning + "）";
                Notice?.Invoke(msg);
            }
        }
        catch (Exception ex)
        {
            t.Failure ??= ex.Message;
        }
        finally
        {
            t.Encoder.Dispose();
        }
    }
}
