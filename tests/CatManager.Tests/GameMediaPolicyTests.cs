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
        // The one approved exception: the README's screenshots of the app itself (README "Legal"). They must stay PNG
        // screenshots in docs/images; any other picture, sound or game file in the sources still fails.
        var screenshots = Path.Combine("docs", "images");
        var other = media.Where(m => !(string.Equals(Path.GetDirectoryName(m), screenshots, StringComparison.OrdinalIgnoreCase)
            && Path.GetExtension(m).Equals(".png", StringComparison.OrdinalIgnoreCase))).ToList();
        Assert.True(other.Count == 0, "Game media in the sources: " + string.Join(", ", other));
    }
}

public class ArchivePathsTests
{
    private static readonly string Root = Path.Combine(Path.GetTempPath(), "catmanager-out");

    [Theory]
    [InlineData("data/classes.gon", "data", "classes.gon")]
    [InlineData("data\\text\\en.csv", "data", "text", "en.csv")]
    [InlineData("readme.txt", "readme.txt")]
    public void Ordinary_names_stay_inside_the_folder(string name, params string[] expected)
    {
        Assert.Equal(Path.Combine([Path.GetFullPath(Root), .. expected]), ArchivePaths.ResolveInside(Root, name));
    }

    [Theory]
    [InlineData("../evil.txt")]
    [InlineData("..\\evil.txt")]
    [InlineData("data/../../evil.txt")]
    [InlineData("data/./x.txt")]
    [InlineData("/etc/passwd.txt")]
    [InlineData("\\Windows\\win.ini")]
    [InlineData("C:\\Windows\\win.ini")]
    [InlineData("C:evil.txt")]
    [InlineData("\\\\server\\share\\x.txt")]
    [InlineData("//server/share/x.txt")]
    [InlineData("data//x.txt")]
    [InlineData("x.txt:stream")]
    [InlineData("CON.txt")]
    [InlineData("data/nul")]
    [InlineData("data/x.txt.")]
    [InlineData("data/x.txt ")]
    [InlineData("a\0b.txt")]
    [InlineData("")]
    [InlineData(" ")]
    public void Names_that_could_leave_the_folder_are_refused(string name)
    {
        Assert.Null(ArchivePaths.ResolveInside(Root, name));
    }

    [Fact]
    public void A_sibling_folder_with_the_same_prefix_is_not_inside()
    {
        // "out" + "-evil" shares the root's text prefix; only a separator-terminated root counts.
        Assert.Null(ArchivePaths.ResolveInside(Root, "../catmanager-out-evil/x.txt"));
    }
}
