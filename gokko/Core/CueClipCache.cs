namespace Gokko.Core;

public enum CueClipState { Loading, Ready, Failed }

/// <summary>
/// キューシートの音の読み込み（裏で行う。BGMは長いので、画面を止めないため）。使う予定の曲だけを持ち、<see cref="Keep"/> で残りを手放す。
/// </summary>
public sealed class CueClipCache
{
    private sealed class Entry
    {
        public CueClipState State = CueClipState.Loading;
        public PadClip? Clip;
        public string Error = "";
    }

    private readonly Func<string, (PadClip? clip, string error)> _load;
    private readonly Action<Action> _run;
    private readonly Dictionary<string, Entry> _entries = new(StringComparer.OrdinalIgnoreCase);
    private readonly object _lock = new();

    /// <param name="load">ファイルを読み込む（失敗は null と理由）。裏のスレッドから呼ぶ。</param>
    /// <param name="run">読み込みの実行方法（テストでは差し替える）。</param>
    public CueClipCache(Func<string, (PadClip? clip, string error)> load, Action<Action>? run = null)
    {
        _load = load;
        _run = run ?? (a => Task.Run(a));
    }

    public int Count { get { lock (_lock) return _entries.Count; } }

    /// <summary>状態を返す。まだ頼んでいなければ読み込みを始める。</summary>
    public CueClipState Get(string path, out PadClip? clip, out string error)
    {
        Entry? entry;
        var start = false;
        lock (_lock)
        {
            if (!_entries.TryGetValue(path, out entry))
            {
                entry = new Entry();
                _entries[path] = entry;
                start = true;
            }
        }
        if (start)
        {
            var target = entry;
            _run(() =>
            {
                PadClip? c = null;
                var err = "";
                try { (c, err) = _load(path); }
                catch (Exception ex) { err = ex.Message; }
                lock (_lock)
                {
                    target.Clip = c;
                    target.Error = err;
                    target.State = c != null && c.Frames > 0 ? CueClipState.Ready : CueClipState.Failed;
                }
            });
        }
        lock (_lock)
        {
            clip = entry!.State == CueClipState.Ready ? entry.Clip : null;
            error = entry.Error;
            return entry.State;
        }
    }

    /// <summary>ここに挙げた曲以外を手放す（失敗した曲は、次に頼むと読み直す）。</summary>
    public void Keep(IReadOnlyCollection<string> paths)
    {
        var keep = new HashSet<string>(paths, StringComparer.OrdinalIgnoreCase);
        lock (_lock)
        {
            foreach (var k in _entries.Keys.Where(k => !keep.Contains(k)).ToList()) _entries.Remove(k);
        }
    }
}
