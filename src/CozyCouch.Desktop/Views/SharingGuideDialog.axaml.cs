using System.Globalization;
using Avalonia.Controls;
using Avalonia.Interactivity;
using CozyCouch.Core.Settings;
using CozyCouch.Desktop.Controls;

namespace CozyCouch.Desktop.Views;

/// <summary>
/// The picture of a shared library's connections, what guards them and what to watch out for. Every number in it is one
/// the sharing server enforces.
/// </summary>
public partial class SharingGuideDialog : Window
{
    public SharingGuideDialog()
        : this(new SharingSettings().Port)
    {
    }

    /// <param name="port">The TCP port sharing listens on.</param>
    public SharingGuideDialog(int port)
    {
        InitializeComponent();
        Diagram.Port = port;
        ForwardAdvice.Text = string.Create(CultureInfo.InvariantCulture,
            $"Forward TCP port {port} only if someone outside your home needs it, and nothing else for CozyCouch.");
        DialogFrame.Apply(this, "CozyCouch");
        Opened += (_, _) => SharingGuideClose.Focus();
    }

    private void OnClose(object? sender, RoutedEventArgs e) => Close();
}
