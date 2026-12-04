namespace ReelCabin.Desktop.ViewModels;

/// <summary>The words of "Reset progress", for a card's menu and the title page.</summary>
internal static class ProgressReset
{
    public const string Reset = "Reset progress";

    /// <summary>A Continue watching card of a show: the episode it stands for.</summary>
    public const string ResetEpisode = "Reset episode progress";

    /// <summary>A Continue watching card of a show: the whole show.</summary>
    public const string ResetShow = "Reset show progress";

    /// <summary>The question before a whole show goes back to unwatched.</summary>
    public static ConfirmPrompt Prompt(string name) => new(
        $"Reset progress of \"{name}\"?", "Every episode becomes unwatched. This can't be undone.", "Reset");

    /// <summary>The question before several titles go back to unwatched.</summary>
    public static ConfirmPrompt Prompt(int titles) => new(
        $"Reset progress of {Plural.Of(titles, "title")}?", "They become unwatched. This can't be undone.", "Reset");
}
