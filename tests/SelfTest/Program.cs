using Recorder.Core;

// 簡易セルフテスト（外部のテストライブラリ不要）。 dotnet run --project tests/SelfTest
// 失敗が1件でもあれば終了コード1（Actions のテスト工程が落ちる）。
{   // 画面の文言（既定の日本語）を読み込む。メッセージを返す Core の処理が Loc を使うため
    var dir = AppContext.BaseDirectory;
    while (dir != null && !File.Exists(Path.Combine(dir, "src", "Lang", "ja.ini"))) dir = Path.GetDirectoryName(dir);
    if (dir != null) Loc.Load(File.ReadAllText(Path.Combine(dir, "src", "Lang", "ja.ini")));
}
int fails = 0, passes = 0;
void Check(bool ok, string name, string detail = "")
{
    if (ok) { passes++; Console.WriteLine("  ok   " + name); }
    else { fails++; Console.WriteLine("  FAIL " + name + (detail.Length > 0 ? "  -> " + detail : "")); }
}
void Section(string s) => Console.WriteLine("\n# " + s);

RoutingTests.Run(new CheckFn(Check), Section);
EffectTests.Run(new CheckFn(Check), Section);
OutputFxTests.Run(new CheckFn(Check), Section);
VocalTests.Run(new CheckFn(Check), Section);
ChorusTests.RunAll(new CheckFn(Check), Section);
EffectPresetTests.Run(new CheckFn(Check), Section);
GateTests.Run(new CheckFn(Check), Section);
BufferTests.Run(new CheckFn(Check), Section);
OutputTests.Run(new CheckFn(Check), Section);
HubTests.Run(new CheckFn(Check), Section);
GainTests.Run(new CheckFn(Check), Section);
ControlTests.Run(new CheckFn(Check), Section);
GokkoTests.Run(new CheckFn(Check), Section);
CueTests.Run(new CheckFn(Check), Section);
TagEditTests.Run(new CheckFn(Check), Section);
EngineTests.Run(new CheckFn(Check), Section);
OutputHubTests.Run(new CheckFn(Check), Section);
OutputFxWiringTests.Run(new CheckFn(Check), Section);
OutputRecTests.Run(new CheckFn(Check), Section);
LocTests.Run(new CheckFn(Check), Section);
LangBackupTests.Run(new CheckFn(Check), Section);
LangListTests.Run(new CheckFn(Check), Section);
IniTests.Run(new CheckFn(Check), Section);
EmptyFoldersTests.Run(new CheckFn(Check), Section);
ProfileVersionTests.Run(new CheckFn(Check), Section);
FxTests.Run(new CheckFn(Check), Section);

Console.WriteLine($"\n結果: {passes} 件成功 / {fails} 件失敗");
return fails == 0 ? 0 : 1;

delegate void CheckFn(bool ok, string name, string detail = "");
