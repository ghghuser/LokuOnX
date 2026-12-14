using Recorder.Core;

/// <summary>プロファイル JSON の Version（形式の版）のテスト。</summary>
static class ProfileVersionTests
{
    public static void Run(CheckFn check, Action<string> section)
    {
        section("ProfileVersion");
        var p = new ProfileData { Name = "テスト", Format = "mp3" };
        var json = ProfileJson.ToFile(p);
        check(json.Contains("\"Version\": " + ProfileData.CurrentVersion), "書き出す JSON に Version が入る");
        var back = ProfileJson.Parse(json, out var err);
        check(back != null && back.Count == 1 && back[0].Version == ProfileData.CurrentVersion && back[0].Format == "mp3", "Version つきの JSON を読める", err ?? "");

        var legacy = ProfileJson.Parse("{\"Name\":\"古い\",\"Format\":\"flac\",\"Inputs\":[{\"Key\":\"a\"}]}", out err);
        check(legacy != null && legacy[0].Version == 0 && legacy[0].Inputs.Count == 1 && legacy[0].Outputs == null, "Version が無い旧プロファイルは 0 として読み、従来どおり補う", err ?? "");

        var future = ProfileJson.Parse("{\"Name\":\"未来\",\"Version\":99,\"Unknown\":1}", out err);
        check(future != null && future[0].Version == 99, "新しい版や知らない項目があっても読める（無視する）", err ?? "");

        var line = ProfileJson.ToLine(new ProfileData { Name = "x" });
        check(line.Contains("\"Version\":" + ProfileData.CurrentVersion) && !line.Contains('\n'), "ini 用の1行にも Version が入る");
    }
}
