using CatManager.Core.Models;
using CatManager.GameData.CatArt;

namespace CatManager.GameData.Audio;

/// <summary>Turns what a cat wants to say into samples ready to play: picks a file of the group, at the cat's own pitch.</summary>
public sealed class CatSounds(CatVoiceLibrary library, Random rng)
{
    private readonly Lock _lock = new();

    /// <summary>The mono samples of each sound to start; empty when the cat has no such sound.</summary>
    public IReadOnlyList<float[]> Samples(CatAppearance appearance, CatSoundRequest request, int outputRate)
    {
        ArgumentNullException.ThrowIfNull(appearance);
        ArgumentNullException.ThrowIfNull(request);
        if (request.IsEffect)
        {
            return library.Effects is { } bank ? [.. bank.Resolve(request.Group).Select(g => Pick(bank.Folder, g.Files, g.Pitch, g.Volume, 1, outputRate)).OfType<float[]>()] : [];
        }

        return !string.IsNullOrEmpty(appearance.Voice) && library.Voice(appearance.Voice) is { } voice && voice.Group(request.Group) is { } group
            && Pick(voice.Folder, group.Files, group.Pitch, group.Volume, appearance.VoicePitch is > 0 and < 10 ? appearance.VoicePitch : 1, outputRate) is { } samples ? [samples] : [];
    }

    private float[]? Pick(string folder, IReadOnlyList<string> files, (double Min, double Max) pitches, (double Min, double Max) volumes, double pitch, int outputRate)
    {
        if (files.Count == 0)
        {
            return null;
        }

        string file;
        double at;
        float volume;
        lock (_lock)
        {
            file = files[rng.Next(files.Count)];
            at = pitch * Between(pitches);
            volume = (float)Between(volumes);
        }

        return library.Clip(folder, file) is { } clip && Resampler.ToMono(clip, at, outputRate, volume) is { Length: > 0 } samples ? samples : null;
    }

    private double Between((double Min, double Max) range) => range.Min + (rng.NextDouble() * (range.Max - range.Min));
}
