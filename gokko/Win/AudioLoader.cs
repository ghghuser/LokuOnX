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
            // 長い曲でもメモリを二重に取らないよう、曲の長さから大きさを見積もって1つの配列へ直接読む（足りなければ広げる）
            var est = (long)(reader.TotalTime.TotalSeconds * PadClip.SampleRate * 1.03) * 2 + 4096;
            var pcm = new short[(int)Math.Clamp(est, 4096, max)];
            var total = 0;
            var buf = new float[PadClip.SampleRate * 2];
            while (total < max)
            {
                var n = sp.Read(buf, 0, Math.Min(buf.Length, max - total));
                if (n <= 0) break;
                if (total + n > pcm.Length) Array.Resize(ref pcm, (int)Math.Min(max, Math.Max((long)pcm.Length * 5 / 4, (long)total + n)));
                for (var i = 0; i < n; i++) pcm[total + i] = (short)Math.Clamp((int)Math.Round(buf[i] * 32767f), short.MinValue, short.MaxValue);
                total += n;
            }
            // 余りが小さければそのまま持つ。大きいとき（見積もりが大きすぎた）だけ詰め直す
            if (pcm.Length - total > pcm.Length / 4) Array.Resize(ref pcm, total);
            return new PadClip(pcm, total - total % 2);
        }
        catch (Exception ex)
        {
            error = ex.Message;
            return null;
        }
    }

    public static void ClearCache() => Cache.Clear();
}
