using CatManager.Sync;
using SkiaSharp.Views.Maui.Controls.Hosting;

namespace CatManager.Phone;

public static class MauiProgram
{
    public static MauiApp CreateMauiApp() => MauiApp.CreateBuilder().UseMauiApp<App>().UseSkiaSharp().Build();
}

public sealed partial class App : Application
{
    private static string? _offered;

    /// <summary>A pairing link arrived from the camera; raised on the UI thread. See <see cref="TakeLink"/>.</summary>
    internal static event Action? LinkOffered;

    internal static void OfferLink(string link)
    {
        _offered = link;
        LinkOffered?.Invoke();
    }

    /// <summary>The link waiting to be shown to the user, once.</summary>
    internal static PairingLink? TakeLink()
    {
        var link = PairingLink.Parse(_offered);
        _offered = null;
        return link;
    }

    protected override Window CreateWindow(IActivationState? activationState)
    {
        UserAppTheme = AppTheme.Dark;
        var session = new PhoneSession();
        var pages = new NavigationPage(new CatListPage(session)) { BarBackgroundColor = Look.Card, BarTextColor = Look.Text };
        var window = new Window(pages) { Title = "Cat Manager" };
        window.Resumed += (_, _) => session.Resumed();
        return window;
    }
}
