using Avalonia.Controls;
using Avalonia.Layout;
using ReelCabin.Desktop.Controls;
using ReelCabin.Desktop.ViewModels;

namespace ReelCabin.Desktop.Views;

/// <summary>"Change poster": the posters to choose from, a file picker, and the way back to the default.</summary>
public partial class PosterDialog : Window
{
    public PosterDialog()
    {
        InitializeComponent();
        DialogFrame.Apply(this, Title ?? "ReelCabin");
    }

    public PosterDialog(PosterPickerViewModel picker)
        : this()
    {
        DataContext = picker;
        if (Posters.Layout is UniformGridLayout layout)
        {
            layout.Bind(UniformGridLayout.MinItemWidthProperty, this.GetResourceObservable("PosterCellWidth"));
            layout.Bind(UniformGridLayout.MinItemHeightProperty, this.GetResourceObservable("PosterCellHeight"));
        }

        // As on the grid: a poster scrolled out of the repeater stops loading.
        Posters.ElementClearing += (_, e) => (e.Element as PosterHost)?.Park();
        Posters.ElementPrepared += (_, e) => (e.Element as PosterHost)?.Unpark();

        picker.CloseRequested += Close;
        Closed += (_, _) =>
        {
            picker.CloseRequested -= Close;
            picker.Close(); // closed from the title strip: stop looking for posters
        };
        Opened += (_, _) =>
        {
            CancelButton.Focus();
            _ = picker.LoadAsync();
        };
    }
}
