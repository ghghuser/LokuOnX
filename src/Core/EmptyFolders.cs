namespace Recorder.Core;

/// <summary>
/// ファイルを削除したあと、保存先フォルダの中（日付フォルダなど）に残った空のフォルダを消す。
/// 保存先フォルダそのもの・保存先の外のフォルダは消さない。空でないフォルダは触らない。
/// </summary>
public static class EmptyFolders
{
    /// <summary>消したフォルダの一覧を返す。deletedFiles は削除したファイルのパス（もう無くてもよい）。</summary>
    public static List<string> Cleanup(string root, IEnumerable<string> deletedFiles)
    {
        var removed = new List<string>();
        if (string.IsNullOrWhiteSpace(root)) return removed;
        string rootFull;
        try { rootFull = TrimEnd(Path.GetFullPath(root)); }
        catch (Exception) { return removed; }

        foreach (var file in deletedFiles)
        {
            try
            {
                var dir = Path.GetDirectoryName(Path.GetFullPath(file));
                while (!string.IsNullOrEmpty(dir) && IsBelow(rootFull, dir) && Directory.Exists(dir))
                {
                    if (Directory.EnumerateFileSystemEntries(dir).Any()) break;
                    Directory.Delete(dir, false);
                    removed.Add(dir);
                    dir = Path.GetDirectoryName(dir);
                }
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException) { /* 消せなければそのまま */ }
        }
        return removed;
    }

    private static string TrimEnd(string p) => p.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);

    /// <summary>dir が root の中（root 自身は含まない）か。</summary>
    private static bool IsBelow(string rootFull, string dir)
    {
        var d = TrimEnd(dir);
        return d.Length > rootFull.Length
            && d.StartsWith(rootFull, StringComparison.OrdinalIgnoreCase)
            && (d[rootFull.Length] == Path.DirectorySeparatorChar || d[rootFull.Length] == Path.AltDirectorySeparatorChar);
    }
}
