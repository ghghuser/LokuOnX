namespace Gokko.Core;

/// <summary>行の種類。Sound＝音声ファイル／Random＝BGMリスト（名前は旧称のまま。シャッフルか順番どおりかは CueRow.Sequential）／Memo＝メモだけ（進行では飛ばす）。</summary>
public enum CueKind { Sound, Random, Memo }

/// <summary>進行の条件。Manual＝「次へ」／Clock＝時刻／Elapsed＝経過時間／AfterPrev＝前の再生が終わったら。</summary>
public enum CueTrigger { Manual, Clock, Elapsed, AfterPrev }

/// <summary>経過時間の起点。前の行の開始／進行の開始。</summary>
public enum CueFrom { PrevRow, Session }

/// <summary>前の音が鳴っているときの切り替え。Cross＝前を消して次へ／Wait＝前の終了を待つ／Mix＝重ねる。</summary>
public enum CueOverlap { Cross, Wait, Mix }

/// <summary>キューシートの1行。編集するときは with で作り直し、Id は保つ。</summary>
public sealed record CueRow
{
    public const int MaxMemoLength = 200;
    public const double MaxFade = 60;
    public const int MaxElapsed = 359999;   // 99:59:59

    public string Id { get; init; } = Guid.NewGuid().ToString("N");
    public CueKind Kind { get; init; }
    public string FilePath { get; init; } = "";
    public string ListName { get; init; } = "";
    public string Memo { get; init; } = "";
    public CueTrigger Trigger { get; init; }
    /// <summary>時刻（0時からの秒）。</summary>
    public int ClockSeconds { get; init; }
    public int ElapsedSeconds { get; init; }
    public CueFrom From { get; init; }
    public CueOverlap Overlap { get; init; }
    /// <summary>BGMリストの行の順番。false＝シャッフル（全曲を一巡してから次の巡）／true＝リストの順番どおり（最後の次は先頭）。</summary>
    public bool Sequential { get; init; }
    /// <summary>true＝ループ／false＝一度切りで待機。BGMリストの行は true＝続けて鳴らす、false＝1曲だけ。</summary>
    public bool Loop { get; init; }
    public double FadeIn { get; init; }
    public double FadeOut { get; init; }
    /// <summary>行の背景色。-1＝なし。</summary>
    public int Color { get; init; } = -1;

    [System.Text.Json.Serialization.JsonIgnore]
    public bool Playable => Kind != CueKind.Memo;

    /// <summary>範囲外・壊れた値を範囲内へ直す。</summary>
    public CueRow Normalize()
    {
        var memo = (Memo ?? "").Replace("\r\n", "\n").Trim();
        if (memo.Length > MaxMemoLength) memo = memo[..MaxMemoLength];
        return this with
        {
            Id = string.IsNullOrWhiteSpace(Id) ? Guid.NewGuid().ToString("N") : Id,
            Kind = Enum.IsDefined(Kind) ? Kind : CueKind.Memo,
            FilePath = (FilePath ?? "").Trim().Trim('"'),
            ListName = (ListName ?? "").Trim(),
            Memo = memo,
            Trigger = Enum.IsDefined(Trigger) ? Trigger : CueTrigger.Manual,
            ClockSeconds = Math.Clamp(ClockSeconds, 0, 86399),
            ElapsedSeconds = Math.Clamp(ElapsedSeconds, 0, MaxElapsed),
            From = Enum.IsDefined(From) ? From : CueFrom.PrevRow,
            Overlap = Enum.IsDefined(Overlap) ? Overlap : CueOverlap.Cross,
            FadeIn = Fade(FadeIn),
            FadeOut = Fade(FadeOut),
            Color = (Color >= 0 && Color < PadConfig.ColorCount) || PadColor.IsCustom(Color) ? Color : -1,
        };
    }

    private static double Fade(double s) => double.IsFinite(s) ? Math.Clamp(Math.Round(s, 1), 0, MaxFade) : 0;
}

/// <summary>キューシート（行の並び）。</summary>
public sealed class CueSheet
{
    public const int MaxRows = 500;

    public List<CueRow> Rows { get; set; } = new();

    public int IndexOf(string? id) => id == null ? -1 : Rows.FindIndex(r => r.Id == id);

    public CueRow? Find(string? id)
    {
        var i = IndexOf(id);
        return i < 0 ? null : Rows[i];
    }

    /// <summary>空の行を除き、値を直し、Id の重複をなくす。</summary>
    public CueSheet Normalize()
    {
        var ids = new HashSet<string>();
        var rows = new List<CueRow>();
        foreach (var r in Rows ?? new List<CueRow>())
        {
            if (r == null) continue;
            var n = r.Normalize();
            if (!ids.Add(n.Id)) { n = n with { Id = Guid.NewGuid().ToString("N") }; ids.Add(n.Id); }
            rows.Add(n);
            if (rows.Count >= MaxRows) break;
        }
        Rows = rows;
        return this;
    }
}

/// <summary>BGMリスト（シャッフル・順番どおりで鳴らす曲の一覧）。</summary>
public sealed class BgmList
{
    public const int MaxFiles = 500;

    public List<string> Files { get; set; } = new();

    public BgmList Normalize()
    {
        Files = (Files ?? new List<string>()).Where(f => !string.IsNullOrWhiteSpace(f)).Distinct(StringComparer.OrdinalIgnoreCase).Take(MaxFiles).ToList();
        return this;
    }
}
