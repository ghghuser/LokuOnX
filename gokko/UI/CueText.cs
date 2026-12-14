using System.Windows.Media;
using Gokko.Core;
using Recorder.Core;

namespace Gokko.UI;

/// <summary>キューシートの行の表示用の文字と色。</summary>
public static class CueText
{
    public static Brush Warn => Frozen(ThemeManager.IsDark ? "#E8C23A" : "#B07C00");
    public static Brush Error => Frozen(ThemeManager.IsDark ? "#E55757" : "#D40000");

    private static Brush Frozen(string hex)
    {
        var b = new SolidColorBrush((Color)ColorConverter.ConvertFromString(hex));
        b.Freeze();
        return b;
    }

    /// <summary>行の名前（曲名・リスト名）。</summary>
    public static string Title(CueRow r) => r.Kind switch
    {
        CueKind.Sound => r.FilePath.Length > 0 ? System.IO.Path.GetFileNameWithoutExtension(r.FilePath) : Loc.Get("g.cue.nofile"),
        CueKind.Random => Loc.Get(r.Sequential ? "g.cue.random.title.seq" : "g.cue.random.title", r.ListName.Length > 0 ? r.ListName : Loc.Get("g.cue.nolist")),
        _ => r.Memo.Length > 0 ? r.Memo : Loc.Get("g.cue.memo.empty"),
    };

    /// <summary>条件・鳴らし方の一行。</summary>
    public static string Summary(CueRow r)
    {
        var parts = new List<string>
        {
            r.Trigger switch
            {
                CueTrigger.Clock => Loc.Get("g.cue.sum.clock", CueTime.Clock(r.ClockSeconds)),
                CueTrigger.Elapsed => Loc.Get(r.From == CueFrom.PrevRow ? "g.cue.sum.fromprev" : "g.cue.sum.fromstart", CueTime.Span(r.ElapsedSeconds)),
                CueTrigger.AfterPrev => Loc.Get("g.cue.sum.after"),
                _ => Loc.Get("g.cue.sum.manual"),
            },
        };
        if (r.Trigger != CueTrigger.AfterPrev && r.Overlap == CueOverlap.Wait) parts.Add(Loc.Get("g.cue.sum.wait"));
        if (r.Trigger != CueTrigger.AfterPrev && r.Overlap == CueOverlap.Mix) parts.Add(Loc.Get("g.cue.sum.mix"));
        if (r.Kind == CueKind.Random) parts.Add(Loc.Get(r.Loop ? "g.cue.sum.rndloop" : "g.cue.sum.rndonce"));
        else parts.Add(Loc.Get(r.Loop ? "g.cue.sum.loop" : "g.cue.sum.once"));
        if (r.FadeIn > 0) parts.Add(Loc.Get("g.cue.sum.in", r.FadeIn.ToString("0.#")));
        if (r.FadeOut > 0) parts.Add(Loc.Get("g.cue.sum.out", r.FadeOut.ToString("0.#")));
        return string.Join(" ・ ", parts);
    }
}
