using System;
using System.Threading.Tasks;

namespace TmGui.Services;

public interface IMessageBoxFactory
{
    public IRetryDialogue CreateRetryBox(string message, Func<Task> retryAction, Func<Task> cancelAction);
}
