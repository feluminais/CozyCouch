using System.Diagnostics;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input.Platform;
using Avalonia.Layout;
using Avalonia.Platform.Storage;
using CozyCouch.Core.Library;
using CozyCouch.Core.Metadata;
using CozyCouch.Desktop.Controls;
using CozyCouch.Desktop.ViewModels;
using CozyCouch.Desktop.Views;

namespace CozyCouch.Desktop;

/// <summary>
/// The system dialogs the pages need: folder, program and picture pickers, yes or no questions (including the delete confirmation and "did you finish?"), the dialogs of a card's menu, and the default browser.
/// The main window sets <see cref="Owner"/> once it exists; until then (and in tests) every dialog answers "no".
/// </summary>
public sealed class Dialogs
{
    private static readonly FilePickerFileType Programs = new("Programs") { Patterns = ["*.exe"] };
    private static readonly FilePickerFileType Pictures = new("Pictures") { Patterns = ["*.jpg", "*.jpeg", "*.png", "*.webp", "*.bmp"] };

    // The dialog a file picker opens over, while one is open.
    private Window? _front;

    // The key guide, while it is open: a question that comes up meanwhile opens over it.
    private Window? _guide;

    public Window? Owner { get; set; }

    /// <summary>The folder the user picked, or null when they cancelled.</summary>
    public async Task<string?> PickFolderAsync()
    {
        if (Owner?.StorageProvider is not { } storage) return null;

        var folders = await storage.OpenFolderPickerAsync(new FolderPickerOpenOptions { Title = "Add folder", AllowMultiple = false });
        return folders.Count == 0 ? null : folders[0].TryGetLocalPath();
    }

    /// <summary>The program (an .exe) the user picked, or null when they cancelled.</summary>
    public async Task<string?> PickProgramAsync()
    {
        if (Owner?.StorageProvider is not { } storage) return null;

        var files = await storage.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = "Choose a player",
            AllowMultiple = false,
            FileTypeFilter = [Programs],
        });
        return files.Count == 0 ? null : files[0].TryGetLocalPath();
    }

    /// <summary>Asks <paramref name="question"/> with two buttons; true when the user pressed <paramref name="yes"/>.</summary>
    /// <param name="question">What to ask.</param>
    /// <param name="yes">The button that goes ahead.</param>
    /// <param name="danger">The answer can't easily be undone, so the button looks like the Remove it answers for.</param>
    /// <param name="detail">A muted line under the question that explains it, or null.</param>
    public async Task<bool> ConfirmAsync(string question, string yes, bool danger = false, string? detail = null)
    {
        if (ShownOwner() is not { } owner) return false;

        var dialog = new Window
        {
            Title = "CozyCouch",
            Width = 420,
            SizeToContent = SizeToContent.Height,
            CanResize = false,
            ShowInTaskbar = false,
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
        };
        var accept = new Button { Content = yes, Classes = { danger ? "danger" : "accent" }, MinWidth = 88 };
        var cancel = new Button { Content = "Cancel", MinWidth = 88, IsCancel = true };
        accept.Click += (_, _) => dialog.Close(true);
        cancel.Click += (_, _) => dialog.Close(false);
        dialog.Content = new StackPanel
        {
            Margin = new Thickness(24, 4, 24, 24),
            Spacing = 20,
            Children =
            {
                new TextBlock { Text = question, TextWrapping = Avalonia.Media.TextWrapping.Wrap },
                new StackPanel
                {
                    Orientation = Orientation.Horizontal,
                    Spacing = 8,
                    HorizontalAlignment = HorizontalAlignment.Right,
                    Children = { cancel, accept },
                },
            },
        };
        if (detail is not null)
        {
            ((StackPanel)dialog.Content).Children.Insert(1,
                new TextBlock { Text = detail, TextWrapping = Avalonia.Media.TextWrapping.Wrap, Classes = { "muted" }, Margin = new Thickness(0, -12, 0, 0) });
        }

        DialogFrame.Apply(dialog, "CozyCouch");
        return await dialog.ShowDialog<bool>(owner);
    }

    /// <summary>
    /// Asked on exit while a file plays: true for "Close it", false for "Leave it playing" (also Enter, Escape, and
    /// no window).
    /// </summary>
    public async Task<bool> AskClosePlayerAsync(string player)
    {
        if (ShownOwner() is not { } owner) return false;

        var dialog = new Window
        {
            Title = "CozyCouch",
            Width = 420,
            SizeToContent = SizeToContent.Height,
            CanResize = false,
            ShowInTaskbar = false,
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
        };
        var leave = new Button { Content = "Leave it playing", Classes = { "accent" }, MinWidth = 88, IsDefault = true, IsCancel = true };
        var close = new Button { Content = "Close it", MinWidth = 88 };
        leave.Click += (_, _) => dialog.Close(false);
        close.Click += (_, _) => dialog.Close(true);
        dialog.Content = new StackPanel
        {
            Margin = new Thickness(24, 4, 24, 24),
            Spacing = 20,
            Children =
            {
                new StackPanel
                {
                    Spacing = 6,
                    Children =
                    {
                        new TextBlock { Text = $"{player} is still playing. Close it too?", TextWrapping = Avalonia.Media.TextWrapping.Wrap },
                        new TextBlock
                        {
                            Text = "If you leave it playing, CozyCouch won't save how far you get.",
                            Classes = { "muted" },
                            TextWrapping = Avalonia.Media.TextWrapping.Wrap,
                        },
                    },
                },
                new StackPanel
                {
                    Orientation = Orientation.Horizontal,
                    Spacing = 8,
                    HorizontalAlignment = HorizontalAlignment.Right,
                    Children = { close, leave },
                },
            },
        };

        DialogFrame.Apply(dialog, "CozyCouch");
        return await dialog.ShowDialog<bool>(owner);
    }

    /// <summary>Asks for a name; null when cancelled (or no window).</summary>
    public async Task<string?> AskNameAsync(NamePrompt prompt)
    {
        if (ShownOwner() is not { } owner) return null;

        return await new NameDialog(prompt).ShowDialog<string?>(owner);
    }

    /// <summary>Shows "Change poster"; finishes when it has closed.</summary>
    public async Task ChoosePosterAsync(PosterPickerViewModel picker)
    {
        if (ShownOwner() is not { } owner) return;

        var dialog = new PosterDialog(picker);
        _front = dialog;
        try
        {
            await dialog.ShowDialog(owner);
        }
        finally
        {
            _front = null;
        }
    }

    /// <summary>
    /// Shows the key guide; finishes when it has closed. While one is open, asking again brings it to the front and
    /// finishes at once.
    /// </summary>
    public async Task ShowKeyGuideAsync(SettingsViewModel keys)
    {
        if (_guide is { } open)
        {
            open.Activate();
            return;
        }

        if (ShownOwner() is not { } owner) return;

        var dialog = new KeyGuideDialog(keys);
        FitToScreen(dialog, owner);
        _guide = dialog;
        try
        {
            await dialog.ShowDialog(owner);
        }
        finally
        {
            _guide = null;
        }
    }

    /// <summary>The "Fix match" search for a title; the TMDB title picked, or null.</summary>
    public async Task<SearchCandidate?> ChooseMatchAsync(Func<Action<SearchCandidate?>, FixMatchPickerViewModel> search, string name)
    {
        if (ShownOwner() is not { } owner) return null;

        return await new FixMatchDialog(search, name).ShowDialog<SearchCandidate?>(owner);
    }

    /// <summary>A picture the user picked, as the PNG kept for a poster; null when they cancelled.</summary>
    /// <exception cref="InvalidDataException">The file is no picture.</exception>
    public async Task<byte[]?> PickImageAsync()
    {
        if ((_front ?? Owner)?.StorageProvider is not { } storage) return null;

        var files = await storage.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = "Choose a poster",
            AllowMultiple = false,
            FileTypeFilter = [Pictures],
        });
        if (files.Count == 0) return null;
        if (files[0].TryGetLocalPath() is not { } path) throw new InvalidDataException("Pick a picture saved on this PC.");

        return await Task.Run(() => PosterImport.ToPng(path));
    }

    /// <summary>Says something; finishes when the user has closed it.</summary>
    public async Task ShowMessageAsync(string message)
    {
        if (ShownOwner() is not { } owner) return;

        var dialog = new Window
        {
            Title = "CozyCouch",
            Width = 480,
            SizeToContent = SizeToContent.Height,
            CanResize = false,
            ShowInTaskbar = false,
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
        };
        var close = new Button { Content = "OK", MinWidth = 88, Classes = { "accent" }, IsDefault = true, IsCancel = true };
        close.Click += (_, _) => dialog.Close();
        dialog.Content = new StackPanel
        {
            Margin = new Thickness(24, 4, 24, 24),
            Spacing = 20,
            Children =
            {
                // Many files can stay behind: the text scrolls inside its own box.
                new ScrollViewer
                {
                    MaxHeight = 320,
                    HorizontalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Disabled,
                    Content = new SelectableTextBlock { Text = message, TextWrapping = Avalonia.Media.TextWrapping.Wrap, IsTabStop = false },
                },
                new StackPanel
                {
                    Orientation = Orientation.Horizontal,
                    HorizontalAlignment = HorizontalAlignment.Right,
                    Children = { close },
                },
            },
        };
        dialog.Opened += (_, _) => close.Focus();

        DialogFrame.Apply(dialog, "CozyCouch");
        await dialog.ShowDialog(owner);
    }

    /// <summary>Lists the files that would go to the Recycle Bin; true when the user pressed Delete.</summary>
    public async Task<bool> ConfirmDeleteAsync(DeletePreview preview)
    {
        if (ShownOwner() is not { } owner) return false;

        return await new ConfirmDeleteDialog(preview).ShowDialog<bool>(owner);
    }

    /// <summary>"Did you finish ...?": true for Yes, false for No, null when the user closed it without answering.</summary>
    public async Task<bool?> AskFinishedAsync(string title)
    {
        if (ShownOwner() is not { } owner) return null;

        return await new FinishedPromptDialog(title).ShowDialog<bool?>(owner);
    }

    /// <summary>Shows a Sharing page panel; finishes when it has closed.</summary>
    public async Task ShowSharingPanelAsync(SharingPanel panel)
    {
        if (ShownOwner() is not { } owner) return;

        await new SharingDialog(panel).ShowDialog(owner);
    }

    /// <summary>Shows "How sharing works"; finishes when it has closed.</summary>
    public async Task ShowSharingGuideAsync(int port)
    {
        if (ShownOwner() is not { } owner) return;

        var dialog = new SharingGuideDialog(port);
        FitToScreen(dialog, owner);
        await dialog.ShowDialog(owner);
    }

    /// <summary>The Connect screen, over the shell; finishes when it has closed. Success restarts the app.</summary>
    public async Task ShowConnectAsync(ConnectViewModel connect)
    {
        if (ShownOwner() is not { } owner) return;

        await new ConnectDialog(connect).ShowDialog(owner);
    }

    /// <summary>Puts text on the clipboard.</summary>
    public async Task CopyAsync(string text)
    {
        if (Owner?.Clipboard is { } clipboard) await clipboard.SetTextAsync(text);
    }

    // A guide is as tall as its text, which can be more than the screen: it then scrolls.
    private static void FitToScreen(Window dialog, Window owner)
    {
        if (owner.Screens.ScreenFromWindow(owner) is { } screen)
            dialog.MaxHeight = (screen.WorkingArea.Height / screen.Scaling) - 40;
    }

    // The window may be hidden in the tray or never have opened, and a dialog can't open over a hidden owner.
    private Window? ShownOwner()
    {
        if (Owner is { IsVisible: false } hidden) hidden.Show();
        return _guide is { IsVisible: true } guide ? guide : Owner;
    }

    /// <summary>Opens a web address in the default browser. Only https addresses.</summary>
    public void OpenUrl(string url)
    {
        if (!Uri.TryCreate(url, UriKind.Absolute, out var uri) || uri.Scheme != Uri.UriSchemeHttps) return;

        Process.Start(new ProcessStartInfo(uri.AbsoluteUri) { UseShellExecute = true });
    }
}
