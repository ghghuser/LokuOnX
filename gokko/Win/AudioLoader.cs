using Gokko.Core;
using NAudio.Wave;
using NAudio.Wave.SampleProviders;

namespace Gokko.Win;

/// <summary>SEのファイル（wav・mp3・aac・flac など NAudio が読めるもの）を、48kHz・ステレオ・16bit に直して読み込む。長さは最大 <see cref="MaxSeconds"/> 秒まで。</summary>
public static class AudioLoader
{
    public const int MaxSeconds = 120;

    private static readonly Dictionary<string, (DateTime stamp, PadClip clip)> Cache = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>キューシート（BGM）の1曲の上限（秒）。</summary>
    public const int MaxCueSeconds = 30 * 60;

    /// <summary>パッド用に読み込む（同じファイルは、更新されていなければキャッシュを返す）。失敗は null と理由。</summary>
    public static PadClip? Load(string path, out string error)
    {
        error = "";
        try
        {
            var stamp = File.GetLastWriteTimeUtc(path);
            if (Cache.TryGetValue(path, out var c) && c.stamp == stamp) return c.clip;
        }
        catch (Exception ex)
        {
            error = ex.Message;
            return null;
        }
        var clip = Decode(path, MaxSeconds, out error);
        if (clip != null) Cache[path] = (File.GetLastWriteTimeUtc(path), clip);
        return clip;
    }

    /// <summary>ファイルを読んで変換する（キャッシュしない。どのスレッドからでも呼べる）。長いファイルは maxSeconds まで。</summary>
    public static PadClip? Decode(string path, int maxSeconds, out string error)
    {
        error = "";
        try
        {
            using var reader = new AudioFileReader(path);
            ISampleProvider sp = reader;
            if (sp.WaveFormat.Channels == 1) sp = new MonoToStereoSampleProvider(sp);
            else if (sp.WaveFormat.Channels > 2)
            {
                var mux = new MultiplexingSampleProvider(new[] { sp }, 2);
                mux.ConnectInputToOutput(0, 0);
                mux.ConnectInputToOutput(1, 1);
                sp = mux;
            }
            if (sp.WaveFormat.SampleRate != PadClip.SampleRate) sp = new WdlResamplingSampleProvider(sp, PadClip.SampleRate);
            var max = PadClip.SampleRate * 2 * maxSeconds;
            // 長い曲でもメモリを倍々に取り直さないよう、1秒ずつの塊にためて最後にまとめる
            var chunks = new List<short[]>();
            var total = 0;
            var buf = new float[PadClip.SampleRate * 2];
            while (total < max)
            {
                var n = sp.Read(buf, 0, Math.Min(buf.Length, max - total));
                if (n <= 0) break;
                var chunk = new short[n];
                for (var i = 0; i < n; i++) chunk[i] = (short)Math.Clamp((int)Math.Round(buf[i] * 32767f), short.MinValue, short.MaxValue);
                chunks.Add(chunk);
                total += n;
            }
            var pcm = new short[total - total % 2];
            var at = 0;
            foreach (var chunk in chunks)
            {
                var n = Math.Min(chunk.Length, pcm.Length - at);
                Array.Copy(chunk, 0, pcm, at, n);
                at += n;
            }
            return new PadClip(pcm);
        }
        catch (Exception ex)
        {
            error = ex.Message;
            return null;
        }
    }

    public static void ClearCache() => Cache.Clear();
}
