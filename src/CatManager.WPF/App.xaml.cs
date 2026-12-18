using System.Windows;
using System.Windows.Threading;
using CatManager.Core.Abstractions;
using CatManager.Infrastructure;
using CatManager.SaveParser;
using CatManager.WPF.Services;
using CatManager.WPF.ViewModels;
using CatManager.WPF.Views;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace CatManager.WPF;

public partial class App
{
    private ServiceProvider? _services;

    /// <summary>The app's services, for controls that are created by XAML (animated cats, portraits).</summary>
    public static IServiceProvider? Services { get; private set; }

    protected override async void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        DispatcherUnhandledException += OnUnhandled;

        var services = new ServiceCollection();
        services.AddLogging(b => b.AddProvider(new FileLoggerProvider()).SetMinimumLevel(LogLevel.Information));
        services.AddSingleton(new SettingsStore());
        services.AddSingleton<SettingsService>();
        services.AddSingleton<ISaveReader, SaveFileReader>();
        services.AddSingleton<IUserMetadataStore>(_ => new SqliteUserMetadataStore());
        services.AddSingleton<GameCatalogService>();
        services.AddSingleton<Portraits.PortraitService>();
        services.AddSingleton<CatVoiceService>();
        services.AddSingleton<RadioService>();
        services.AddSingleton<RadioViewModel>();
        services.AddSingleton<Portraits.GameIconService>();
        services.AddSingleton<Portraits.CatPhotoService>();
        services.AddSingleton<PhotoStudioViewModel>();
        services.AddSingleton<LifecycleViewModel>();
        services.AddSingleton<ColonyService>();
        services.AddSingleton<DialogService>();
        services.AddSingleton<SaveWatcher>();
        services.AddSingleton<DashboardViewModel>();
        services.AddSingleton<CatDetailsViewModel>();
        services.AddSingleton<FamilyTreeViewModel>();
        services.AddSingleton<GeneticAnalysisViewModel>();
        services.AddSingleton<BreedingPlannerViewModel>();
        services.AddSingleton<PairRankingViewModel>();
        services.AddSingleton<ClassAdvisorViewModel>();
        services.AddSingleton<ColonyStatisticsViewModel>();
        services.AddSingleton<SettingsViewModel>();
        services.AddSingleton<MainViewModel>();
        _services = services.BuildServiceProvider();
        Services = _services;

        _services.GetRequiredService<SettingsService>().ApplyTheme();
        var vm = _services.GetRequiredService<MainViewModel>();
        var window = new MainWindow { DataContext = vm };
        MainWindow = window;
        window.Show();
        await vm.InitializeAsync();
    }

    protected override void OnExit(ExitEventArgs e)
    {
        _services?.Dispose();
        base.OnExit(e);
    }

    [LoggerMessage(Level = LogLevel.Error, Message = "Unhandled UI exception")]
    private static partial void LogUnhandled(ILogger logger, Exception ex);

    private void OnUnhandled(object sender, DispatcherUnhandledExceptionEventArgs e)
    {
        if (_services?.GetService<ILoggerFactory>()?.CreateLogger("Unhandled") is { } log)
        {
            LogUnhandled(log, e.Exception);
        }
        MessageBox.Show($"An unexpected error occurred:\n\n{e.Exception.Message}\n\nDetails are in the log folder:\n{AppPaths.LogDirectory}",
            "Mewgenics Cat Manager", MessageBoxButton.OK, MessageBoxImage.Error);
        e.Handled = true;
    }
}
