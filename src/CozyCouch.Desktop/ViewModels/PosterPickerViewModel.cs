using System.Diagnostics.CodeAnalysis;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using CozyCouch.Core.Activity;
using CozyCouch.Core.Library;
using CozyCouch.Core.Metadata;

namespace CozyCouch.Desktop.ViewModels;

/// <summary>
/// "Change poster": the poster shown, TMDB's default and its other posters, a picture from this PC, and a way back to
/// the default. Choosing one applies it and closes. A failure stays in the dialog.
/// </summary>
[SuppressMessage("Design", "CA1001", Justification = "A cancellation source with no timer or linked token holds nothing to release.")]
public sealed partial class PosterPickerViewModel : ObservableObject
{
    public const string DefaultCaption = "Default";
    public const string CurrentCaption = "Current";

    private readonly PosterState _state;
    private readonly IPosterSource? _source;
    private readonly PosterLoader _posters;
    private readonly ILibrary _library;
    private readonly ActivityHub _hub;
    private readonly Func<Task<byte[]?>> _pickImage;
    private readonly CancellationTokenSource _closed = new();
    private Task? _loading;

    public PosterPickerViewModel(
        string name, PosterState state, ILibrary library, IPosterSource? source, PosterLoader posters, ActivityHub hub,
        Func<Task<byte[]?>> pickImage)
    {
        Name = name;
        _state = state;
        _library = library;
        _source = source;
        _posters = posters;
        _hub = hub;
        _pickImage = pickImage;
        Choices = ChoicesOf([]);
    }

    /// <summary>The title whose poster this is.</summary>
    public string Name { get; }

    [ObservableProperty]
    public partial IReadOnlyList<PosterCardViewModel> Choices { get; private set; }

    /// <summary>"Loading…", why there is nothing else to pick, or what went wrong; null when there is nothing to say.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasMessage))]
    public partial string? Message { get; private set; }

    public bool HasMessage => Message is not null;

    /// <summary>A poster other than TMDB's is shown.</summary>
    public bool CanReset => _state.IsChosen;

    /// <summary>A choice is being saved: the buttons wait for it.</summary>
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(ChooseFileCommand), nameof(ResetCommand))]
    public partial bool IsBusy { get; private set; }

    private bool IsIdle => !IsBusy;

    private bool CanResetNow => !IsBusy && CanReset;

    /// <summary>The poster changed.</summary>
    public bool Changed { get; private set; }

    /// <summary>The dialog is done.</summary>
    public event Action? CloseRequested;

    /// <summary>Asks TMDB for the other posters, once. The ones already known show meanwhile.</summary>
    public Task LoadAsync() => _loading ??= LoadOnceAsync();

    private async Task LoadOnceAsync()
    {
        if (_state.TmdbId is not { } tmdbId || _source is null)
        {
            Message = "Not identified, so no TMDB posters";
            return;
        }

        Message = "Loading…";
        var ct = _closed.Token;
        try
        {
            var found = await Task.Run(() => _source.GetPostersAsync(tmdbId, _state.Kind, ct), ct);
            if (ct.IsCancellationRequested) return;

            var choices = ChoicesOf(found);
            var more = choices.Count > Choices.Count;
            if (more) Choices = choices;
            Message = more ? null : "TMDB has no other posters";
        }
        catch (OperationCanceledException)
        {
        }
        catch (MetadataUnavailableException e)
        {
            Message = e.Reason switch
            {
                UnavailableReason.NoKey => MatchProblems.NoKey,
                UnavailableReason.KeyRejected => MatchProblems.KeyRejected,
                UnavailableReason.Offline => "Connect to the internet to see more posters",
                _ => "TMDB isn't answering. Try again later.",
            };
        }
        catch (Exception e)
        {
            Message = "Couldn't load the posters";
            _hub.Log(ActivityLevel.Warning, $"Couldn't load the posters: {e.Message}");
        }
    }

    // The poster in use first, then TMDB's default, then the rest. A card already made is kept, with its picture.
    private IReadOnlyList<PosterCardViewModel> ChoicesOf(IReadOnlyList<string> found)
    {
        var paths = new[] { _state.Path, _state.DefaultPath }.OfType<string>().Concat(found).Distinct(StringComparer.Ordinal);
        var known = (Choices ?? []).ToDictionary(c => c.PosterPath!, StringComparer.Ordinal);
        return paths.Select(path => known.GetValueOrDefault(path) ?? Choice(path)).ToList();
    }

    private PosterCardViewModel Choice(string path)
    {
        var caption = path == _state.Path ? CurrentCaption : path == _state.DefaultPath ? DefaultCaption : null;
        var card = PosterCardViewModel.Picture(path, caption, _posters, chosen => _ = ChooseAsync(chosen));
        card.IsSelected = path == _state.Path;
        return card;
    }

    private Task ChooseAsync(PosterCardViewModel choice)
    {
        if (IsBusy) return Task.CompletedTask;
        if (choice.PosterPath != _state.Path) return ApplyAsync(() => _library.SetPoster(_state.TitleId, choice.PosterPath));

        Close();
        return Task.CompletedTask;
    }

    [RelayCommand(CanExecute = nameof(IsIdle))]
    private async Task ChooseFileAsync()
    {
        byte[]? picture;
        try
        {
            picture = await _pickImage();
        }
        catch (Exception e)
        {
            // The app's own refusals say why in words; anything else is the system's.
            Message = e is InvalidDataException ? e.Message : "Couldn't read that picture";
            _hub.Log(ActivityLevel.Warning, $"Couldn't read the picture: {e.Message}");
            return;
        }

        if (picture is not null) await ApplyAsync(() => _library.SetPosterImage(_state.TitleId, picture));
    }

    [RelayCommand(CanExecute = nameof(CanResetNow))]
    private Task ResetAsync() => ApplyAsync(() => _library.SetPoster(_state.TitleId, null));

    private async Task ApplyAsync(Action change)
    {
        IsBusy = true;
        try
        {
            await Task.Run(change);
        }
        catch (Exception e)
        {
            Message = $"Couldn't change the poster: {e.Message}";
            _hub.Log(ActivityLevel.Error, $"Couldn't change the poster: {e.Message}");
            return;
        }
        finally
        {
            IsBusy = false;
        }

        Changed = true;
        Close();
    }

    /// <summary>Stops looking for posters and closes the dialog.</summary>
    [RelayCommand]
    public void Close()
    {
        _closed.Cancel();
        CloseRequested?.Invoke();
    }
}
