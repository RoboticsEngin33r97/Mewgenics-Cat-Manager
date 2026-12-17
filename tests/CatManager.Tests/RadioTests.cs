using CatManager.GameData;
using CatManager.GameData.Audio;
using CatManager.Tests.Support;
using Xunit;

namespace CatManager.Tests;

public class RadioTests
{
    // Written for the test in the layout of the game's audio/music/radio.gon; not taken from the game.
    private const string RadioGon = """
        all [
            first_song
            ballad_of_d_claude
            //later_song
            fleas_and_parasites_v1
            missing_file
        ]
        locked [
            later_song //some area
        ]
        """;

    [Fact]
    public void Starting_songs_come_first_and_locked_songs_are_marked()
    {
        var songs = RadioLibrary.Parse(RadioGon, e => !e.Contains("missing", StringComparison.Ordinal));
        Assert.Equal(["first_song", "ballad_of_d_claude", "fleas_and_parasites_v1", "later_song"], songs.Select(s => s.Id));
        Assert.Equal([false, false, false, true], songs.Select(s => s.Locked));
        Assert.Equal("audio/music/radio/songs/later_song.ogg", songs[^1].Entry);
    }

    [Theory]
    [InlineData("ballad_of_d_claude", "Ballad of D Claude")]
    [InlineData("fleas_and_parasites_v1", "Fleas and Parasites")]
    [InlineData("9th_life", "9th Life")]
    [InlineData("the_legend_of_the_claw", "The Legend of the Claw")]
    public void Song_ids_become_titles(string id, string title) => Assert.Equal(title, RadioLibrary.Title(id));

    [Fact]
    public void Songs_are_not_exportable_game_media() =>
        Assert.False(GameMediaPolicy.MayExport("audio/music/radio/songs/first_song.ogg"));

    [GameInstalledFact]
    public void The_installed_game_radio_plays_from_memory()
    {
        var radio = RadioLibrary.Load(GpakArchive.Open(GameInstall.Package!));
        Assert.NotNull(radio);
        Assert.True(radio.Songs.Count(s => !s.Locked) >= 10);
        Assert.Contains(radio.Songs, s => s.Locked);

        using var song = radio.Open(radio.Songs[0]);
        Assert.True(song.SampleRate > 0 && song.Channels > 0);
        Assert.True(song.Duration > TimeSpan.FromSeconds(30), song.Duration.ToString());
        var buffer = new float[song.SampleRate * song.Channels];
        Assert.Equal(buffer.Length, song.Read(buffer, 0, buffer.Length));
        Assert.Contains(buffer, s => Math.Abs(s) > 0.001f);

        song.Position = song.Duration - TimeSpan.FromSeconds(1);
        var tail = 0;
        while (song.Read(buffer, 0, buffer.Length) is var n and > 0)
        {
            tail += n;
        }

        Assert.InRange(tail, 1, buffer.Length * 2);
    }
}
