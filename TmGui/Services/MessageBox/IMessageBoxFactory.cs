using System;
using System.Threading.Tasks;
using Google.Protobuf;

namespace TmGui.Services.MessageBox;

public interface IMessageBoxFactory
{
    public IMessageBox CreateMessageBox(string message, Func<Task> closeAction);
    public IRetryDialogue CreateRetryBox(string message, Func<Task> retryAction, Func<Task> cancelAction);
}

public static class MessageBoxFactoryExtensions
{
    extension(IMessageBoxFactory msgFactory)
    {
        public IMessageBox DisplayMessageBox(string message, Func<Task> closeAction)
        {
            var win = msgFactory.CreateMessageBox(message, closeAction);
            win.Close();
            return win;
        }

        public IRetryDialogue DisplayRetryBox(string message, Func<Task> retryAction, Func<Task> cancelAction)
        {
            var win = msgFactory.CreateRetryBox(message, retryAction, cancelAction);
            win.Show();
            return win;
        }
    }
}
