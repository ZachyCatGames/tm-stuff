using System;
using System.Threading.Tasks;
using Google.Protobuf;
using TmGui.Services;
using TmGui.ViewModels;
using TmGui.Views;

namespace TmGui.Services.MessageBox;

public class MessageBoxFactoryForGui : IMessageBoxFactory
{
    public IMessageBox CreateMessageBox(string message, Func<Task> closeAction)
    {
        var window = new MessageBoxWindow()
        {
            DataContext = new MessageBoxViewModel(message, closeAction)
        };
        return new MessageBoxForGui(window);
    }

    public IRetryDialogue CreateRetryBox(string message, Func<Task> retryAction, Func<Task> cancelAction)
    {
        var window = new RetryDialogueWindow()
        {
            DataContext = new RetryDialogueViewModel(message, retryAction, cancelAction)
        };
        return new RetryDialogueForGui(window);
    }
}