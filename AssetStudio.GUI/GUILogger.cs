using System;
using System.Windows.Forms;

namespace AssetStudio.GUI
{
    class GUILogger : ILogger
    {
        public bool ShowErrorMessage = true;
        private Action<string> action;
        private readonly System.Collections.Generic.Queue<string> messages = new();
        public string Snapshot()
        {
            lock (messages) return string.Join(Environment.NewLine, messages);
        }

        public bool Silent { get; set; }
        public LoggerEvent Flags { get; set; }

        public GUILogger(Action<string> action)
        {
            this.action = action;
        }

        public void Log(LoggerEvent loggerEvent, string message)
        {
            if (!Flags.HasFlag(loggerEvent) || Silent)
                return;

            lock (messages)
            {
                if (messages.Count >= 500) messages.Dequeue();
                messages.Enqueue($"{DateTime.Now:HH:mm:ss} [{loggerEvent}] {message}");
            }
            switch (loggerEvent)
            {
                case LoggerEvent.Error:
                    if (ShowErrorMessage)
                    {
                        MessageBox.Show(message);
                    }
                    break;
                default:
                    action(message);
                    break;
            }
        }
    }
}
