using System.ComponentModel;
using System.Windows;
using System.Windows.Threading;
using CatManager.WPF.ViewModels;

namespace CatManager.WPF.Views;

public partial class RegistryView
{
    private RegistryViewModel? _vm;

    public RegistryView()
    {
        InitializeComponent();
        DataContextChanged += OnDataContextChanged;
        Unloaded += (_, _) => Attach(null);
        Loaded += (_, _) => Attach(DataContext as RegistryViewModel);
    }

    private void OnDataContextChanged(object sender, DependencyPropertyChangedEventArgs e) => Attach(e.NewValue as RegistryViewModel);

    private void Attach(RegistryViewModel? vm)
    {
        if (_vm is not null)
        {
            _vm.SearchFocusRequested -= OnFocusSearch;
            _vm.PropertyChanged -= OnModeChanged;
            foreach (var c in _vm.Columns)
            {
                c.PropertyChanged -= OnColumnChanged;
            }
        }

        _vm = vm;
        if (vm is null)
        {
            return;
        }

        vm.SearchFocusRequested += OnFocusSearch;
        vm.PropertyChanged += OnModeChanged;
        foreach (var c in vm.Columns)
        {
            c.PropertyChanged += OnColumnChanged;
        }

        ApplyColumns();
    }

    private void OnColumnChanged(object? sender, PropertyChangedEventArgs e) => ApplyColumns();

    private void OnModeChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(RegistryViewModel.ShowAdvanced))
        {
            ApplyColumns();
        }
    }

    /// <summary>DataGrid columns are not in the visual tree, so visibility is applied here by SortMemberPath.</summary>
    private void ApplyColumns()
    {
        if (_vm is null)
        {
            return;
        }

        FilterColumn.Width = new GridLength(_vm.ShowAdvanced ? 270 : 225);
        var visible = _vm.Columns.ToDictionary(c => c.Key, c => c.IsVisible && (_vm.ShowAdvanced || RegistryViewModel.SimpleColumns.Contains(c.Key)));
        foreach (var col in Grid.Columns)
        {
            col.Visibility = visible.GetValueOrDefault(col.SortMemberPath, true) ? Visibility.Visible : Visibility.Collapsed;
        }
    }

    /// <summary>Dims rows of dead and departed cats (done here so the theme's own row style stays intact).</summary>
    private void OnLoadingRow(object? sender, System.Windows.Controls.DataGridRowEventArgs e) =>
        e.Row.Opacity = e.Row.Item is CatRowViewModel { StatusKind: CatStatus.Dead or CatStatus.Departed } ? 0.6 : 1.0;

    private void OnFocusSearch(object? sender, EventArgs e) =>
        Dispatcher.BeginInvoke(DispatcherPriority.Input, () =>
        {
            SearchBox.Focus();
            SearchBox.SelectAll();
        });
}
