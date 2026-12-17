using CatManager.GameData;
using Xunit;

namespace CatManager.Tests;

public class GameMediaPolicyTests
{
    [Theory]
    [InlineData("data/catquotes.gon", true)]
    [InlineData("data/text/combined.csv", true)]
    [InlineData("audio/combat_sfx.gon", true)]
    [InlineData("audio/combat_sfx/cat_scratchear_01.wav", false)]
    [InlineData("audio/voices/female1/normal01.WAV", false)]
    [InlineData("audio/music/theme.ogg", false)]
    [InlineData("swfs/catparts.swf", false)]
    [InlineData("swfs/ability_icons.swf", false)]
    [InlineData("textures/palette.png", false)]
    [InlineData("fonts/game.ttf", false)]
    [InlineData("noextension", false)]
    public void Only_text_data_may_be_exported(string entry, bool allowed) =>
        Assert.Equal(allowed, GameMediaPolicy.MayExport(entry));

    private static readonly string[] MediaExtensions =
        [".wav", ".ogg", ".mp3", ".bank", ".swf", ".png", ".jpg", ".jpeg", ".dds", ".gif", ".bmp", ".gpak", ".ttf", ".otf"];

    [Fact]
    public void The_project_sources_contain_no_game_media()
    {
        var root = new DirectoryInfo(AppContext.BaseDirectory);
        while (root is not null && !File.Exists(Path.Combine(root.FullName, "MewgenicsCatManager.slnx")))
        {
            root = root.Parent;
        }

        Assert.NotNull(root);
        string[] skipped = ["bin", "obj", ".git", ".vs", "saves", "reference", "out", "TestResults"];
        var media = new List<string>();
        void Walk(DirectoryInfo d)
        {
            foreach (var f in d.EnumerateFiles())
            {
                if (MediaExtensions.Contains(f.Extension, StringComparer.OrdinalIgnoreCase))
                {
                    media.Add(Path.GetRelativePath(root.FullName, f.FullName));
                }
            }

            foreach (var sub in d.EnumerateDirectories().Where(s => !skipped.Contains(s.Name, StringComparer.OrdinalIgnoreCase)))
            {
                Walk(sub);
            }
        }

        Walk(root);
        Assert.Empty(media);
    }
}
