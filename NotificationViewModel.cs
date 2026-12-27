
using System;
using System.Windows.Input;

namespace FinancialApplication
{
    // This script just holds the logic for making the notifications appear and disappear
    // I wanna merge the functions in MainWindow.axaml.cs into here but that does break the program... for now
    public class NotificationViewModel
    {
        public string Message { get; set; }

        public ICommand DismissCommand { get; }

        public NotificationViewModel(
            string message,
            Action<NotificationViewModel> dismiss)
        {
            Message = message;
            DismissCommand = new DismissNotificationCommand(
                () => dismiss(this));
        }
    }

    public class DismissNotificationCommand : ICommand
    {
        private readonly Action execute;

        public DismissNotificationCommand(Action execute)
        {
            this.execute = execute;
        }

        public event EventHandler? CanExecuteChanged;

        public bool CanExecute(object? parameter) => true;

        public void Execute(object? parameter)
        {
            execute();
        }
    }
}
