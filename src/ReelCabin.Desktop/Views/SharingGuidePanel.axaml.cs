using System.Globalization;
using Avalonia.Controls;
using ReelCabin.Core.Settings;
using ReelCabin.Desktop.ViewModels;

namespace ReelCabin.Desktop.Views;

/// <summary>
/// The guide's "How sharing works": the picture of a shared library's connections, what guards them and what to watch out
/// for. Every number in it is one the sharing server enforces.
/// </summary>
public partial class SharingGuidePanel : UserControl
{
    public SharingGuidePanel()
    {
        InitializeComponent();
        ShowPort(new SharingSettings().Port);
    }

    protected override void OnDataContextChanged(EventArgs e)
    {
        base.OnDataContextChanged(e);
        if (DataContext is GuideSharingSafety page) ShowPort(page.Port);
    }

    private void ShowPort(int port)
    {
        Diagram.Port = port;
        ForwardAdvice.Text = string.Create(CultureInfo.InvariantCulture,
            $"Forward TCP port {port} only if someone outside your home needs it, and nothing else for ReelCabin.");
    }
}
