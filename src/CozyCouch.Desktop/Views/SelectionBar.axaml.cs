using System.ComponentModel;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.VisualTree;
using CozyCouch.Desktop.ViewModels;

namespace CozyCouch.Desktop.Views;

/// <summary>
/// The bar under a page of cards while some are selected: how many, a button for each thing they can do, and Cancel.
/// A button that stays keeps its element when the actions change, and so the focus on it.
/// </summary>
public partial class SelectionBar : UserControl
{
    private readonly List<Button> _buttons = [];
    private CardSelection? _selection;

    public SelectionBar()
    {
        InitializeComponent();
        DataContextChanged += (_, _) => Follow(this.IsAttachedToVisualTree() ? DataContext as CardSelection : null);
        AttachedToVisualTree += (_, _) => Follow(DataContext as CardSelection);
        DetachedFromVisualTree += (_, _) => Follow(null);
    }

    private void Follow(CardSelection? selection)
    {
        if (ReferenceEquals(_selection, selection)) return;

        if (_selection is not null) _selection.PropertyChanged -= OnSelectionChanged;
        _selection = selection;
        if (_selection is not null) _selection.PropertyChanged += OnSelectionChanged;
        Build();
    }

    private void OnSelectionChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(CardSelection.Actions)) Build();
    }

    // The buttons go between the count and Cancel, in the order of the actions. The same words keep the same button.
    private void Build()
    {
        var actions = _selection?.Actions ?? [];
        var kept = _buttons.ToDictionary(b => (string)b.Content!, StringComparer.Ordinal);
        foreach (var gone in _buttons.Where(b => actions.All(a => a.Header != (string)b.Content!)))
            Bar.Children.Remove(gone);

        _buttons.Clear();
        for (var i = 0; i < actions.Count; i++)
        {
            var header = actions[i].Header;
            if (!kept.TryGetValue(header, out var button)) button = Make(actions[i]);
            _buttons.Add(button);

            var at = i + 1; // after the count
            if (Bar.Children.IndexOf(button) == at) continue;

            Bar.Children.Remove(button);
            Bar.Children.Insert(at, button);
        }
    }

    private Button Make(MenuEntry entry)
    {
        var header = entry.Header;
        var button = new Button { Content = header, Margin = new(0, 0, 8, 4), VerticalAlignment = VerticalAlignment.Center };
        button.Classes.Add("small");
        button.Classes.Add("plain");
        if (entry.IsDanger) button.Classes.Add("danger");

        // The actions are made again on every change, so a button asks for the current one when it is pressed.
        MenuEntry? Current() => _selection?.Actions.FirstOrDefault(a => a.Header == header);

        if (entry.Submenu is null)
        {
            var running = false;
            button.Click += async (_, _) =>
            {
                // A second press while the first is still working would ask, or act, twice.
                if (running || Current()?.Run is not { } run) return;

                running = true;
                try
                {
                    await run();
                }
                finally
                {
                    running = false;
                }
            };
            return button;
        }

        var flyout = new MenuFlyout();
        flyout.Opening += (_, _) => flyout.ItemsSource = MenuViews.Items(Current()?.Submenu?.Invoke() ?? []);
        button.Flyout = flyout;
        return button;
    }
}
