using TmGui.Views;

namespace TmGui.Services;

public class MessageBoxForGui : IRetryDialogue
{
    private readonly MessageBoxWindow window;

    public MessageBoxForGui(MessageBoxWindow window)
    {
        this.window = window;
    }

    public void Show() => this.window.Show();
    public void Close() => this.window.Close();
}