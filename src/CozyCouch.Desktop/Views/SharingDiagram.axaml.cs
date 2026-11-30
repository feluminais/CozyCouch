using System.Globalization;
using Avalonia.Controls;
using CozyCouch.Core.Settings;

namespace CozyCouch.Desktop.Views;

/// <summary>Who connects to the PC that shares, and through what.</summary>
public partial class SharingDiagram : UserControl
{
    public SharingDiagram()
    {
        InitializeComponent();
        Port = new SharingSettings().Port;
    }

    /// <summary>The TCP port the router forwards.</summary>
    public int Port
    {
        set => PortLabel.Text = string.Create(CultureInfo.InvariantCulture, $"TCP port {value} forwarded");
    }
}
