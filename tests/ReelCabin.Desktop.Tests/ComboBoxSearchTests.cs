using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.VisualTree;
using ReelCabin.Core.Players;
using ReelCabin.Desktop.Controls;
using ReelCabin.Desktop.Tests.Support;
using ReelCabin.Desktop.ViewModels;
using ReelCabin.Desktop.Views;

namespace ReelCabin.Desktop.Tests;

public class ComboBoxSearchTests
{
    private static readonly string[] Genres =
    [
        "Any", "Action", "Adventure", "Animation", "Comedy", "Crime", "Drama",
        "Family", "Fantasy", "History", "Horror", "Science Fiction", "Thriller", "TV Movie", "War",
    ];

    [AvaloniaFact]
    public void TypingInOpenDropDown_FocusesMatchWithoutChangingSelectionUntilEnter()
    {
        var box = new ComboBox { ItemsSource = Genres, SelectedIndex = 0 };
        WithWindow(box, window =>
        {
            box.IsDropDownOpen = true;
            Ui.Flush();

            window.KeyTextInput("s");
            window.KeyTextInput("c");
            window.KeyTextInput("i");
            Ui.Flush();

            Assert.Equal(0, box.SelectedIndex);
            Assert.Equal("Science Fiction", FocusedLabel(window, box));

            window.KeyPressQwerty(PhysicalKey.Enter, RawInputModifiers.None);
            Ui.Flush();

            Assert.False(box.IsDropDownOpen);
            Assert.Equal("Science Fiction", box.SelectedItem);
        });
    }

    [AvaloniaFact]
    public void EscapeInOpenDropDownAfterTyping_CancelsAndKeepsOriginalSelection()
    {
        var box = new ComboBox { ItemsSource = Genres, SelectedIndex = 4 }; // Comedy
        WithWindow(box, window =>
        {
            box.IsDropDownOpen = true;
            Ui.Flush();

            window.KeyTextInput("h");
            window.KeyTextInput("o");
            Ui.Flush();
            Assert.Equal("Horror", FocusedLabel(window, box));

            window.KeyPressQwerty(PhysicalKey.Escape, RawInputModifiers.None);
            Ui.Flush();

            Assert.False(box.IsDropDownOpen);
            Assert.Equal("Comedy", box.SelectedItem);
        });
    }

    [AvaloniaFact]
    public void TypingPrefixRefinesMatch_AndRepeatsCycleFirstLetter()
    {
        var box = new ComboBox { ItemsSource = Genres, SelectedIndex = 0 };
        WithWindow(box, window =>
        {
            box.IsDropDownOpen = true;
            Ui.Flush();

            window.KeyTextInput("f");
            Ui.Flush();
            Assert.Equal("Family", FocusedLabel(window, box));

            window.KeyTextInput("a");
            Ui.Flush();
            Assert.Equal("Family", FocusedLabel(window, box));

            window.KeyTextInput("n");
            Ui.Flush();
            Assert.Equal("Fantasy", FocusedLabel(window, box));
        });

        var clock = new ManualClock();
        var previousClock = ComboBoxSearch.Clock;
        ComboBoxSearch.Clock = clock;
        try
        {
            var cycleBox = new ComboBox { ItemsSource = Genres, SelectedIndex = 0 };
            WithWindow(cycleBox, window =>
            {
                cycleBox.IsDropDownOpen = true;
                Ui.Flush();

                window.KeyTextInput("h");
                Ui.Flush();
                Assert.Equal("History", FocusedLabel(window, cycleBox));

                window.KeyTextInput("h");
                Ui.Flush();
                Assert.Equal("Horror", FocusedLabel(window, cycleBox));

                window.KeyTextInput("h");
                Ui.Flush();
                Assert.Equal("History", FocusedLabel(window, cycleBox));
            });
        }
        finally
        {
            ComboBoxSearch.Clock = previousClock;
        }
    }

    [AvaloniaFact]
    public void SpaceMidQuery_KeepsDropDownOpenAndMatchesMultiWordEntry()
    {
        var box = new ComboBox { ItemsSource = Genres, SelectedIndex = 0 };
        WithWindow(box, window =>
        {
            box.IsDropDownOpen = true;
            Ui.Flush();

            window.KeyTextInput("t");
            window.KeyTextInput("v");
            window.KeyPressQwerty(PhysicalKey.Space, RawInputModifiers.None);
            window.KeyTextInput(" ");
            window.KeyTextInput("m");
            Ui.Flush();

            Assert.True(box.IsDropDownOpen);
            Assert.Equal("TV Movie", FocusedLabel(window, box));
        });
    }

    [AvaloniaFact]
    public void SubstringFallback_MatchesRatingsAndLengthsAndMiddleWords()
    {
        var ratings = new[] { "Any", "★ 5+", "★ 6+", "★ 7+", "★ 8+", "★ 9+" };
        var box = new ComboBox { ItemsSource = ratings, SelectedIndex = 0 };
        WithWindow(box, window =>
        {
            box.IsDropDownOpen = true;
            Ui.Flush();

            window.KeyTextInput("7");
            Ui.Flush();
            Assert.Equal("★ 7+", FocusedLabel(window, box));
        });

        var genreBox = new ComboBox { ItemsSource = Genres, SelectedIndex = 0 };
        WithWindow(genreBox, window =>
        {
            genreBox.IsDropDownOpen = true;
            Ui.Flush();

            window.KeyTextInput("f");
            window.KeyTextInput("i");
            window.KeyTextInput("c");
            Ui.Flush();
            Assert.Equal("Science Fiction", FocusedLabel(window, genreBox));
        });
    }

    [AvaloniaFact]
    public void Backspace_TrimsQueryAndReMatches_AndDoesNotBubbleWhenOpen()
    {
        var box = new ComboBox { ItemsSource = Genres, SelectedIndex = 0 };
        var bubbledBack = false;
        WithWindow(box, window =>
        {
            window.KeyDown += (_, e) =>
            {
                if (e.Key == Key.Back) bubbledBack = true;
            };

            box.IsDropDownOpen = true;
            Ui.Flush();

            window.KeyTextInput("s");
            window.KeyTextInput("c");
            window.KeyTextInput("x");
            Ui.Flush();

            window.KeyPressQwerty(PhysicalKey.Backspace, RawInputModifiers.None);
            Ui.Flush();
            Assert.Equal("Science Fiction", FocusedLabel(window, box));

            // Clearing the query and pressing Backspace one extra time stays inside the open dropdown.
            window.KeyPressQwerty(PhysicalKey.Backspace, RawInputModifiers.None);
            window.KeyPressQwerty(PhysicalKey.Backspace, RawInputModifiers.None);
            window.KeyPressQwerty(PhysicalKey.Backspace, RawInputModifiers.None);
            Ui.Flush();
            Assert.False(bubbledBack);
        });
    }

    [AvaloniaFact]
    public void QueryResets_AfterResetDelay()
    {
        var clock = new ManualClock();
        var previousClock = ComboBoxSearch.Clock;
        ComboBoxSearch.Clock = clock;
        try
        {
            var box = new ComboBox { ItemsSource = Genres, SelectedIndex = 0 };
            WithWindow(box, window =>
            {
                box.IsDropDownOpen = true;
                Ui.Flush();

                window.KeyTextInput("c");
                Ui.Flush();
                Assert.Equal("Comedy", FocusedLabel(window, box));

                clock.Advance(ComboBoxSearch.ResetDelay + TimeSpan.FromMilliseconds(50));

                window.KeyTextInput("d");
                Ui.Flush();
                Assert.Equal("Drama", FocusedLabel(window, box));
            });
        }
        finally
        {
            ComboBoxSearch.Clock = previousClock;
        }
    }

    [AvaloniaFact]
    public void TypingWhenClosedAndFocused_SelectsMatchDirectly()
    {
        var box = new ComboBox { ItemsSource = Genres, SelectedIndex = 0 };
        WithWindow(box, window =>
        {
            box.Focus();
            Ui.Flush();

            window.KeyTextInput("t");
            window.KeyTextInput("h");
            Ui.Flush();

            Assert.Equal("Thriller", box.SelectedItem);
        });
    }

    [AvaloniaFact]
    public void FilterBarGenreMenu_InsideFlyout_SupportsStartTypingToSearch()
    {
        var vm = new FilterBarViewModel();
        vm.Offer(new FilterOptions(
            [new("Any", null), new("Action", "Action"), new("Comedy", "Comedy"), new("Science Fiction", "Science Fiction"), new("Thriller", "Thriller")],
            [], [], [new("Any", null)], [new("Any", null)]));

        var bar = new FilterBar { DataContext = vm };
        WithWindow(bar, window =>
        {
            var filtersButton = bar.FindControl<Button>("FiltersButton")!;
            filtersButton.Flyout!.ShowAt(filtersButton);
            Ui.Flush();

            var genreBox = window.GetVisualDescendants().OfType<ComboBox>()
                .Concat(bar.FindControl<StackPanel>("Panel")!.GetVisualDescendants().OfType<ComboBox>())
                .First(c => AutomationProperties.GetName(c) == "Genre");

            genreBox.IsDropDownOpen = true;
            Ui.Flush();

            window.KeyTextInput("s");
            window.KeyTextInput("c");
            Ui.Flush();

            Assert.Equal("Science Fiction", FocusedLabel(window, genreBox));

            window.KeyPressQwerty(PhysicalKey.Enter, RawInputModifiers.None);
            Ui.Flush();

            Assert.Equal("Science Fiction", vm.SelectedGenre?.Label);
        });
    }

    [AvaloniaFact]
    public void LongList_ScrollsAndFocusesMatchedRow()
    {
        var items = Enumerable.Range(1, 60).Select(i => $"Language {i:D2}").ToArray();
        var box = new ComboBox { ItemsSource = items, SelectedIndex = 0, MaxDropDownHeight = 200 };
        WithWindow(box, window =>
        {
            box.IsDropDownOpen = true;
            Ui.Flush();

            window.KeyTextInput("5");
            window.KeyTextInput("4");
            Ui.Flush();

            Assert.Equal("Language 54", FocusedLabel(window, box));
        });
    }

    [Fact]
    public void LabelOf_ReadsLabelNameEnumAndString()
    {
        Assert.Equal("Action", ComboBoxSearch.LabelOf(new FilterChoice("Action", "Action")));
        Assert.Equal("Season 2", ComboBoxSearch.LabelOf(new SeasonChoice("Season 2", [])));
        Assert.Equal("VLC", ComboBoxSearch.LabelOf(new PlayerInfo("vlc", "VLC", "vlc.exe", false)));
        Assert.Equal("Movies", ComboBoxSearch.LabelOf(MatchFilter.Movies));
        Assert.Equal("Plain", ComboBoxSearch.LabelOf("Plain"));
        Assert.Equal("Row", ComboBoxSearch.LabelOf(new ComboBoxItem { Content = "Row" }));
    }

    private static void WithWindow(Control content, Action<Window> run)
    {
        var window = new Window { Width = 500, Height = 500, Content = content };
        window.Show();
        Ui.Flush();
        try
        {
            run(window);
        }
        finally
        {
            window.Close();
        }
    }

    private static string? FocusedLabel(Window window, ComboBox box)
    {
        var focused = window.FocusManager?.GetFocusedElement();
        if (focused is ComboBoxItem item) return ComboBoxSearch.LabelOf(item.Content);
        return null;
    }
}
