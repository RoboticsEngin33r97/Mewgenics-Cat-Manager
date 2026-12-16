using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using CatManager.WPF.ViewModels;

namespace CatManager.WPF.Views;

public partial class FamilyTreeView : UserControl
{
    private FamilyTreeViewModel? _vm;

    public FamilyTreeView()
    {
        InitializeComponent();
        DataContextChanged += (_, _) => Attach(DataContext as FamilyTreeViewModel);
        Loaded += (_, _) =>
        {
            Attach(DataContext as FamilyTreeViewModel);
            Viewport.RequestFit();
        };
        Unloaded += (_, _) => Attach(null);
    }

    private void Attach(FamilyTreeViewModel? vm)
    {
        if (ReferenceEquals(vm, _vm))
        {
            return;
        }

        if (_vm is not null)
        {
            _vm.FitRequested -= OnFit;
            _vm.CenterRequested -= OnCenter;
        }

        _vm = vm;
        if (_vm is not null)
        {
            _vm.FitRequested += OnFit;
            _vm.CenterRequested += OnCenter;
        }
    }

    private void OnFit(object? sender, EventArgs e) => Dispatcher.BeginInvoke(DispatcherPriority.ContextIdle, Viewport.RequestFit);

    private void OnCenter(object? sender, Point p) => Later(() => Viewport.CenterOn(p, Math.Max(Viewport.Zoom, 0.6)));

    /// <summary>Runs after the new layout has been measured, so the drawing has its final size.</summary>
    private void Later(Action action) => Dispatcher.BeginInvoke(DispatcherPriority.ContextIdle, action);
}
