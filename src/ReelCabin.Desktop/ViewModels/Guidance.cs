namespace ReelCabin.Desktop.ViewModels;

/// <summary>A message to act on, each part shown by itself.</summary>
/// <param name="Title">What happened.</param>
/// <param name="Steps">What to do, one action each.</param>
/// <param name="Why">What explains it, or null when the title and steps say enough.</param>
public sealed record Guidance(string Title, IReadOnlyList<string> Steps, string? Why = null);
