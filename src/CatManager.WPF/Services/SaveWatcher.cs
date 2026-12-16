using System.Windows.Threading;

namespace CatManager.WPF.Services;

/// <summary>Raises <see cref="Changed"/> (on the UI thread, debounced) when the watched save file is rewritten.</summary>
public sealed class SaveWatcher : IDisposable
{
    private readonly DispatcherTimer _debounce;
    private FileSystemWatcher? _watcher;

    public SaveWatcher()
    {
        _debounce = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1.5) };
        _debounce.Tick += (_, _) =>
        {
            _debounce.Stop();
            Changed?.Invoke(this, EventArgs.Empty);
        };
    }

    public event EventHandler? Changed;

    public void Watch(string? path)
    {
        _watcher?.Dispose();
        _watcher = null;
        if (path is null || Path.GetDirectoryName(path) is not { } dir || !Directory.Exists(dir))
        {
            return;
        }

        _watcher = new FileSystemWatcher(dir, Path.GetFileName(path))
        {
            NotifyFilter = NotifyFilters.LastWrite | NotifyFilters.Size | NotifyFilters.FileName,
            EnableRaisingEvents = true,
        };
        _watcher.Changed += OnFileEvent;
        _watcher.Created += OnFileEvent;
        _watcher.Renamed += OnFileEvent;
    }

    private void OnFileEvent(object sender, FileSystemEventArgs e) =>
        _debounce.Dispatcher.BeginInvoke(() =>
        {
            _debounce.Stop();
            _debounce.Start();
        });

    public void Dispose()
    {
        _watcher?.Dispose();
        _debounce.Stop();
    }
}
