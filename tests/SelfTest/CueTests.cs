using Gokko.Core;

/// <summary>Gokko4DJ のキューシート（M18 段階B）: 時刻の読み書き・保存・選曲・ミキサーのフェード・進行。</summary>
static class CueTests
{
    private static PadClip Clip(int frames, short value = 16384)
    {
        var pcm = new short[frames * 2];
        Array.Fill(pcm, value);
        return new PadClip(pcm);
    }

    /// <summary>読み込みをその場で行う進行一式。ファイル名「short…」は100フレーム、「bad…」は失敗、ほかは10万フレーム。</summary>
    private sealed class Rig
    {
        public readonly PadMixer Mixer = new();
        public readonly CueEngine Engine;
        public readonly CueSheet Sheet = new();
        public readonly List<CueFailure> Failures = new();
        public readonly Dictionary<string, string[]> Lists = new();
        public readonly List<Action> Queue = new();
        public DateTime Now = new(2026, 12, 1, 18, 0, 0);

        public Rig(bool deferLoad = false)
        {
            var cache = new CueClipCache(
                p => p.StartsWith("bad") ? (null, "こわれた") : (Clip(p.StartsWith("short") ? 100 : 100000), ""),
                a => { if (deferLoad) Queue.Add(a); else a(); });
            Engine = new CueEngine(Mixer, cache, n => Lists.TryGetValue(n, out var f) ? f : Array.Empty<string>(), new Random(1));
            Engine.Failed += Failures.Add;
            Engine.Sheet = Sheet;
        }

        public CueRow Add(string file, CueTrigger trigger = CueTrigger.Manual, Func<CueRow, CueRow>? edit = null)
        {
            var r = new CueRow { Kind = CueKind.Sound, FilePath = file, Trigger = trigger };
            if (edit != null) r = edit(r);
            Sheet.Rows.Add(r);
            return r;
        }

        public bool Playing(CueRow r) => Engine.TryGetPlaying(r.Id, out _, out _);
        public void Audio(int frames) => Mixer.Read(new float[frames * 2], 0, frames * 2);
        public void Tick(double seconds = 0) { Now = Now.AddSeconds(seconds); Engine.Tick(Now); }
    }

    public static void Run(CheckFn check, Action<string> section)
    {
        section("キューシート: 時刻と時間の読み書き");
        {
            check(CueTime.TryParseClock("19:05", out var c) && c == 19 * 3600 + 300, "時:分");
            check(CueTime.TryParseClock("１９：０５：３０", out c) && c == 19 * 3600 + 330, "全角も読む");
            check(!CueTime.TryParseClock("24:00", out _) && !CueTime.TryParseClock("90", out _) && !CueTime.TryParseClock("ab:cd", out _), "不正な時刻");
            check(CueTime.TryParseSpan("90", out var s) && s == 90 && CueTime.TryParseSpan("1:30", out s) && s == 90 && CueTime.TryParseSpan("1:02:03", out s) && s == 3723, "秒・分:秒・時:分:秒");
            check(!CueTime.TryParseSpan("1:75", out _) && !CueTime.TryParseSpan("", out _) && !CueTime.TryParseSpan("-1", out _), "不正な時間");
            check(CueTime.Span(90) == "1:30" && CueTime.Span(3723) == "1:02:03" && CueTime.Clock(3723) == "01:02:03", "表示");
            var start = new DateTime(2026, 12, 1, 22, 0, 0);
            check(CueTime.NextClock(start, 23 * 3600) == start.AddHours(1), "当日の時刻");
            check(CueTime.NextClock(start, 1800) == new DateTime(2026, 12, 2, 0, 30, 0), "開始より前の時刻は翌日");
        }
        section("キューシート: 保存と読み込み");
        {
            var dir = Path.Combine(Path.GetTempPath(), "cue-" + Guid.NewGuid().ToString("N"));
            try
            {
                var store = new CueStore(dir);
                var sheet = new CueSheet();
                sheet.Rows.Add(new CueRow { Kind = CueKind.Random, ListName = "朝", Memo = "開場", Trigger = CueTrigger.Elapsed, ElapsedSeconds = 90, From = CueFrom.Session, Overlap = CueOverlap.Wait, Loop = true, FadeIn = 2.5, FadeOut = 3, Color = 4 });
                sheet.Rows.Add(new CueRow { Kind = CueKind.Memo, Memo = "あいさつ" });
                store.SaveSheet("本番", sheet);
                var back = store.LoadSheet("本番", out _);
                check(back != null && back.Rows.SequenceEqual(sheet.Rows), "プロファイルの往復");
                check(store.SheetNames().SequenceEqual(new[] { "本番" }) && store.SheetExists("本番"), "名前の一覧");
                check(back != null && CueStore.Serialize(back) == CueStore.Serialize(sheet), "同じ内容は同じ文字列（変更の判定）");
                store.DeleteSheet("本番");
                check(!store.SheetExists("本番"), "削除");
                store.SaveList("朝", new BgmList { Files = { "a.mp3", "A.MP3", " ", "b.mp3" } }.Normalize());
                check(store.ListFiles("朝").SequenceEqual(new[] { "a.mp3", "b.mp3" }), "BGMリスト（重複と空は除く）");
                check(store.ListFiles("無い").Count == 0 && store.ListFiles("").Count == 0, "無いリストは空");
                store.SaveWorking(sheet);
                check(store.LoadWorking(out var e1).Rows.Count == 2 && e1 == "", "控えの往復");
                File.WriteAllText(Path.Combine(dir, "cuesheet.json"), "{ こわれた");
                check(store.LoadWorking(out var e2).Rows.Count == 0 && e2.Length > 0 && File.Exists(Path.Combine(dir, "cuesheet.json.bak")), "壊れた控えは退避");
                check(CueStore.CleanName(" a/b:c. ") == "a＿b＿c" && CueStore.CleanName("..") == "", "名前の整形");
                var dirty = new CueSheet { Rows = { new CueRow { Id = "x", FadeIn = 999, Color = 99, Kind = (CueKind)9 }, null!, new CueRow { Id = "x" } } }.Normalize();
                check(dirty.Rows.Count == 2 && dirty.Rows[0].Id != dirty.Rows[1].Id && dirty.Rows[0].FadeIn == CueRow.MaxFade && dirty.Rows[0].Color == -1 && dirty.Rows[0].Kind == CueKind.Memo, "壊れた値を直す");
            }
            finally { if (Directory.Exists(dir)) Directory.Delete(dir, true); }
        }
        section("自由な色");
        {
            var c = PadColor.Custom(0x3A, 0x7B, 0xD5);
            check(PadColor.IsCustom(c) && !PadColor.IsCustom(7) && !PadColor.IsCustom(-1), "自由な色の判定");
            check(PadColor.Hex(c) == "#3A7BD5" && PadColor.TryParseHex("#3a7bd5", out var p) && p == c && !PadColor.TryParseHex("#12", out _), "16進の読み書き");
            check(new PadConfig("", "", PadMode.Once, 0, c).Normalize().Color == c && new PadConfig("", "", PadMode.Once, 0, 9).Normalize().Color == 1, "パッドの色");
            check(new CueRow { Color = c }.Normalize().Color == c && new CueRow { Color = 99 }.Normalize().Color == -1, "行の色");
        }
        section("キューシート: 順不同の選曲とミキサーのフェード");
        {
            var sh = new CueShuffle(new[] { "a", "b", "c" }, new Random(3));
            var picked = Enumerable.Range(0, 30).Select(_ => sh.Next()!).ToList();
            check(Enumerable.Range(0, 10).All(i => picked.Skip(i * 3).Take(3).Distinct().Count() == 3), "一巡で全曲");
            check(Enumerable.Range(1, 29).All(i => picked[i] != picked[i - 1]), "同じ曲が続かない");
            check(new CueShuffle(Array.Empty<string>(), new Random()).Next() == null, "空のリスト");
            var seq = new CueShuffle(new[] { "a", "b", "c" }, new Random(3), true);
            check(string.Concat(Enumerable.Range(0, 7).Select(_ => seq.Next())) == "abcabca", "順番どおり（最後の次は先頭）");
            check(new CueShuffle(new[] { "x" }, new Random(1), true).Next() == "x" && new CueShuffle(Array.Empty<string>(), new Random(), true).Next() == null, "順番どおり: 1曲・空");
            check(new CueRow().Sequential == false && new CueRow { Sequential = true }.Normalize().Sequential, "行の順番の既定はシャッフル、保たれる");

            var m = new PadMixer();
            m.Start(1, Clip(2000), false, 0, 1000, 500);
            var buf = new float[4000];
            m.Read(buf, 0, buf.Length);
            check(buf[0] < 0.01f && Math.Abs(buf[1000] - 0.25f) < 0.01f && Math.Abs(buf[2400] - 0.5f) < 0.01f, "指定の長さのフェードイン");
            check(buf[3998] < 0.01f && Math.Abs(buf[3500] - 0.25f) < 0.01f, "曲の終わりのフェードアウト");
            m.Start(2, Clip(100000), true, 0, 1, 0);
            m.Read(new float[200], 0, 200);
            m.Stop(2, 1000);
            var o = new float[1000];
            m.Read(o, 0, o.Length);
            check(Math.Abs(o[0] - 0.5f) < 0.01f && Math.Abs(o[500] - 0.375f) < 0.01f && m.IsAlive(2) && !m.IsPlaying(2), "指定の長さで消える");
            m.Stop(2, 100);
            m.Read(o, 0, o.Length);
            check(o[0] <= 0.26f && o[0] > 0.2f && !m.IsAlive(2), "途中から短いフェードへ（音量が飛ばない）");
        }
        section("キューシート: 進行（次へ・再生後・メモ）");
        {
            var g = new Rig();
            var a = g.Add("short-a");
            g.Sheet.Rows.Add(new CueRow { Kind = CueKind.Memo, Memo = "m" });
            var b = g.Add("b", CueTrigger.AfterPrev);
            var c = g.Add("c");
            g.Engine.Start(0, g.Now);
            check(g.Playing(a) && g.Engine.NextRowId == b.Id, "開始で先頭（次へ）はすぐ鳴る・メモは飛ばす");
            g.Tick(1);
            check(!g.Playing(b), "鳴り終わるまで待つ");
            g.Audio(200);
            g.Tick();
            check(g.Playing(b) && !g.Playing(a), "前の再生後に次の行");
            g.Tick(999);
            check(!g.Playing(c) && g.Engine.Running, "「次へ」の行は待機");
            g.Engine.Next(g.Now);
            check(g.Playing(c) && !g.Playing(b), "次へで切り替え");
            g.Audio(200000);
            g.Tick();
            check(!g.Engine.Running && g.Mixer.IsAlive(CueEngine.FirstVoiceId) == false, "最後まで鳴ったら終了");
        }
        section("キューシート: 進行（時刻・経過時間）");
        {
            var g = new Rig();
            var a = g.Add("a", CueTrigger.Clock, r => r with { ClockSeconds = 18 * 3600 + 60 });
            var b = g.Add("b", CueTrigger.Elapsed, r => r with { ElapsedSeconds = 30, From = CueFrom.PrevRow });
            var c = g.Add("c", CueTrigger.Elapsed, r => r with { ElapsedSeconds = 200, From = CueFrom.Session });
            g.Engine.Start(0, g.Now);
            g.Tick(59);
            check(!g.Playing(a), "時刻の前は鳴らない");
            g.Tick(1);
            check(g.Playing(a), "時刻で鳴る");
            g.Tick(29);
            check(!g.Playing(b), "前の行の開始から（まだ）");
            g.Tick(1);
            check(g.Playing(b), "前の行の開始から30秒");
            g.Tick(109);
            check(!g.Playing(c), "進行開始から（まだ）");
            g.Tick(1);
            check(g.Playing(c), "進行開始から200秒");
        }
        section("キューシート: 切り替え（クロス・終了待ち・重ねる）");
        {
            var g = new Rig();
            var a = g.Add("a", CueTrigger.Manual, r => r with { Loop = true, FadeOut = 1 });
            var b = g.Add("short-b", CueTrigger.Manual, r => r with { Overlap = CueOverlap.Mix });
            var c = g.Add("c", CueTrigger.Manual, r => r with { Overlap = CueOverlap.Wait });
            var d = g.Add("d");
            g.Engine.Start(0, g.Now);
            g.Engine.Next(g.Now);
            check(g.Playing(a) && g.Playing(b), "重ねる: 前も鳴り続ける");
            g.Engine.Next(g.Now);
            check(!g.Playing(c) && g.Engine.PendingRowId == c.Id && !g.Engine.PendingIsLoading, "終了待ち");
            check(!g.Playing(a) && g.Playing(b), "ループは消し、一度切りは待つ");
            g.Audio(48100);
            g.Tick(1);
            check(g.Playing(c) && g.Engine.PendingRowId == null, "終わったら鳴る");
            g.Engine.Next(g.Now);
            check(g.Playing(d) && !g.Playing(c), "クロス: 前を消して次へ");

            var h = new Rig();
            h.Add("a");
            var w = h.Add("w", CueTrigger.Manual, r => r with { Overlap = CueOverlap.Wait });
            h.Engine.Start(0, h.Now);
            h.Engine.Next(h.Now);
            h.Engine.Next(h.Now);
            check(h.Playing(w), "終了待ちの「次へ」2回目は即切り替え");
        }
        section("キューシート: 行を直接再生・並べ替え・停止");
        {
            var g = new Rig();
            var a = g.Add("a");
            var b = g.Add("b");
            var c = g.Add("c");
            g.Engine.PlayRow(b.Id, g.Now);
            check(g.Engine.Running && g.Playing(b) && g.Engine.NextRowId == c.Id, "行の▶で開始・次はその下");
            g.Sheet.Rows.Remove(a);
            g.Sheet.Rows.Insert(1, a);
            check(g.Engine.NextRowId == a.Id, "進行中の並べ替えを反映");
            g.Sheet.Rows.Remove(b);
            check(g.Engine.NextRowId == a.Id, "現在の行を消しても続きから");
            g.Engine.Stop();
            check(!g.Engine.Running && g.Engine.NextRowId == null, "停止");
            g.Audio(1000);
            g.Tick();
            g.Engine.Start(0, g.Now);
            g.Engine.StopNow();
            check(!g.Engine.Running && !g.Playing(a) && !g.Mixer.IsAlive(CueEngine.FirstVoiceId + 1), "全停止はすぐ無音");
        }
        section("キューシート: 読み込み中・失敗・ランダム");
        {
            var g = new Rig(deferLoad: true);
            var a = g.Add("a");
            g.Engine.Start(0, g.Now);
            check(g.Engine.PendingRowId == a.Id && g.Engine.PendingIsLoading && !g.Playing(a), "読み込み中は待つ");
            g.Queue.ForEach(x => x());
            g.Tick();
            check(g.Playing(a), "読めたら鳴る");

            var h = new Rig();
            h.Add("bad-a");
            var b = h.Add("b", CueTrigger.AfterPrev);
            h.Engine.Start(0, h.Now);
            h.Tick(1);
            check(h.Failures.Count == 1 && h.Playing(b), "読めない行は知らせて次へ");

            var r = new Rig();
            r.Lists["x"] = new[] { "short-1", "bad-2", "short-3" };
            var loop = new CueRow { Kind = CueKind.Random, ListName = "x", Loop = true };
            r.Sheet.Rows.Add(loop);
            r.Engine.Start(0, r.Now);
            var heard = new HashSet<string>();
            for (var i = 0; i < 12; i++)
            {
                if (r.Engine.TryGetPlaying(loop.Id, out _, out var f)) heard.Add(f);
                r.Audio(200);
                r.Tick(1);
            }
            check(heard.SetEquals(new[] { "short-1", "short-3" }) && r.Playing(loop), "順不同で連続（読めない曲は飛ばす）");

            var o = new Rig();
            o.Lists["x"] = new[] { "short-1", "short-2" };
            var once = new CueRow { Kind = CueKind.Random, ListName = "x" };
            o.Sheet.Rows.Add(once);
            var n = o.Add("n", CueTrigger.AfterPrev);
            o.Engine.Start(0, o.Now);
            check(o.Playing(once), "1曲だけ");
            o.Audio(200);
            o.Tick(1);
            check(o.Playing(n) && !o.Playing(once), "1曲で終わって次へ");

            var e = new Rig();
            e.Sheet.Rows.Add(new CueRow { Kind = CueKind.Random, ListName = "無い" });
            e.Engine.Start(0, e.Now);
            e.Tick(1);
            check(e.Failures.Count == 1 && !e.Engine.Running, "空のリストは知らせて終了");

            var z = new Rig();
            z.Lists["x"] = new[] { "bad-1", "bad-2" };
            z.Sheet.Rows.Add(new CueRow { Kind = CueKind.Random, ListName = "x", Loop = true });
            z.Engine.Start(0, z.Now);
            for (var i = 0; i < 5; i++) z.Tick(1);
            check(z.Failures.Count == 2 && !z.Engine.Running, "全部読めないリストは打ち切る");
        }
    }
}
