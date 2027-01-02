using System.IO;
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
        Controls.DropDownFixes.Register();
        DispatcherUnhandledException += OnUnhandled;
        TaskScheduler.UnobservedTaskException += OnUnobservedTask;
        AppDomain.CurrentDomain.UnhandledException += OnFatal;
        try
        {
            await StartAsync();
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            // Nothing is shown yet: say what went wrong instead of vanishing.
            Report("Mewgenics Cat Manager could not start", ex);
            Shutdown(1);
        }
    }

    private async Task StartAsync()
    {
        var services = new ServiceCollection();
        services.AddLogging(b => b.AddProvider(new FileLoggerProvider()).SetMinimumLevel(LogLevel.Information));
        services.AddSingleton(new SettingsStore());
        services.AddSingleton<SettingsService>();
        services.AddSingleton<ISaveReader, SaveFileReader>();
        services.AddSingleton<IUserMetadataStore>(_ => new SqliteUserMetadataStore());
        services.AddSingleton<ITeamStore>(_ => new SqliteTeamStore());
        services.AddSingleton<GameCatalogService>();
        services.AddSingleton<Portraits.PortraitService>();
        services.AddSingleton<CatVoiceService>();
        services.AddSingleton<RadioService>();
        services.AddSingleton<RadioViewModel>();
        services.AddSingleton<Portraits.GameIconService>();
        services.AddSingleton<Portraits.CatPhotoService>();
        services.AddSingleton<CatManager.SaveParser.TeamHistoryReader>();
        services.AddSingleton<PhotoStudioViewModel>();
        services.AddSingleton<LifecycleViewModel>();
        services.AddSingleton<ColonyService>();
        services.AddSingleton<PhoneSyncService>();
        services.AddSingleton<DialogService>();
        services.AddSingleton<SaveWatcher>();
        services.AddSingleton<TodayViewModel>();
        services.AddSingleton<DashboardViewModel>();
        services.AddSingleton<CatDetailsViewModel>();
        services.AddSingleton<FamilyTreeViewModel>();
        services.AddSingleton<GeneticAnalysisViewModel>();
        services.AddSingleton<BreedingPlannerViewModel>();
        services.AddSingleton<PairRankingViewModel>();
        services.AddSingleton<ClassAdvisorViewModel>();
        services.AddSingleton<KeepOrGiveViewModel>();
        services.AddSingleton<TeamBuilderViewModel>();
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
        _services.GetRequiredService<PhoneSyncService>().StartIfEnabled();
    }

    protected override void OnExit(ExitEventArgs e)
    {
        _services?.Dispose();
        base.OnExit(e);
    }

    [LoggerMessage(Level = LogLevel.Error, Message = "Unhandled UI exception")]
    private static partial void LogUnhandled(ILogger logger, Exception ex);

    [LoggerMessage(Level = LogLevel.Error, Message = "Unobserved background task exception")]
    private static partial void LogUnobserved(ILogger logger, Exception ex);

    [LoggerMessage(Level = LogLevel.Critical, Message = "Fatal exception")]
    private static partial void LogFatal(ILogger logger, Exception ex);

    private ILogger? Log => _services?.GetService<ILoggerFactory>()?.CreateLogger("Unhandled");

    /// <summary>A background task failed and nobody awaited it: log it; the app carries on.</summary>
    private void OnUnobservedTask(object? sender, UnobservedTaskExceptionEventArgs e)
    {
        if (Log is { } log)
        {
            LogUnobserved(log, e.Exception);
        }

        e.SetObserved();
    }

    /// <summary>An exception on a thread other than the UI one ends the process: write it down first.</summary>
    private void OnFatal(object sender, UnhandledExceptionEventArgs e)
    {
        if (e.ExceptionObject is Exception ex)
        {
            if (Log is { } log)
            {
                LogFatal(log, ex);
            }

            Report("Mewgenics Cat Manager has to close", ex);
        }
    }

    /// <summary>Writes the error to crash.log in the log folder (works without the logger) and shows it.</summary>
    private static void Report(string title, Exception ex)
    {
        try
        {
            Directory.CreateDirectory(AppPaths.LogDirectory);
            File.AppendAllText(Path.Combine(AppPaths.LogDirectory, "crash.log"),
                $"{DateTime.Now:yyyy-MM-dd HH:mm:ss} {title}{Environment.NewLine}{ex}{Environment.NewLine}{Environment.NewLine}");
        }
        catch (Exception io) when (io is IOException or UnauthorizedAccessException)
        {
            // The message box below still tells the user.
        }

        MessageBox.Show($"{title}:\n\n{ex.Message}\n\nDetails are in the log folder:\n{AppPaths.LogDirectory}",
            "Mewgenics Cat Manager", MessageBoxButton.OK, MessageBoxImage.Error);
    }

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
