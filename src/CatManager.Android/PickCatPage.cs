using CatManager.Core.Colony;
using CatManager.Core.Models;
using CatManager.Skia;

namespace CatManager.Phone;

/// <summary>Chooses a parent. Beside each cat stands how inbred a kitten with the other parent would be.</summary>
internal sealed class PickCatPage : ContentPage
{
    private readonly PhoneCats _cats;
    private readonly CatId? _mate;
    private readonly Entry _search = new() { Placeholder = "Search name or class", ClearButtonVisibility = ClearButtonVisibility.WhileEditing };
    private readonly Microsoft.Maui.Controls.Switch _possible = new() { IsToggled = true, VerticalOptions = LayoutOptions.Center };
    private readonly CollectionView _list = new() { SelectionMode = SelectionMode.None, ItemSizingStrategy = ItemSizingStrategy.MeasureFirstItem };
    private bool _done;
    private int _turn;

    public PickCatPage(PhoneCats cats, CatId? mate, Action<CatId> picked)
    {
        _cats = cats;
        _mate = mate;
        Title = "Choose a parent";
        BackgroundColor = Look.Back;
        _search.TextChanged += async (_, _) =>
        {
            var turn = ++_turn;
            await Task.Delay(200);
            if (turn == _turn)
            {
                Fill();
            }
        };
        _possible.Toggled += (_, _) => Fill();
        _list.EmptyView = Look.Label("No cat fits. Turn off the switch to see all cats.", colour: Look.Muted);
        _list.ItemTemplate = new DataTemplate(() => new CatListPage.CatRowView(async row =>
        {
            if (!_done)
            {
                _done = true; // a double tap must not go back twice
                picked(row.Cat.Id);
                await Navigation.PopAsync();
            }
        }));

        var only = new Grid { ColumnDefinitions = [new(GridLength.Star), new(GridLength.Auto)] };
        var says = Look.Label(mate is null ? "Only cats living here" : "Only cats living here that can pair with the other", colour: Look.Muted);
        says.VerticalOptions = LayoutOptions.Center;
        only.Add(says);
        only.Add(_possible, 1);
        var grid = new Grid { Padding = new Thickness(12, 4, 12, 0), RowSpacing = 4, RowDefinitions = [new(GridLength.Auto), new(GridLength.Auto), new(GridLength.Star)] };
        grid.Add(_search);
        grid.Add(only, 0, 1);
        grid.Add(_list, 0, 2);
        Content = grid;
        Fill();
    }

    private void Fill()
    {
        if (_cats is not { Colony: { } colony, Planner: { } planner })
        {
            return;
        }

        var mate = _mate is { } id ? colony.Cats.GetValueOrDefault(id) : null;
        _list.ItemsSource = planner.Candidates(mate, _search.Text, _possible.IsToggled)
            .Select(c => CatListPage.Row(c, colony, _cats, mate is null ? null : planner.InbreedingText(mate.Id, c.Id))).ToList();
    }
}
