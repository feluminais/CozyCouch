using Avalonia.Controls;
using ReelCabin.Core.Players;
using ReelCabin.Desktop.Controls;
using ReelCabin.Desktop.ViewModels;

namespace ReelCabin.Desktop.Views;

public partial class TrackPreferencesDialog : Window
{
    public TrackPreferencesDialog()
    {
        InitializeComponent();
        Title = "Audio and subtitles";
        DialogFrame.Apply(this, Title);
        CancelButton.Click += (_, _) => Close();
        Opened += (_, _) => PlayerBox.Focus();
    }

    public TrackPreferencesDialog(IReadOnlyList<PlayerInfo> players, string? preferredPlayer, PlaybackTracks defaults) : this()
    {
        var preferences = new TrackPreferencesViewModel(defaults);
        Tracks.DataContext = preferences;
        PlayerBox.ItemsSource = players;
        PlayerBox.SelectedItem = players.FirstOrDefault(p => p.Id == preferredPlayer) ?? players[0];
        PlayButton.Click += (_, _) =>
        {
            if (PlayerBox.SelectedItem is PlayerInfo player) Close(new TrackStart(player.Id, preferences.Choice));
        };
    }
}
