using System.Collections.ObjectModel;
using System.Globalization;
using System.Security.Cryptography;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using ReelCabin.Core.Accounts;
using ReelCabin.Core.Remote;
using ReelCabin.Core.Settings;
using ReelCabin.Desktop.Sharing;

namespace ReelCabin.Desktop.ViewModels;

public enum ConnectStep { Invite, NewPassword, KnownPassword, SignIn, Find, Code }

/// <summary>
/// Joining a server with an invite or with the code it shows on this network, or signing a saved device back in. The requests go through an <see cref="ApiClient"/>
/// of this screen's own, one per server, since the app's composition doesn't exist yet. A password stays in its field
/// only until the server has answered, and goes nowhere else. Success saves the connection and restarts into it.
/// </summary>
public sealed partial class ConnectViewModel : ObservableObject, IDisposable
{
    private const string RedeemRoute = "invites/redeem";
    private const string SignInRoute = "sign-in";
    private const int CodeDigits = 6;

    private readonly SettingsStore _settings;
    private readonly string _deviceName;
    private readonly Func<bool> _restart;
    private readonly StoredConnection? _saved;
    private readonly Action? _onSaved;
    private readonly CancellationTokenSource _closing = new();
    private readonly IServerFinder _finder;
    private CancellationTokenSource? _search;

    // The server picked from the list, or null when the address is typed.
    private FoundServer? _picked;

    // What a code got us, until the server has taken it: the code itself is spent by then.
    private InvitePayload? _paired;
    private bool _joinedByCode;
    private ServerEndpoint? _endpoint;
    private ApiClient? _client;
    private ServerEndpoint? _clientEndpoint;

    // Where a search found the server, when none of its addresses worked.
    private string? _located;
    private string? _code;
    private string? _token;
    private string? _accountName;
    private bool _finished;

    /// <param name="settings">Where the connection goes.</param>
    /// <param name="deviceName">What the owner sees this PC called.</param>
    /// <param name="restart">Restarts the app into the saved connection. False when it couldn't.</param>
    /// <param name="saved">The server of a signed-out device, or null.</param>
    /// <param name="onSaved">Runs once the connection is saved, even when the window has just closed.</param>
    /// <param name="finder">What looks for servers on this network, or null for the real one.</param>
    public ConnectViewModel(
        SettingsStore settings, string deviceName, Func<bool> restart, StoredConnection? saved = null, Action? onSaved = null,
        IServerFinder? finder = null)
    {
        _finder = finder ?? new ServerFinder();
        _settings = settings;
        _deviceName = deviceName;
        _restart = restart;
        _onSaved = onSaved;
        if (saved is null) return;

        if (!ModeGate.HasUsableEndpoint(saved))
        {
            Message = "The saved server details can't be used. Ask for a new invite.";
            return;
        }

        _saved = saved;
        _endpoint = saved.Endpoint;
        Name = saved.AccountName;
        Step = ConnectStep.SignIn;
        Message = FailureText.SignedOut;
    }

    /// <summary>Back was pressed on the first step.</summary>
    public event Action? Left;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Heading), nameof(Note), nameof(ActionLabel), nameof(ShowInvite), nameof(ShowName), nameof(ShowPassword), nameof(ShowRepeat), nameof(ShowUseInvite))]
    [NotifyPropertyChangedFor(nameof(ShowFind), nameof(ShowCode), nameof(ShowAddress), nameof(ShowAction), nameof(NothingFound))]
    public partial ConnectStep Step { get; private set; }

    /// <summary>The servers on this network that wait for a new device.</summary>
    public ObservableCollection<FoundServer> Found { get; } = [];

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(NothingFound))]
    public partial bool IsSearching { get; private set; }

    /// <summary>The address typed in place of picking a server.</summary>
    [ObservableProperty]
    public partial string AddressText { get; set; } = "";

    [ObservableProperty]
    public partial string CodeText { get; set; } = "";

    public bool ShowFind => Step == ConnectStep.Find;

    public bool ShowCode => Step == ConnectStep.Code;

    public bool ShowAddress => ShowCode && _picked is null;

    /// <summary>The main button. On the list of servers, picking one is what goes on.</summary>
    public bool ShowAction => Step != ConnectStep.Find;

    public bool NothingFound => ShowFind && !IsSearching && Found.Count == 0;

    public Guidance NothingFoundHelp => FailureText.NothingFound;

    [ObservableProperty]
    public partial string InviteText { get; set; } = "";

    [ObservableProperty]
    public partial string Name { get; set; } = "";

    [ObservableProperty]
    public partial string Password { get; set; } = "";

    /// <summary>The new password again.</summary>
    [ObservableProperty]
    public partial string Repeat { get; set; } = "";

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasMessage))]
    public partial string? Message { get; private set; }

    /// <summary>The main button sends the same thing again.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ActionLabel))]
    public partial bool CanRetry { get; private set; }

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(ContinueCommand), nameof(BackCommand), nameof(UseInviteCommand))]
    public partial bool IsBusy { get; private set; }

    /// <summary>What to do about <see cref="Message"/>, when that takes saying.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasSteps))]
    public partial IReadOnlyList<string> Steps { get; private set; } = [];

    /// <summary>What explains <see cref="Message"/>, or null.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasWhy))]
    public partial string? Why { get; private set; }

    public bool HasMessage => Message is not null;

    public bool HasSteps => Steps.Count > 0;

    public bool HasWhy => Why is not null;

    public bool ShowInvite => Step == ConnectStep.Invite;

    public bool ShowName => Step == ConnectStep.SignIn;

    public bool ShowPassword => Step is ConnectStep.NewPassword or ConnectStep.KnownPassword or ConnectStep.SignIn;

    public bool ShowRepeat => Step == ConnectStep.NewPassword;

    public bool ShowUseInvite => Step == ConnectStep.SignIn;

    public string Heading => Step switch
    {
        ConnectStep.NewPassword => "Choose a password",
        ConnectStep.KnownPassword => "Enter your password",
        ConnectStep.SignIn => "Sign in",
        ConnectStep.Find => "Find on this network",
        ConnectStep.Code => "Enter the code",
        _ => "Join a shared library",
    };

    public string Note => Step switch
    {
        ConnectStep.NewPassword => $"For {ServerName}. {TooShortText}",
        ConnectStep.KnownPassword => $"You already have an account on {ServerName}.",
        ConnectStep.SignIn => ServerName,
        ConnectStep.Find => "On the other PC, choose Add nearby device.",
        ConnectStep.Code => _picked is { Name: { } name } ? $"Shown on {name}." : "Shown on the other PC.",
        _ => "Paste the invite you were sent.",
    };

    public string ActionLabel
    {
        get
        {
            if (CanRetry) return "Retry";
            return Step is ConnectStep.Invite or ConnectStep.Code ? "Continue" : "Connect";
        }
    }

    private string ServerName => _endpoint?.ServerName ?? "";

    private static string TooShortText => string.Create(CultureInfo.InvariantCulture, $"Use at least {Passwords.MinLength} characters.");

    private bool CanAct => !IsBusy && !_finished;

    // A held token is a spent invite, so it can only be saved or left behind with the window.
    private bool CanLeave => CanAct && _token is null;

    public void Dispose()
    {
        _closing.Cancel();
        StopSearching();
        Forget();
        _client?.Dispose();
        _client = null;
        _clientEndpoint = null;
    }

    private static string RefusalText(ApiErrorCode code, ConnectStep step) => code switch
    {
        ApiErrorCode.InviteDead => FailureText.InviteDead,
        ApiErrorCode.Locked => FailureText.Locked,
        ApiErrorCode.Busy => FailureText.Busy,
        ApiErrorCode.Disabled => "This account is disabled. Ask the person who invited you.",
        ApiErrorCode.PasswordTooShort => TooShortText,
        ApiErrorCode.PasswordTooEasy => FailureText.EasyPassword,

        ApiErrorCode.WrongPassword when step == ConnectStep.SignIn => "Wrong name or password.",
        ApiErrorCode.WrongPassword => "Wrong password. Try again.",
        _ => "The server turned this down. Try again.",
    };

    [RelayCommand(CanExecute = nameof(CanAct))]
    private async Task ContinueAsync()
    {
        Say(null);
        IsBusy = true;
        try
        {
            // With a token in hand the server has finished with the invite and the password, and neither can be sent twice.
            if (_token is null) await AskServerAsync();
            if (_token is not null) Finish();
        }
        catch (ApiException e)
        {
            ClearPasswords();
            if (e.Code == ApiErrorCode.InviteDead) Step = ConnectStep.Invite;
            if (e.Code == ApiErrorCode.WrongCode) CodeText = "";
            if (e.Code == ApiErrorCode.WrongCode) Explain(FailureText.WrongCode);
            // The code ran out, was used or was cancelled.
            else if (e.Code == ApiErrorCode.NotFound && Step == ConnectStep.Code) Explain(FailureText.DeadCode);
            else Say(RefusalText(e.Code, Step));
        }
        catch (ServerUnreachableException)
        {
            // With no invite yet there is no server name to give.
            if (Step == ConnectStep.Code && _paired is null)
                Explain(_picked is null ? FailureText.NoAnswerAtAddress : FailureText.NoNearbyAnswer, canRetry: true);
            else
                Say(FailureText.Unreachable(ServerName), canRetry: true);
        }
        catch (IdentityChangedException)
        {
            if (Step == ConnectStep.Code) Explain(FailureText.NotVerified, canRetry: true);
            else Say(FailureText.IdentityChanged, canRetry: true);
        }
        catch (Exception e) when (e is OperationCanceledException or ObjectDisposedException && _closing.IsCancellationRequested)
        {
            // The window closed, and a try that was waiting to move on to the next address met the disposed client.
        }
        finally
        {
            IsBusy = false;
        }
    }

    [RelayCommand(CanExecute = nameof(CanLeave))]
    private void Back()
    {
        Say(null);
        ClearPasswords();
        if (Step is ConnectStep.NewPassword or ConnectStep.KnownPassword)
        {
            // A code is spent by now, so the way back is to the list, for a new one.
            Step = _joinedByCode ? ConnectStep.Find : ConnectStep.Invite;
        }
        else if (Step == ConnectStep.Code)
        {
            _paired = null;
            Step = ConnectStep.Find;
        }
        else if (Step == ConnectStep.Find)
        {
            StopSearching();
            Step = ConnectStep.Invite;
        }
        else if (Step == ConnectStep.Invite && _saved is not null)
        {
            _endpoint = _saved.Endpoint;
            Step = ConnectStep.SignIn;
        }
        else
        {
            Left?.Invoke();
        }
    }

    [RelayCommand(CanExecute = nameof(CanLeave))]
    private void UseInvite()
    {
        Say(null);
        Step = ConnectStep.Invite;
    }

    /// <summary>Shows the list of servers on this network and fills it. Run again, it searches again.</summary>
    [RelayCommand(CanExecute = nameof(CanLeave), AllowConcurrentExecutions = true)]
    private async Task FindAsync()
    {
        Say(null);
        StopSearching();
        var search = _search = CancellationTokenSource.CreateLinkedTokenSource(_closing.Token);
        Found.Clear();
        IsSearching = true;
        Step = ConnectStep.Find;
        OnPropertyChanged(nameof(NothingFound));
        try
        {
            var found = await _finder.FindAsync(null, search.Token);

            // The viewer may have moved on, or asked again, while this one listened.
            if (search.IsCancellationRequested) return;

            foreach (var server in found.Where(s => s.Name is not null).OrderBy(s => s.Name, StringComparer.CurrentCultureIgnoreCase))
                Found.Add(server);
        }
        catch (OperationCanceledException) when (search.IsCancellationRequested)
        {
            return;
        }
        finally
        {
            if (ReferenceEquals(_search, search))
            {
                _search = null;
                IsSearching = false;
            }

            search.Dispose();
        }
    }

    [RelayCommand(CanExecute = nameof(CanLeave))]
    private void Pick(FoundServer? server)
    {
        if (server is not null) AskForCode(server);
    }

    [RelayCommand(CanExecute = nameof(CanLeave))]
    private void TypeAddress() => AskForCode(null);

    private void AskForCode(FoundServer? server)
    {
        Say(null);
        StopSearching();
        _picked = server;
        _paired = null;
        CodeText = "";
        Step = ConnectStep.Code;
        OnPropertyChanged(nameof(ShowAddress));
        OnPropertyChanged(nameof(Note));
    }

    private void StopSearching()
    {
        var search = _search;
        _search = null;
        search?.Cancel();
        IsSearching = false;
    }

    private async Task PairAsync()
    {
        if (_paired is null)
        {
            var address = _picked?.Address ?? SharingController.ConnectAddress(AddressText, new SharingSettings().Port);
            if (address is null)
            {
                Explain(FailureText.BadAddress);
                return;
            }

            // The code is shown in two halves, and may be typed that way.
            var code = string.Concat(CodeText.Where(c => !char.IsWhiteSpace(c)));
            if (code.Length != CodeDigits || !code.All(char.IsAsciiDigit))
            {
                Say("Enter the 6-digit code.");
                return;
            }

            _paired = await PairingClient.PairAsync(address, code, _closing.Token);
        }

        _joinedByCode = true;
        await JoinAsync(_paired);
    }

    private Task AskServerAsync() => Step switch
    {
        ConnectStep.NewPassword => SetPasswordAsync(),
        ConnectStep.KnownPassword => EnterPasswordAsync(),
        ConnectStep.SignIn => SignInAsync(),
        ConnectStep.Code => PairAsync(),
        _ => ReadInviteAsync(),
    };

    private async Task ReadInviteAsync()
    {
        if (!InviteString.TryDecode(InviteText, out var invite))
        {
            Say("That doesn't look like an invite. Copy all of it, starting with mb1-.");
            return;
        }

        _joinedByCode = false;
        await JoinAsync(invite);
    }

    /// <summary>A redeem with no password asks which form to show, and the server's answer is the refusal.</summary>
    private async Task JoinAsync(InvitePayload invite)
    {
        Use(new ServerEndpoint(invite.ServerName, invite.Addresses, invite.Fingerprint));
        _code = invite.Code;
        try
        {
            await RedeemAsync(null);
        }
        catch (ApiException e) when (e.Code is ApiErrorCode.PasswordTooShort)
        {
            Step = ConnectStep.NewPassword;
        }
        catch (ApiException e) when (e.Code is ApiErrorCode.WrongPassword)
        {
            Step = ConnectStep.KnownPassword;
        }
    }

    private async Task SetPasswordAsync()
    {
        if (Password.Length < Passwords.MinLength)
        {
            Say(TooShortText);
        }
        else if (!string.Equals(Password, Repeat, StringComparison.Ordinal))
        {
            Repeat = "";
            Say("The passwords don't match.");
        }
        else
        {
            await RedeemAsync(Password);
        }
    }

    private async Task EnterPasswordAsync()
    {
        if (Password.Length == 0) Say("Enter your password.");
        else await RedeemAsync(Password);
    }

    private async Task SignInAsync()
    {
        if (Name.Trim().Length == 0 || Password.Length == 0)
        {
            Say("Enter your name and password.");
            return;
        }

        Use(_endpoint!);
        var request = new SignInRequest { Name = Name.Trim(), Password = Password, DeviceName = _deviceName };
        Issued(await _client!.SendAsync<SessionReply>(HttpMethod.Post, SignInRoute, request, _closing.Token));
    }

    private async Task RedeemAsync(string? password)
    {
        var request = new RedeemRequest { Code = _code, Password = password, DeviceName = _deviceName };
        Issued(await _client!.SendAsync<SessionReply>(HttpMethod.Post, RedeemRoute, request, _closing.Token));
    }

    private void Issued(SessionReply reply)
    {
        _token = reply.Token;
        _accountName = reply.Name;
        ClearPasswords();
    }

    // Saved even when the window has just closed: the invite is spent, and this is all that's left of it.
    private void Finish()
    {
        if (!Save()) return;

        _onSaved?.Invoke();
        _finished = true;
        Forget();
        if (_closing.IsCancellationRequested) return;

        if (!_restart()) Say("You're connected. Restart ReelCabin to open the library.");
    }

    private bool Save()
    {
        try
        {
            var endpoint = _located is null
                ? _endpoint!
                : _endpoint! with
                {
                    Addresses = [_located, .. _endpoint.Addresses.Where(a => !string.Equals(a, _located, StringComparison.OrdinalIgnoreCase))],
                };
            var connection = new StoredConnection(endpoint, _accountName!, _deviceName, RemoteSession.Protect(_token!));
            _settings.Update(s => s with { Mode = AppMode.Server, Connection = connection });
            return true;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or CryptographicException)
        {
            Say("Couldn't save this connection. Make sure you can write to the ReelCabin data folder, then try again.", canRetry: true);
            return false;
        }
    }

    // Compares with what the client was made for: the screen's endpoint moves with Back while the client stays.
    private void Use(ServerEndpoint endpoint)
    {
        _endpoint = endpoint;
        if (_client is not null && ReferenceEquals(_clientEndpoint, endpoint)) return;

        _client?.Dispose();
        _clientEndpoint = endpoint;

        // Nothing here listens to the connection: a failure comes back from the request that met it. Requests here are
        // sign-ins, so none carries a token.
        _located = null;
        var locator = new ServerLocator(_finder, endpoint.Fingerprint, address => _located = address);
        _client = new ApiClient(endpoint, () => null, _ => { }, locator: locator);
    }

    private void Say(string? message, bool canRetry = false)
    {
        Message = message;
        Steps = [];
        Why = null;
        CanRetry = canRetry;
    }

    private void Explain(Guidance guidance, bool canRetry = false)
    {
        Say(guidance.Title, canRetry);
        Steps = guidance.Steps;
        Why = guidance.Why;
    }

    private void ClearPasswords()
    {
        Password = "";
        Repeat = "";
    }

    private void Forget()
    {
        ClearPasswords();
        InviteText = "";
        CodeText = "";
        _paired = null;
        _code = null;
        _token = null;
        _accountName = null;
    }

    partial void OnStepChanged(ConnectStep value) => ClearPasswords();

    partial void OnInviteTextChanged(string value) => Typed();

    partial void OnNameChanged(string value) => Typed();

    partial void OnCodeTextChanged(string value) => Typed();

    partial void OnAddressTextChanged(string value)
    {
        _paired = null;
        Typed();
    }

    partial void OnPasswordChanged(string value) => Typed();

    partial void OnRepeatChanged(string value) => Typed();

    // What the message was about has changed. A field emptied by code leaves its message alone: the code says it next.
    private void Typed()
    {
        if (!IsBusy) Say(null);
    }
}
