using System;
using System.Threading.Tasks;

namespace TmGui.Services;

public interface IRetryDialogueCreator
{
    public IRetryDialogue Create(string message, Func<Task> retryAction, Func<Task> cancelAction);


}
