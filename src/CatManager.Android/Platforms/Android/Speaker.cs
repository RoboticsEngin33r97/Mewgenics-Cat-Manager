using Android.Media;

namespace CatManager.Phone;

/// <summary>Plays samples straight from memory; no sound file ever exists on the phone.</summary>
internal sealed class Speaker
{
    public const int Rate = 44100;
    private readonly Lock _lock = new();
    private readonly HashSet<AudioTrack> _playing = [];

    /// <summary>Starts a sound and returns its length in seconds; 0 when the phone could not play it.</summary>
    public double Play(float[] samples)
    {
        var pcm = Array.ConvertAll(samples, s => (short)(Math.Clamp(s, -1f, 1f) * short.MaxValue));
        var track = new AudioTrack.Builder()
            .SetAudioAttributes(new AudioAttributes.Builder().SetUsage(AudioUsageKind.Game)!.SetContentType(AudioContentType.Sonification)!.Build()!)
            .SetAudioFormat(new AudioFormat.Builder().SetEncoding(Encoding.Pcm16bit)!.SetSampleRate(Rate)!.SetChannelMask(ChannelOut.Mono)!.Build()!)
            .SetTransferMode(AudioTrackMode.Static)
            .SetBufferSizeInBytes(pcm.Length * sizeof(short))
            .Build();
        if (track.Write(pcm, 0, pcm.Length) != pcm.Length)
        {
            track.Release();
            return 0;
        }

        var seconds = (double)pcm.Length / Rate;
        lock (_lock)
        {
            _playing.Add(track);
        }

        track.Play();
        _ = Task.Delay(TimeSpan.FromSeconds(seconds + 0.3)).ContinueWith(_ => Release(track), TaskScheduler.Default);
        return seconds;
    }

    public void StopAll()
    {
        AudioTrack[] all;
        lock (_lock)
        {
            all = [.. _playing];
        }

        foreach (var t in all)
        {
            Release(t);
        }
    }

    private void Release(AudioTrack track)
    {
        lock (_lock)
        {
            if (!_playing.Remove(track))
            {
                return;
            }
        }

        track.Release();
        track.Dispose();
    }
}
