using TmGui.Views;

namespace TmGui.Services.MessageBox;

public class RetryDialogueForGui : IRetryDialogue
{
    private readonly RetryDialogueWindow window;

    public RetryDialogueForGui(RetryDialogueWindow window)
    {
        this.window = window;
    }

    public void Show() => this.window.Show();
    public void Close() => this.window.Close();
}