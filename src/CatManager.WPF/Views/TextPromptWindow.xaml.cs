using System.Windows;

namespace CatManager.WPF.Views;

public partial class TextPromptWindow
{
    public TextPromptWindow() => InitializeComponent();

    public static string? Ask(string title, string prompt)
    {
        var w = new TextPromptWindow { Title = title, Owner = Application.Current.MainWindow };
        w.PromptText.Text = prompt;
        w.Loaded += (_, _) => w.Input.Focus();
        return w.ShowDialog() == true ? w.Input.Text : null;
    }

    private void OnOk(object sender, RoutedEventArgs e) => DialogResult = true;
}
