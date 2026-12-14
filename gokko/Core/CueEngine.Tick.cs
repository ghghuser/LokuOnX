namespace Gokko.Core;

/// <summary>キューシートの進行の毎回の処理（条件の判定・切り替え・ランダムの次の曲・先読み）。</summary>
public sealed partial class CueEngine
{
    public void Tick(DateTime now)
    {
        Maintain();
        if (Running)
        {
            if (_pending == null)
            {
                var next = NextRow();
                if (next != null && IsDue(next, now)) Fire(next, false);
                else if (next == null && _plays.Count == 0) Running = false;
            }
            if (_pending != null) TryStart(now);
        }
        Preload();
    }

    private bool IsDue(CueRow row, DateTime now) => row.Trigger switch
    {
        CueTrigger.Manual => false,
        CueTrigger.AfterPrev => _currentPlay == null || !_plays.Contains(_currentPlay),
        _ => DueAt(row) is { } at && now >= at,
    };

    /// <summary>鳴らす予定にする（実際に鳴るのは、読み込みと「前の終了待ち」のあと）。</summary>
    private void Fire(CueRow row, bool force)
    {
        var choice = _preview != null && _preview.RowId == row.Id && _preview.ListName == row.ListName ? _preview : NewChoice(row);
        _preview = null;
        choice.Force = force;
        _pending = choice;
    }

    private Choice NewChoice(CueRow row)
    {
        var c = new Choice { RowId = row.Id, ListName = row.ListName };
        if (row.Kind != CueKind.Random) return c;
        c.Shuffle = new CueShuffle(_listFiles(row.ListName), _random, row.Sequential);
        c.File = c.Shuffle.Next();
        return c;
    }

    private void TryStart(DateTime now)
    {
        var c = _pending!;
        var row = _sheet.Find(c.RowId);
        if (row == null || !row.Playable) { _pending = null; return; }
        if (row.Kind == CueKind.Random && c.Shuffle == null) { c = NewChoice(row); c.Force = _pending!.Force; _pending = c; }
        var file = row.Kind == CueKind.Random ? c.File ?? "" : row.FilePath;
        if (file.Length == 0) { Fail(row, "", "", now); return; }
        var state = _cache.Get(file, out var clip, out var error);
        c.Loading = state == CueClipState.Loading;
        if (c.Loading) return;
        if (state == CueClipState.Failed)
        {
            // ランダム: 読めない曲は飛ばして別の曲へ。全部だめなら行ごと失敗
            if (row.Kind == CueKind.Random && c.Shuffle != null && ++c.Failures < c.Shuffle.Count)
            {
                Failed?.Invoke(new CueFailure(row.Id, file, error));
                c.File = c.Shuffle.Next();
                return;
            }
            Fail(row, file, error, now);
            return;
        }
        if (row.Overlap == CueOverlap.Wait && !c.Force && _plays.Count > 0)
        {
            foreach (var p in _plays.Where(p => !p.Stopping && Endless(p)).ToList()) FadeOut(p);   // 終わらない行は消してから
            return;
        }
        if (row.Overlap != CueOverlap.Mix) FadeAll();
        var play = new Play { Row = row, Shuffle = row.Kind == CueKind.Random ? c.Shuffle : null };
        StartVoice(play, file, clip!, row);
        _plays.Add(play);
        _currentPlay = play;
        _currentId = row.Id;
        _currentIndex = _sheet.IndexOf(row.Id);
        _currentStart = now;
        _pending = null;
    }

    private void Fail(CueRow row, string file, string error, DateTime now)
    {
        _pending = null;
        _currentPlay = null;
        _currentId = row.Id;
        _currentIndex = _sheet.IndexOf(row.Id);
        _currentStart = now;
        Failed?.Invoke(new CueFailure(row.Id, file, error));
    }

    private void StartVoice(Play p, string file, PadClip clip, CueRow row)
    {
        p.Voice = _voiceSeq++;
        p.File = file;
        p.NextFile = null;
        var loop = p.Shuffle == null && row.Loop;
        p.VoiceLoops = loop;
        _mixer.Start(p.Voice, clip, loop, 0, Frames(row.FadeIn, PadMixer.FadeInFrames), loop ? 0 : Frames(row.FadeOut, 0));
    }

    /// <summary>自分では終わらない音か（ループする曲、順不同で連続するランダム）。</summary>
    private bool Endless(Play p) => p.VoiceLoops || (p.Shuffle != null && Latest(p).Loop);

    private static int Frames(double seconds, int min) => Math.Max(min, (int)(seconds * PadClip.SampleRate));

    /// <summary>行の最新の内容（消されていれば、鳴らし始めたときの内容）。</summary>
    private CueRow Latest(Play p) => _sheet.Find(p.Row.Id) ?? p.Row;

    private void FadeOut(Play p)
    {
        if (p.Stopping) return;
        p.Stopping = true;
        _mixer.Stop(p.Voice, Frames(Latest(p).FadeOut, PadMixer.FadeOutFrames));
    }

    private void FadeAll()
    {
        foreach (var p in _plays) FadeOut(p);
    }

    /// <summary>鳴り終わった音を片付ける。ランダム（ループ）の行は次の曲へ。</summary>
    private void Maintain()
    {
        for (var i = _plays.Count - 1; i >= 0; i--)
        {
            var p = _plays[i];
            if (_mixer.IsAlive(p.Voice)) continue;
            var row = Latest(p);
            if (p.Stopping || p.Shuffle == null || !row.Loop) { _plays.RemoveAt(i); continue; }
            var file = p.NextFile ??= p.Shuffle.Next();
            if (file == null) { _plays.RemoveAt(i); continue; }
            var state = _cache.Get(file, out var clip, out var error);
            if (state == CueClipState.Loading) continue;
            if (state == CueClipState.Ready)
            {
                p.Failures = 0;
                StartVoice(p, file, clip!, row);
                continue;
            }
            Failed?.Invoke(new CueFailure(row.Id, file, error));
            p.NextFile = null;
            if (++p.Failures >= p.Shuffle.Count) _plays.RemoveAt(i);
        }
    }

    /// <summary>次に使う曲を先に読み込み、使わない曲は手放す。</summary>
    private void Preload()
    {
        var keep = new List<string>();
        void Want(string? file)
        {
            if (string.IsNullOrEmpty(file)) return;
            keep.Add(file);
            _cache.Get(file, out _, out _);
        }
        foreach (var p in _plays)
        {
            keep.Add(p.File);
            if (p.Stopping || p.Shuffle == null || !Latest(p).Loop) continue;
            p.NextFile ??= p.Shuffle.Next();
            Want(p.NextFile);
        }
        if (_pending != null) Want(_pending.Shuffle != null ? _pending.File : _sheet.Find(_pending.RowId)?.FilePath);
        else if (Running && NextRow() is { } next)
        {
            if (next.Kind == CueKind.Random)
            {
                if (_preview == null || _preview.RowId != next.Id || _preview.ListName != next.ListName) _preview = NewChoice(next);
                Want(_preview.File);
            }
            else Want(next.FilePath);
        }
        _cache.Keep(keep);
    }
}
