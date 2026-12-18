using System;
using System.Windows.Forms;

namespace AssetStudio.GUI
{
    static class Program
    {
        /// <summary>
        ///  The main entry point for the application.
        /// </summary>
        [STAThread]
        static void Main(string[] args)
        {
            Application.SetHighDpiMode(HighDpiMode.SystemAware);
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            var form = new MainForm();
            if (args.Length > 0)
            {
                if (!Array.TrueForAll(args, System.IO.File.Exists) && !(args.Length == 1 && System.IO.Directory.Exists(args[0])))
                    MessageBox.Show("Open one folder or one or more existing files.");
                else
                    form.Shown += (_, _) => form.LoadPaths(args);
            }
            form.FormClosing += (s, e) =>
            {
                Environment.Exit(0);
            };
            Application.Run(form);
        }
    }
}