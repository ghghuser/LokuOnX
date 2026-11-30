namespace Gokko.Core;

/// <summary>行を鳴らせなかった知らせ。File が空＝曲が指定されていない。</summary>
public sealed record CueFailure(string RowId, string File, string Error);

/// <summary>
/// キューシートの進行（利用者の操作と状態の問い合わせ。毎回の処理は CueEngine.Tick.cs）。UI のスレッドから呼び、<see cref="Tick"/> を細かい間隔で呼ぶ。
/// 「現在の行」＝最後に鳴らし始めた行。「次の行」＝その下の最初の鳴らせる行（メモだけの行は飛ばす）。
/// </summary>
public sealed partial class CueEngine
{
    /// <summary>ミキサー上の番号（パッドの 0〜99 と重ならない）。</summary>
    public const int FirstVoiceId = 1000;

    private sealed class Play
    {
        public CueRow Row = null!;
        public int Voice;
        public string File = "";
        public bool VoiceLoops;
        public bool Stopping;
        public CueShuffle? Shuffle;
        public string? NextFile;
        public int Failures;
    }

    private sealed class Choice
    {
        public string RowId = "";
        public string ListName = "";
        public CueShuffle? Shuffle;
        public string? File;
        public int Failures;
        public bool Force;
        public bool Loading;
    }

    private readonly PadMixer _mixer;
    private readonly CueClipCache _cache;
    private readonly Func<string, IReadOnlyList<string>> _listFiles;
    private readonly Random _random;
    private readonly List<Play> _plays = new();
    private Choice? _pending;
    private Choice? _preview;   // 次の行がランダムのとき、先に選んで読み込んでおく曲
    private Play? _currentPlay;
    private string? _currentId;
    private int _currentIndex;
    private int _startIndex;
    private DateTime _currentStart;
    private int _voiceSeq = FirstVoiceId;
    private CueSheet _sheet = new();

    /// <param name="listFiles">BGMリストの名前から曲の一覧を得る。</param>
    public CueEngine(PadMixer mixer, CueClipCache cache, Func<string, IReadOnlyList<string>> listFiles, Random? random = null)
    {
        _mixer = mixer;
        _cache = cache;
        _listFiles = listFiles;
        _random = random ?? new Random();
    }

    /// <summary>行を鳴らせなかった。</summary>
    public event Action<CueFailure>? Failed;

    public bool Running { get; private set; }
    public DateTime SessionStart { get; private set; }

    /// <summary>キューシート。差し替えると進行は止まる。行の追加・削除・並べ替えは、進行中でもそのまま反映。</summary>
    public CueSheet Sheet
    {
        get => _sheet;
        set
        {
            Stop();
            _sheet = value;
            _currentId = null;
            _currentPlay = null;
        }
    }

    /// <summary>index の行から進行を始める。最初の行が「次へ」の条件なら、すぐ鳴らす。</summary>
    public void Start(int index, DateTime now)
    {
        Stop();
        Begin(now);
        _startIndex = Math.Max(0, index);
        var first = NextRow();
        if (first == null) { Running = false; return; }
        if (first.Trigger == CueTrigger.Manual) Fire(first, false);
        Tick(now);
    }

    private void Begin(DateTime now)
    {
        Running = true;
        SessionStart = now;
        _currentId = null;
        _currentPlay = null;
        _currentIndex = 0;
        _startIndex = 0;
    }

    /// <summary>「次へ」。終了待ちの行があれば、待たずに切り替える。</summary>
    public void Next(DateTime now)
    {
        if (!Running) { Start(0, now); return; }
        if (_pending != null) _pending.Force = true;
        else
        {
            var n = NextRow();
            if (n != null) Fire(n, false);
        }
        Tick(now);
    }

    /// <summary>その行を今すぐ鳴らす（進行していなければ始める）。次の行はその下になる。</summary>
    public void PlayRow(string rowId, DateTime now)
    {
        var row = _sheet.Find(rowId);
        if (row == null || !row.Playable) return;
        if (!Running)
        {
            Begin(now);
            _startIndex = _sheet.IndexOf(rowId);
        }
        _pending = null;
        Fire(row, true);
        Tick(now);
    }

    /// <summary>進行をやめ、鳴っている音は各行のフェードアウトで止める。</summary>
    public void Stop()
    {
        Running = false;
        _pending = null;
        _preview = null;
        FadeAll();
    }

    /// <summary>進行をやめ、すぐ無音にする（全停止）。</summary>
    public void StopNow()
    {
        Running = false;
        _pending = null;
        _preview = null;
        foreach (var p in _plays) _mixer.StopNow(p.Voice);
        _plays.Clear();
        _currentPlay = null;
        _cache.Keep(Array.Empty<string>());
    }

    /// <summary>BGMリストを編集したあとに呼ぶ（次の行のために先に選んだ曲を選び直す）。</summary>
    public void ReloadLists() => _preview = null;

    // ---- 画面用の問い合わせ ----

    /// <summary>次に鳴らす行（進行していなければ null）。</summary>
    public string? NextRowId => Running ? NextRow()?.Id : null;
    /// <summary>条件がそろい、読み込み中か前の終了待ちの行。</summary>
    public string? PendingRowId => _pending?.RowId;
    public bool PendingIsLoading => _pending is { Loading: true };

    /// <summary>鳴っている行なら true と進み具合・曲。</summary>
    public bool TryGetPlaying(string rowId, out double progress, out string file)
    {
        var p = _plays.LastOrDefault(x => x.Row.Id == rowId && !x.Stopping);
        progress = p == null ? 0 : _mixer.Progress(p.Voice);
        file = p?.File ?? "";
        return p != null;
    }

    /// <summary>時刻・経過時間の条件が成立する日時。ほかの条件は null。</summary>
    public DateTime? DueAt(CueRow row) => row.Trigger switch
    {
        CueTrigger.Clock => CueTime.NextClock(SessionStart, row.ClockSeconds),
        CueTrigger.Elapsed => (row.From == CueFrom.PrevRow && _currentId != null ? _currentStart : SessionStart).AddSeconds(row.ElapsedSeconds),
        _ => null,
    };

    private CueRow? NextRow()
    {
        var from = _startIndex;
        if (_currentId != null)
        {
            var i = _sheet.IndexOf(_currentId);
            if (i >= 0) { _currentIndex = i; from = i + 1; }
            else from = _currentIndex;   // 現在の行を消した: その位置から下
        }
        for (var i = Math.Max(0, from); i < _sheet.Rows.Count; i++)
            if (_sheet.Rows[i].Playable) return _sheet.Rows[i];
        return null;
    }
}
