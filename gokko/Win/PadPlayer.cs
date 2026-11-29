using Gokko.Core;
using NAudio.CoreAudioApi;
using NAudio.Wave;
using NAudio.Wave.SampleProviders;

namespace Gokko.Win;

/// <summary>出力デバイス（WASAPI 共有モード）へ <see cref="PadMixer"/> の音を流す。</summary>
public sealed class PadPlayer : IDisposable
{
    private sealed class MixerProvider : ISampleProvider
    {
        private readonly PadMixer _mixer;
        public MixerProvider(PadMixer mixer) => _mixer = mixer;
        public WaveFormat WaveFormat { get; } = WaveFormat.CreateIeeeFloatWaveFormat(PadClip.SampleRate, 2);
        public int Read(float[] buffer, int offset, int count) => _mixer.Read(buffer, offset, count);
    }

    private WasapiOut? _out;
    private MMDevice? _dev;

    public PadMixer Mixer { get; } = new();

    /// <summary>出力が開かれている。</summary>
    public bool Running => _out != null;

    /// <summary>開いた出力の形式（診断用）。</summary>
    public string Info { get; private set; } = "";

    public sealed record Device(string Id, string Name);

    public static List<Device> Devices()
    {
        var list = new List<Device>();
        try
        {
            using var en = new MMDeviceEnumerator();
            foreach (var d in en.EnumerateAudioEndPoints(DataFlow.Render, DeviceState.Active))
                list.Add(new Device(d.ID, d.FriendlyName));
        }
        catch (Exception) { }
        return list.OrderBy(d => d.Name, StringComparer.CurrentCultureIgnoreCase).ToList();
    }

    /// <summary>
    /// デバイスが答えた形式（MixFormat）そのままの形で音を渡す（LokuOnX の OutputDevice と同じ方式）。
    /// 形式が少しでも違うと NAudio が自動変換に入り、音が壊れたり「Value does not fall within the expected range」で開けなかったりする。
    /// </summary>
    private sealed class RenderProvider : IWaveProvider
    {
        private readonly ISampleProvider _src;
        private readonly int _ch, _bits;
        private readonly bool _isFloat;
        private float[] _scratch = Array.Empty<float>();

        public RenderProvider(ISampleProvider src, WaveFormat fmt)
        {
            _src = src;
            _ch = fmt.Channels;
            _bits = fmt.BitsPerSample;
            WaveFormat = fmt;
            _isFloat = fmt.Encoding == WaveFormatEncoding.IeeeFloat
                || (fmt is WaveFormatExtensible ex && ex.SubFormat == new Guid("00000003-0000-0010-8000-00aa00389b71"));
        }

        public WaveFormat WaveFormat { get; }

        public int Read(byte[] buffer, int offset, int count)
        {
            var frameBytes = _bits / 8 * _ch;
            var frames = count / frameBytes;
            var samples = frames * _ch;
            if (_scratch.Length < samples) _scratch = new float[samples];
            var got = _src.Read(_scratch, 0, samples);
            if (got < samples) Array.Clear(_scratch, got, samples - got);
            if (_isFloat && _bits == 32)
            {
                Buffer.BlockCopy(_scratch, 0, buffer, offset, samples * 4);
            }
            else
            {
                var o = offset;
                for (var i = 0; i < samples; i++)
                {
                    var v = _scratch[i];
                    if (!float.IsFinite(v)) v = 0f;
                    if (v > 1f) v = 1f; else if (v < -1f) v = -1f;
                    switch (_bits)
                    {
                        case 16: { var x = (short)Math.Round(v * 32767f); buffer[o++] = (byte)x; buffer[o++] = (byte)(x >> 8); break; }
                        case 24: { var x = (int)Math.Round(v * 8388607f); buffer[o++] = (byte)x; buffer[o++] = (byte)(x >> 8); buffer[o++] = (byte)(x >> 16); break; }
                        default: { var x = (int)Math.Round(v * 2147483647.0); buffer[o++] = (byte)x; buffer[o++] = (byte)(x >> 8); buffer[o++] = (byte)(x >> 16); buffer[o++] = (byte)(x >> 24); break; }
                    }
                }
            }
            var used = frames * frameBytes;
            for (var i = used; i < count; i++) buffer[offset + i] = 0;
            return count;
        }
    }

    /// <summary>出力を開始する（すでに動いていれば作り直す）。deviceId が空なら既定の出力。失敗したら理由を返す（成功は null）。</summary>
    public string? Start(string deviceId)
    {
        Stop();
        // 受け付けない機器（Bluetooth など）があるので、(イベント駆動, バッファms) を変えながら最大5通り試す。
        var attempts = new (bool Event, int Ms)[] { (true, 60), (true, 120), (true, 250), (false, 120), (false, 300) };
        var last = "";
        foreach (var (ev, ms) in attempts)
        {
            MMDevice? dev = null;
            WasapiOut? o = null;
            try
            {
                using var en = new MMDeviceEnumerator();
                try { dev = deviceId.Length > 0 ? en.GetDevice(deviceId) : en.GetDefaultAudioEndpoint(DataFlow.Render, Role.Multimedia); }
                catch (Exception) { dev = en.GetDefaultAudioEndpoint(DataFlow.Render, Role.Multimedia); }
                var mix = dev.AudioClient.MixFormat;
                var okFormat = (mix.Encoding == WaveFormatEncoding.IeeeFloat || mix.Encoding == WaveFormatEncoding.Pcm || mix is WaveFormatExtensible)
                    && mix.BitsPerSample is 16 or 24 or 32;
                var fmt = okFormat ? mix : WaveFormat.CreateIeeeFloatWaveFormat(mix.SampleRate, mix.Channels);
                ISampleProvider sp = new MixerProvider(Mixer);
                if (fmt.SampleRate != PadClip.SampleRate) sp = new WdlResamplingSampleProvider(sp, fmt.SampleRate);
                if (fmt.Channels == 1) sp = new StereoToMonoSampleProvider(sp);
                else if (fmt.Channels > 2)
                {
                    var mux = new MultiplexingSampleProvider(new[] { sp }, fmt.Channels);
                    mux.ConnectInputToOutput(0, 0);
                    mux.ConnectInputToOutput(1, 1);
                    sp = mux;
                }
                o = new WasapiOut(dev, AudioClientShareMode.Shared, ev, ms);
                o.Init(new RenderProvider(sp, fmt));
                o.Play();
                _out = o;
                _dev = dev;
                Info = $"{dev.FriendlyName}: {fmt.SampleRate} Hz・{fmt.Channels}ch・{fmt.BitsPerSample}bit・{(ev ? "イベント" : "ポーリング")} {ms}ms";
                return null;
            }
            catch (Exception ex)
            {
                last = ex.Message;
                try { o?.Dispose(); } catch (Exception) { }
                try { dev?.Dispose(); } catch (Exception) { }
            }
        }
        return last;
    }

    public void Stop()
    {
        var o = _out;
        _out = null;
        if (o == null) return;
        try { o.Stop(); } catch (Exception) { }
        try { o.Dispose(); } catch (Exception) { }
        try { _dev?.Dispose(); } catch (Exception) { }
        _dev = null;
    }

    public void Dispose() => Stop();
}
