using System;
using System.ComponentModel;
using System.IO;
using System.Linq;
using System.Windows.Forms;

namespace SBAB
{
    internal sealed partial class MainForm
    {
        private readonly string trayFavoritesPath = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "SB Audio Buff", "tray-favorites.txt");
        private NotifyIcon tray;
        private ContextMenuStrip trayMenu;

        private void InitializeTray()
        {
            trayMenu = new ContextMenuStrip();
            trayMenu.Opening += BuildTrayMenu;
            tray = new NotifyIcon { Icon = Icon, ContextMenuStrip = trayMenu, Text = "SB Audio Buff" };
            tray.MouseDoubleClick += delegate(object sender, MouseEventArgs args)
            {
                if (args.Button == MouseButtons.Left) ShowFromTray();
            };
            UpdateTrayTooltip();
            tray.Visible = true;
        }

        private void DisposeTray()
        {
            if (tray == null) return;
            tray.Visible = false;
            tray.Dispose();
            trayMenu.Dispose();
            tray = null;
        }

        private void ShowFromTray()
        {
            bool wasHidden = !Visible;
            if (wasHidden) Show();
            if (WindowState == FormWindowState.Minimized) WindowState = trayWindowState;
            if (wasHidden && WindowState == FormWindowState.Normal) UiStyle.FitToWorkingArea(this);
            Activate();
        }

        private FormWindowState trayWindowState = FormWindowState.Normal;

        private void HideToTray()
        {
            if (tray == null) return;
            if (audioMixer != null) audioMixer.Close();
            if (helpWindow != null) helpWindow.Close();
            if (diagnosticsWindow != null) diagnosticsWindow.Close();
            if (WindowState != FormWindowState.Minimized) trayWindowState = WindowState;
            Hide();
        }

        private Endpoint AppliedOutput(EqSettings applied)
        {
            if (applied == null) return null;
            return devices.Items.Cast<Endpoint>().FirstOrDefault(item => item.Id == applied.Device);
        }

        private void UpdateTrayTooltip()
        {
            if (tray == null) return;
            EqSettings applied = config == null ? null : config.Settings;
            Endpoint output = AppliedOutput(applied);
            tray.Text = TrayAudioState.Tooltip(output == null ? null : output.Name,
                output != null && output.Available ? applied : null, PhoneServerRunning);
        }

        private bool TrayCanControl()
        {
            var output = devices.SelectedItem as Endpoint;
            return TrayAudioState.CanControl(output, config == null ? null : config.Settings, IsWindowEnabled(Handle));
        }

        private void TrayToggleBypass()
        {
            if (!TrayCanControl()) return;
            if (!Save(bypassEnabled: !config.Settings.Bypass)) ShowFromTray();
        }

        private void TrayApplyPreset(TuningPreset preset)
        {
            if (!TrayCanControl()) return;
            if (!presetChoices.Items.Contains(preset))
                presetCategories.SelectedIndex = (int)preset.Category;
            presetChoices.SelectedItem = preset;
            if (!ApplyPreset(preset)) ShowFromTray();
        }

        private void BuildTrayMenu(object sender, CancelEventArgs args)
        {
            foreach (ToolStripItem oldItem in trayMenu.Items.Cast<ToolStripItem>().ToArray()) oldItem.Dispose();
            trayMenu.Items.Clear();

            EqSettings applied = config == null ? null : config.Settings;
            Endpoint output = AppliedOutput(applied);
            string outputName = output == null ? (applied == null ? "No output connected" : "Saved output offline") : output.Name;
            if (output != null && !output.Available) outputName += " (offline)";

            trayMenu.Items.Add(new ToolStripMenuItem("Show SB Audio Buff", null, delegate { ShowFromTray(); }));
            trayMenu.Items.Add(new ToolStripMenuItem("Nano Audio", null, delegate { OpenNanoAudio(); }) { Enabled = IsWindowEnabled(Handle) });
            trayMenu.Items.Add(new ToolStripMenuItem("Audio Mixer", null, delegate { ShowFromTray(); OpenMixer(); }));
            trayMenu.Items.Add(new ToolStripMenuItem(PhoneServerRunning ? "Phone speaker · server on" : "Phone speaker",
                null, delegate { ShowFromTray(); OpenPhoneSpeaker(); }));
            if (PhoneServerRunning)
            {
                if (phoneSpeaker.RemoteAllowed)
                    trayMenu.Items.Add(new ToolStripMenuItem("Disable phone remote control", null,
                        delegate { if (phoneSpeaker != null && !phoneSpeaker.IsDisposed) phoneSpeaker.DisableRemote(); }));
                trayMenu.Items.Add(new ToolStripMenuItem("Stop phone server", null, delegate { StopPhoneSharing(); }));
            }
            trayMenu.Items.Add(new ToolStripMenuItem("Output · " + EscapeMenuText(outputName)) { Enabled = false });
            trayMenu.Items.Add(new ToolStripSeparator());
            bool canControl = TrayCanControl();
            trayMenu.Items.Add(new ToolStripMenuItem("Bypass EQ", null, delegate { TrayToggleBypass(); })
            {
                Enabled = canControl,
                Checked = applied != null && applied.Bypass
            });
            trayMenu.Items.Add(BuildFavoritesMenu(applied, canControl));
            trayMenu.Items.Add(new ToolStripSeparator());
            trayMenu.Items.Add(new ToolStripMenuItem("Hide to tray", null, delegate { HideToTray(); })
            {
                Enabled = Visible && IsWindowEnabled(Handle)
            });
            trayMenu.Items.Add(new ToolStripMenuItem("Exit SB Audio Buff", null, delegate { Close(); })
            {
                Enabled = IsWindowEnabled(Handle)
            });
        }

        private ToolStripMenuItem BuildFavoritesMenu(EqSettings applied, bool canControl)
        {
            var menu = new ToolStripMenuItem("Favorite presets");
            TrayFavorites favorites;
            try { favorites = TrayFavorites.Load(trayFavoritesPath); }
            catch (Exception error)
            {
                if (!(error is IOException) && !(error is UnauthorizedAccessException)) throw;
                menu.DropDownItems.Add(new ToolStripMenuItem("Favorites unavailable") { Enabled = false });
                return menu;
            }

            var all = TuningPreset.BuiltIns.Concat(customPresets).ToArray();
            foreach (TuningPreset entry in all.Where(favorites.Contains))
            {
                TuningPreset preset = entry;
                menu.DropDownItems.Add(new ToolStripMenuItem(EscapeMenuText(preset.ToString()), null, delegate { TrayApplyPreset(preset); })
                {
                    Enabled = canControl,
                    Checked = applied != null && !applied.Bypass && OutputTuning.SameCurve(applied, preset.Settings)
                });
            }

            var choose = new ToolStripMenuItem("Choose favorites");
            foreach (TuningPreset entry in all)
            {
                TuningPreset preset = entry;
                choose.DropDownItems.Add(new ToolStripMenuItem(EscapeMenuText(preset.ToString()), null, delegate
                {
                    try { favorites.Toggle(preset); }
                    catch (Exception error)
                    {
                        if (!(error is IOException) && !(error is UnauthorizedAccessException)) throw;
                        ShowFromTray();
                        status.Text = "Could not update tray favorites. " + error.Message;
                    }
                }) { Checked = favorites.Contains(preset) });
            }

            if (menu.DropDownItems.Count == 0)
                menu.DropDownItems.Add(new ToolStripMenuItem("No favorite presets selected") { Enabled = false });
            menu.DropDownItems.Add(new ToolStripSeparator());
            menu.DropDownItems.Add(choose);
            return menu;
        }

        private static string EscapeMenuText(string value) { return value.Replace("&", "&&"); }
    }
}
