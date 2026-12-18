using System;
using System.Diagnostics;
using System.IO;
using System.Net.Http;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Windows.Forms;
using Newtonsoft.Json.Linq;

namespace AssetStudio.GUI;

partial class MainForm
{
    private static readonly HttpClient Updates = new() { Timeout = TimeSpan.FromSeconds(12) };
    private bool checkingUpdates;

    private void AddUpdateMenu()
    {
        var automatic = new ToolStripMenuItem("Check for updates at startup")
        {
            CheckOnClick = true, Checked = Properties.Settings.Default.CheckForUpdates
        };
        automatic.CheckedChanged += (_, _) =>
        {
            Properties.Settings.Default.CheckForUpdates = automatic.Checked;
            Properties.Settings.Default.Save();
        };
        optionsToolStripMenuItem.DropDownItems.Add(automatic);
        miscToolStripMenuItem.DropDownItems.Add("Check for updates", null, async (_, _) => await CheckUpdates(false));
        if (automatic.Checked) Shown += async (_, _) => await CheckUpdates(true);
    }

    private async Task CheckUpdates(bool silent)
    {
        if (checkingUpdates) return;
        checkingUpdates = true;
        try
        {
            var build = JObject.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "build-info.json")));
            string repo = (string)build["repository"];
            long current = build.Value<long>("number");
            if (current <= 0 || repo == null || !Regex.IsMatch(repo, @"\A[A-Za-z0-9_-]+/[A-Za-z0-9_.-]+\z"))
                throw new InvalidDataException("Invalid GitHub Actions build information.");
            using var request = new HttpRequestMessage(HttpMethod.Get,
                $"https://api.github.com/repos/{repo}/actions/workflows/build.yml/runs?branch=main&event=push&status=success&per_page=1");
            request.Headers.UserAgent.ParseAdd("tStudio/1.0");
            using var response = await Updates.SendAsync(request);
            response.EnsureSuccessStatusCode();
            var runs = JObject.Parse(await response.Content.ReadAsStringAsync())["workflow_runs"] as JArray;
            if (runs == null || runs.Count == 0) throw new InvalidDataException("No successful main build found.");
            long latest = runs[0].Value<long>("run_number");
            long id = runs[0].Value<long>("id");
            if (latest <= 0 || id <= 0) throw new InvalidDataException("Invalid workflow response.");
            if (latest <= current)
            {
                if (!silent) StatusStripUpdate($"No newer main build found (#{current}).");
                return;
            }
            string question = Properties.Settings.Default.ChineseUI ? $"发现新版 #{latest}，打开下载页面？" : $"Build #{latest} is available. Open the download page?";
            if (!IsDisposed && MessageBox.Show(this, question, "tStudio", MessageBoxButtons.YesNo) == DialogResult.Yes)
                Process.Start(new ProcessStartInfo($"https://github.com/{repo}/actions/runs/{id}") { UseShellExecute = true });
        }
        catch (Exception ex)
        {
            if (!silent && !IsDisposed) MessageBox.Show(this, ex.Message, "tStudio");
            else Logger.Verbose(ex.Message);
        }
        finally { checkingUpdates = false; }
    }
}
