using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Gokko.Core;

/// <summary>
/// キューシートの保存。exe の隣の CueSheets/名前.json（プロファイル）、BgmLists/名前.json（BGMリスト）、
/// cuesheet.json（いま画面にある内容の控え）。
/// </summary>
public sealed class CueStore
{
    public const int MaxNameLength = 40;

    private static readonly JsonSerializerOptions Json = new()
    {
        WriteIndented = true,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        Converters = { new JsonStringEnumConverter() },
    };

    private readonly string _sheets;
    private readonly string _lists;
    private readonly string _working;

    public CueStore(string root)
    {
        _sheets = Path.Combine(root, "CueSheets");
        _lists = Path.Combine(root, "BgmLists");
        _working = Path.Combine(root, "cuesheet.json");
    }

    /// <summary>ファイル名に使える形へ（Windows の禁止文字は「＿」）。使えない名前は空。</summary>
    public static string CleanName(string? name)
    {
        var sb = new StringBuilder();
        foreach (var ch in (name ?? "").Trim()) sb.Append(ch < 32 || "\\/:*?\"<>|".Contains(ch) ? '＿' : ch);
        var s = sb.ToString();
        if (s.Length > MaxNameLength) s = s[..MaxNameLength];
        return s.Trim().TrimEnd('.', ' ');
    }

    public static string Serialize(CueSheet sheet) => JsonSerializer.Serialize(sheet, Json);

    public IReadOnlyList<string> SheetNames() => Names(_sheets);
    public IReadOnlyList<string> ListNames() => Names(_lists);

    /// <summary>プロファイルを読む。無い・壊れているときは null と理由。</summary>
    public CueSheet? LoadSheet(string name, out string error) => Read<CueSheet>(FileOf(_sheets, name), out error)?.Normalize();
    public void SaveSheet(string name, CueSheet sheet) => Write(FileOf(_sheets, name), Serialize(sheet));
    public bool SheetExists(string name) => File.Exists(FileOf(_sheets, name));
    public void DeleteSheet(string name) => File.Delete(FileOf(_sheets, name));

    public BgmList? LoadList(string name, out string error) => Read<BgmList>(FileOf(_lists, name), out error)?.Normalize();
    public void SaveList(string name, BgmList list) => Write(FileOf(_lists, name), JsonSerializer.Serialize(list, Json));
    public bool ListExists(string name) => File.Exists(FileOf(_lists, name));
    public void DeleteList(string name) => File.Delete(FileOf(_lists, name));

    /// <summary>BGMリストの曲（無い・読めないときは空）。</summary>
    public IReadOnlyList<string> ListFiles(string name)
        => CleanName(name).Length == 0 ? Array.Empty<string>() : LoadList(name, out _)?.Files ?? (IReadOnlyList<string>)Array.Empty<string>();

    /// <summary>控えを読む。無ければ空。壊れていれば .bak に退避して空（理由を返す）。</summary>
    public CueSheet LoadWorking(out string error)
    {
        error = "";
        if (!File.Exists(_working)) return new CueSheet();
        var s = Read<CueSheet>(_working, out error);
        if (s != null) return s.Normalize();
        try { File.Copy(_working, _working + ".bak", true); }
        catch (Exception) { /* 退避できなくても起動は続ける */ }
        return new CueSheet();
    }

    public void SaveWorking(CueSheet sheet) => Write(_working, Serialize(sheet));

    private static IReadOnlyList<string> Names(string dir)
    {
        try
        {
            if (!Directory.Exists(dir)) return Array.Empty<string>();
            return Directory.GetFiles(dir, "*.json").Select(f => Path.GetFileNameWithoutExtension(f)!).OrderBy(n => n, StringComparer.CurrentCultureIgnoreCase).ToList();
        }
        catch (Exception) { return Array.Empty<string>(); }
    }

    private static string FileOf(string dir, string name)
    {
        var clean = CleanName(name);
        if (clean.Length == 0) throw new ArgumentException("empty name", nameof(name));
        return Path.Combine(dir, clean + ".json");
    }

    private static T? Read<T>(string path, out string error) where T : class
    {
        error = "";
        try
        {
            var v = JsonSerializer.Deserialize<T>(File.ReadAllText(path, Encoding.UTF8), Json);
            if (v == null) error = "empty";
            return v;
        }
        catch (Exception ex) { error = ex.Message; return null; }
    }

    private static void Write(string path, string text)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        var tmp = path + ".tmp";
        File.WriteAllText(tmp, text, new UTF8Encoding(false));
        File.Move(tmp, path, true);
    }
}
