using Avalonia.Controls;
using ReelCabin.Desktop.Controls;
using ReelCabin.Desktop.ViewModels;

namespace ReelCabin.Desktop.Views;

/// <summary>"Set episode" for one file. Closes with the episode and part picked when saved, or null.</summary>
public partial class EpisodeDialog : Window
{
    public EpisodeDialog()
    {
        InitializeComponent();
        Title = "Set episode";
        DialogFrame.Apply(this, "Set episode");
    }

    public EpisodeDialog(EpisodePickerViewModel picker)
        : this()
    {
        DataContext = picker;
        ConfirmButton.Click += (_, _) =>
        {
            if (picker.CanSave) Close(picker.Answer);
        };
        CancelButton.Click += (_, _) => Close(null);
        Opened += (_, _) => SeasonBox.Focus();
    }
}
