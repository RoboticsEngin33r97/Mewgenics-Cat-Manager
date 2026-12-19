using Microsoft.Win32;

namespace CatManager.WPF.Services;

public sealed class DialogService
{
    public string? PickSaveFile(string? initialDirectory)
    {
        var dlg = new OpenFileDialog
        {
            Title = "Open a Mewgenics save (it is only read, never changed)",
            Filter = "Mewgenics saves (*.sav;*.savbackup)|*.sav;*.savbackup|All files (*.*)|*.*",
            InitialDirectory = initialDirectory is not null && Directory.Exists(initialDirectory) ? initialDirectory : "",
        };
        return dlg.ShowDialog() == true ? dlg.FileName : null;
    }

    public string? PickGamePackage()
    {
        var dlg = new OpenFileDialog { Title = "Locate resources.gpak in the Mewgenics folder", Filter = "resources.gpak|resources.gpak|All files (*.*)|*.*" };
        return dlg.ShowDialog() == true ? dlg.FileName : null;
    }

    /// <summary>Where to save a photo; PNG.</summary>
    public string? PickPhotoFile(string suggestedName)
    {
        var dlg = new SaveFileDialog
        {
            Title = "Save the photo",
            Filter = "PNG image (*.png)|*.png",
            DefaultExt = ".png",
            AddExtension = true,
            FileName = string.Concat(suggestedName.Split(Path.GetInvalidFileNameChars())),
            InitialDirectory = Environment.GetFolderPath(Environment.SpecialFolder.MyPictures),
        };
        return dlg.ShowDialog() == true ? dlg.FileName : null;
    }

    /// <summary>Where to save an animated GIF.</summary>
    public string? PickGifFile(string suggestedName)
    {
        var dlg = new SaveFileDialog
        {
            Title = "Save the animation",
            Filter = "Animated GIF (*.gif)|*.gif",
            DefaultExt = ".gif",
            AddExtension = true,
            FileName = string.Concat(suggestedName.Split(Path.GetInvalidFileNameChars())),
            InitialDirectory = Environment.GetFolderPath(Environment.SpecialFolder.MyPictures),
        };
        return dlg.ShowDialog() == true ? dlg.FileName : null;
    }

    public string? AskText(string title, string prompt) => Views.TextPromptWindow.Ask(title, prompt);
}
