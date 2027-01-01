using System;
using System.IO;
using System.Windows.Forms;
using Microsoft.Win32;

namespace SBAB
{
    internal enum StartupState { Disabled, Current, OtherPath }

    internal static class StartupPreference
    {
        private const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
        private const string Entry = "SB Audio Buff";
        internal const string TrayArgument = "--tray";

        internal static bool StartsInTray(string[] arguments)
        {
            return arguments != null && arguments.Length == 1 && string.Equals(arguments[0], TrayArgument, StringComparison.Ordinal);
        }

        internal static string Command(string executable)
        {
            if (string.IsNullOrWhiteSpace(executable) || !Path.IsPathRooted(executable) ||
                executable.IndexOfAny(new[] { '"', '\r', '\n', '\0' }) >= 0 ||
                !string.Equals(Path.GetExtension(executable), ".exe", StringComparison.OrdinalIgnoreCase))
                throw new ArgumentException("Use an absolute executable path.");
            string command = "\"" + executable + "\" " + TrayArgument;
            if (command.Length > 260) throw new ArgumentException("Startup path is too long. Move SBAB to a shorter permanent path.");
            return command;
        }

        internal static StartupState State(string value, string executable)
        {
            if (value == null) return StartupState.Disabled;
            try
            {
                return string.Equals(value, Command(executable), StringComparison.OrdinalIgnoreCase)
                    ? StartupState.Current : StartupState.OtherPath;
            }
            catch (ArgumentException) { return StartupState.OtherPath; }
        }

        internal static StartupState Read()
        {
            using (var key = Registry.CurrentUser.OpenSubKey(RunKey))
            {
                if (key == null) return StartupState.Disabled;
                object value = key.GetValue(Entry, null, RegistryValueOptions.DoNotExpandEnvironmentNames);
                return State(value == null ? null : value as string ?? "<other entry>", Application.ExecutablePath);
            }
        }

        internal static void Set(bool enabled)
        {
            if (enabled)
            {
                string command = Command(Application.ExecutablePath);
                using (var key = Registry.CurrentUser.CreateSubKey(RunKey))
                {
                    if (key == null) throw new IOException("Windows startup settings are unavailable.");
                    key.SetValue(Entry, command, RegistryValueKind.String);
                }
            }
            else
            {
                using (var key = Registry.CurrentUser.OpenSubKey(RunKey, true))
                    if (key != null) key.DeleteValue(Entry, false);
            }
        }
    }

    internal sealed partial class MainForm
    {
        private ToolStripMenuItem BuildStartupMenu()
        {
            try
            {
                StartupState state = StartupPreference.Read();
                return new ToolStripMenuItem(state == StartupState.OtherPath ? "Start with Windows (old path…)" : "Start with Windows (tray)…",
                    null, delegate { ConfigureStartup(); }) { ForeColor = Ink, Checked = state != StartupState.Disabled };
            }
            catch (Exception)
            {
                return new ToolStripMenuItem("Start with Windows unavailable") { ForeColor = Ink, Enabled = false };
            }
        }

        private void ConfigureStartup()
        {
            try
            {
                StartupState state = StartupPreference.Read();
                bool enable;
                if (state == StartupState.OtherPath)
                {
                    var answer = MessageBox.Show(this, "A startup entry exists for a different Audio Buff build or path.\n\n" +
                        "Yes: update it to this executable. No: remove the startup entry. Cancel: leave it unchanged.",
                        "Start with Windows", MessageBoxButtons.YesNoCancel, MessageBoxIcon.Question, MessageBoxDefaultButton.Button3);
                    if (answer == DialogResult.Cancel) return;
                    enable = answer == DialogResult.Yes;
                }
                else
                {
                    enable = state == StartupState.Disabled;
                    if (MessageBox.Show(this, enable ?
                        "Launch this copy of SB Audio Buff in the tray when you sign in to Windows?\n\nKeep the extracted executable at this path." :
                        "Stop launching SB Audio Buff automatically at sign-in?",
                        "Start with Windows", MessageBoxButtons.YesNo, MessageBoxIcon.Question,
                        MessageBoxDefaultButton.Button2) != DialogResult.Yes) return;
                }
                StartupPreference.Set(enable);
                status.Text = enable ? "Start with Windows enabled · launches in tray." : "Start with Windows disabled.";
            }
            catch (Exception error) { ShowProblem(error); }
        }
    }
}
