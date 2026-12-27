using System;
using System.Diagnostics;
using System.Security.Principal;
using Avalonia.Controls;
using TmGui.ViewModels;

namespace TmGui.Views;

public class AutoCloseMessageBoxBase : Window
{
    private IDisposable? currentCloseInteraction = null;

    protected override void OnDataContextChanged(EventArgs e)
    {
        /* Close the current handler. */
        if (this.currentCloseInteraction != null)
        {
            this.currentCloseInteraction.Dispose();
            this.currentCloseInteraction = null;
        }

        if (this.DataContext is RetryDialogueViewModel vm)
        {
            /* Assign the new close interaction. */
            this.currentCloseInteraction = vm.CloseWindowInteraction.RegisterHandler(async (int k) =>
            {
                this.Close();
                return 0;
            });
        }

        base.OnDataContextChanged(e);
    }
}
