using System.Windows.Input;
using Avalonia;
using Avalonia.Controls;

namespace ReelCabin.Desktop.Views;

public partial class ActivityPanel : UserControl
{
    /// <summary>Runs when the heading row is clicked; the window sets it to hide the panel.</summary>
    public static readonly StyledProperty<ICommand?> HeaderCommandProperty =
        AvaloniaProperty.Register<ActivityPanel, ICommand?>(nameof(HeaderCommand));

    public ActivityPanel()
    {
        InitializeComponent();
    }

    public ICommand? HeaderCommand
    {
        get => GetValue(HeaderCommandProperty);
        set => SetValue(HeaderCommandProperty, value);
    }
}
