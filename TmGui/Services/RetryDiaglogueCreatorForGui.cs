using System;
using System.Threading.Tasks;
using TmGui.Services;
using TmGui.ViewModels;
using TmGui.Views;

namespace TmGui.Services;

public class RetryDialogueCreatorForGui : IRetryDialogueCreator
{
    public IRetryDialogue Create(string message, Func<Task> retryAction, Func<Task> cancelAction)
    {
        var window = new RetryDialogueWindow()
        {
            DataContext = new RetryDialogueViewModel(message, retryAction, cancelAction)
        };
        return new RetryDialogueForGui(window);
    }
}