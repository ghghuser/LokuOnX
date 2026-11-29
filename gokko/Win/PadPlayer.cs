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

    /// <summary>出力を開始する（すでに動いていれば作り直す）。deviceId が空なら既定の出力。失敗したら理由を返す（成功は null）。</summary>
    public string? Start(string deviceId)
    {
        Stop();
        try
        {
            using var en = new MMDeviceEnumerator();
            MMDevice dev;
            try { dev = deviceId.Length > 0 ? en.GetDevice(deviceId) : en.GetDefaultAudioEndpoint(DataFlow.Render, Role.Multimedia); }
            catch (Exception) { dev = en.GetDefaultAudioEndpoint(DataFlow.Render, Role.Multimedia); }
            // NAudio の自動変換（DMO リサンプラー）には頼らず、デバイスの形式（周波数・チャンネル数・ビット数）に自分で合わせる。
            var mix = dev.AudioClient.MixFormat;
            ISampleProvider sp = new MixerProvider(Mixer);
            if (mix.SampleRate != PadClip.SampleRate) sp = new WdlResamplingSampleProvider(sp, mix.SampleRate);
            if (mix.Channels == 1) sp = new StereoToMonoSampleProvider(sp);
            else if (mix.Channels > 2)
            {
                var mux = new MultiplexingSampleProvider(new[] { sp }, mix.Channels);
                mux.ConnectInputToOutput(0, 0);
                mux.ConnectInputToOutput(1, 1);
                sp = mux;
            }
            IWaveProvider wp = mix.Encoding == WaveFormatEncoding.IeeeFloat || (mix.BitsPerSample == 32 && mix.Encoding == WaveFormatEncoding.Extensible)
                ? new SampleToWaveProvider(sp)
                : mix.BitsPerSample == 24 ? new SampleToWaveProvider24(sp) : new SampleToWaveProvider16(sp);
            var o = new WasapiOut(dev, AudioClientShareMode.Shared, false, 80);
            o.Init(wp);
            o.Play();
            _out = o;
            Info = $"{dev.FriendlyName}: {mix.SampleRate} Hz・{mix.Channels}ch・{mix.BitsPerSample}bit";
            return null;
        }
        catch (Exception ex)
        {
            return ex.Message;
        }
    }

    public void Stop()
    {
        var o = _out;
        _out = null;
        if (o == null) return;
        try { o.Stop(); } catch (Exception) { }
        try { o.Dispose(); } catch (Exception) { }
    }

    public void Dispose() => Stop();
}
