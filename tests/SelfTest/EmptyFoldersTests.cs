using Recorder.Core;

/// <summary>削除後の空フォルダの掃除のテスト。</summary>
static class EmptyFoldersTests
{
    public static void Run(CheckFn check, Action<string> section)
    {
        section("EmptyFolders");
        var root = Path.Combine(Path.GetTempPath(), "lokuonx-empty-" + Guid.NewGuid().ToString("N"));
        try
        {
            var day = Path.Combine(root, "2026", "12_14");
            var other = Path.Combine(root, "2026", "12_15");
            Directory.CreateDirectory(day);
            Directory.CreateDirectory(other);
            var a = Path.Combine(day, "a.flac");
            var b = Path.Combine(other, "b.flac");
            File.WriteAllText(b, "x");
            // a は削除済み（無い）。12_14 は空、12_15 には b が残る
            var removed = EmptyFolders.Cleanup(root, new[] { a });
            check(removed.Count == 1 && !Directory.Exists(day), "空になった日付フォルダを消す");
            check(Directory.Exists(other) && File.Exists(b), "ファイルが残るフォルダは消さない");
            check(Directory.Exists(Path.Combine(root, "2026")), "他のフォルダが残る親は消さない");

            File.Delete(b);
            removed = EmptyFolders.Cleanup(root, new[] { b });
            check(removed.Count == 2 && !Directory.Exists(Path.Combine(root, "2026")), "親も空になれば順に消す");
            check(Directory.Exists(root), "保存先フォルダそのものは消さない");

            var outside = Path.Combine(Path.GetTempPath(), "lokuonx-outside-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(outside);
            try
            {
                check(EmptyFolders.Cleanup(root, new[] { Path.Combine(outside, "x.flac") }).Count == 0 && Directory.Exists(outside), "保存先の外のフォルダは消さない");
                check(EmptyFolders.Cleanup(root + "x", new[] { Path.Combine(root, "y.flac") }).Count == 0, "名前が似ているだけのフォルダは対象外");
            }
            finally { Directory.Delete(outside, true); }
            check(EmptyFolders.Cleanup("", new[] { "a" }).Count == 0, "保存先が空なら何もしない");
        }
        finally { if (Directory.Exists(root)) Directory.Delete(root, true); }
    }
}
