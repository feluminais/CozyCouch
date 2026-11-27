using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Threading;
using CozyCouch.Core.Metadata;
using CozyCouch.Desktop.Controls;
using CozyCouch.Desktop.ViewModels;

namespace CozyCouch.Desktop.Views;

/// <summary>
/// The "Fix match" search for a title opened from its card: closes with the TMDB title picked, or null. Escape clears
/// the search box first, then closes.
/// </summary>
public partial class FixMatchDialog : Window
{
    public FixMatchDialog()
    {
        InitializeComponent();
        DialogFrame.Apply(this, "CozyCouch");
    }

    /// <param name="search">Makes the search, given what to call with the pick (null when cancelled).</param>
    /// <param name="name">The title being fixed.</param>
    public FixMatchDialog(Func<Action<SearchCandidate?>, FixMatchPickerViewModel> search, string name)
        : this()
    {
        var closed = false;
        var picker = search(choice =>
        {
            if (closed) return;

            closed = true;
            Close(choice);
        });
        NameText.Text = name;
        Picker.DataContext = picker;
        Closed += (_, _) =>
        {
            if (closed) return;

            closed = true;
            picker.CancelCommand.Execute(null); // closed from the title strip: stop the search
        };
        // The box is found by name: the dialog frame's template may not have put it in the visual tree yet.
        Opened += (_, _) => Dispatcher.UIThread.Post(() => Picker.FindControl<TextBox>("Input")?.Focus(), DispatcherPriority.Loaded);
    }

    // Escape outside the search box, which takes its own.
    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (e.Handled || e.Key != Key.Escape || e.KeyModifiers != KeyModifiers.None) return;

        e.Handled = true;
        Close(null);
    }
}
