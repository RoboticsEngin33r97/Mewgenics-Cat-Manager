namespace CatManager.GameData.Audio;

/// <summary>Changes the playback rate of a clip by linear interpolation, the way a game engine's "pitch" works.</summary>
public static class Resampler
{
    /// <summary>
    /// Returns the clip as mono samples at <paramref name="outputRate"/>, played <paramref name="pitch"/> times as fast:
    /// pitch 2 is an octave higher and half as long. Channels are averaged.
    /// </summary>
    public static float[] ToMono(AudioClip clip, double pitch, int outputRate, float volume = 1)
    {
        ArgumentNullException.ThrowIfNull(clip);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(pitch);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(outputRate);
        var ch = Math.Max(1, clip.Channels);
        var frames = clip.Samples.Length / ch;
        if (frames == 0)
        {
            return [];
        }

        var step = clip.SampleRate * pitch / outputRate;
        var count = (int)Math.Floor((frames - 1) / step) + 1;
        var output = new float[count];
        for (var i = 0; i < count; i++)
        {
            var pos = i * step;
            var a = (int)pos;
            var b = Math.Min(a + 1, frames - 1);
            var t = (float)(pos - a);
            output[i] = volume * (((1 - t) * Mono(clip.Samples, a, ch)) + (t * Mono(clip.Samples, b, ch)));
        }

        return output;
    }

    private static float Mono(float[] s, int frame, int ch)
    {
        if (ch == 1)
        {
            return s[frame];
        }

        var sum = 0f;
        for (var c = 0; c < ch; c++)
        {
            sum += s[(frame * ch) + c];
        }

        return sum / ch;
    }
}
