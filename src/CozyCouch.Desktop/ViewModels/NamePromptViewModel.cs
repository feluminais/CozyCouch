using CommunityToolkit.Mvvm.ComponentModel;

namespace CozyCouch.Desktop.ViewModels;

/// <summary>A question for a name.</summary>
/// <param name="Heading">What is being named, as the dialog's title.</param>
/// <param name="Name">What the box holds at first.</param>
/// <param name="Confirm">The button that goes ahead.</param>
public sealed record NamePrompt(string Heading, string Name, string Confirm)
{
    /// <summary>A line under the box.</summary>
    public string? Hint { get; init; }

    public string Placeholder { get; init; } = "Name";

    /// <summary>An empty name is an answer.</summary>
    public bool AllowEmpty { get; init; }

    /// <summary>The longest name the box takes. Left alone, it is the limit every text box has.</summary>
    public int MaxLength { get; init; } = 512;

    /// <summary>Why a name (trimmed, not empty) can't be used, or null when it can.</summary>
    public Func<string, string?> Check { get; init; } = _ => null;
}

/// <summary>What the name dialog shows.</summary>
public sealed partial class NamePromptViewModel(NamePrompt prompt) : ObservableObject
{
    public string Heading => prompt.Heading;

    public string Confirm => prompt.Confirm;

    public string? Hint => prompt.Hint;

    public bool HasHint => prompt.Hint is not null;

    public string Placeholder => prompt.Placeholder;

    public int MaxLength => prompt.MaxLength;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Error), nameof(HasError), nameof(CanConfirm))]
    public partial string Text { get; set; } = prompt.Name;

    private string Trimmed => (Text ?? "").Trim();

    public string? Error => Trimmed.Length == 0 ? null : prompt.Check(Trimmed);

    public bool HasError => Error is not null;

    public bool CanConfirm => (prompt.AllowEmpty || Trimmed.Length > 0) && Error is null;

    /// <summary>The answer the confirm button gives.</summary>
    public string Answer => Trimmed;
}
