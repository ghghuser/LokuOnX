namespace Gokko.Core;

/// <summary>読み込み済みのSE。48kHz・ステレオ・16bit のインターリーブ（L,R,L,R…）。</summary>
public sealed class PadClip
{
    public const int SampleRate = 48000;

    public short[] Pcm { get; }
    public int Frames { get; }
    public double Seconds => (double)Frames / SampleRate;

    public PadClip(short[] pcm) : this(pcm, pcm.Length) { }

    /// <param name="samples">使う長さ（short の数。L,R で2つ1組）。配列の後ろに余りがあってもよい（長い曲を詰め直さずに持つため）。</param>
    public PadClip(short[] pcm, int samples)
    {
        Pcm = pcm;
        Frames = Math.Min(samples, pcm.Length) / 2;
    }
}
