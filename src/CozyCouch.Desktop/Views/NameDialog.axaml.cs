using Avalonia.Controls;
using CozyCouch.Desktop.Controls;
using CozyCouch.Desktop.ViewModels;

namespace CozyCouch.Desktop.Views;

/// <summary>
/// Asks for a name. Closes with the name typed when confirmed (Enter does that while the name can be used), or null.
/// The box has the focus, with its text selected.
/// </summary>
public partial class NameDialog : Window
{
    public NameDialog()
        : this(new NamePrompt("Name", "", "Save"))
    {
    }

    public NameDialog(NamePrompt prompt)
    {
        InitializeComponent();
        Title = prompt.Heading;
        DialogFrame.Apply(this, prompt.Heading);
        var model = new NamePromptViewModel(prompt);
        DataContext = model;
        ConfirmButton.Click += (_, _) =>
        {
            if (model.CanConfirm) Close(model.Answer);
        };
        CancelButton.Click += (_, _) => Close(null);
        Opened += (_, _) =>
        {
            Input.Focus();
            Input.SelectAll();
        };
    }
}
