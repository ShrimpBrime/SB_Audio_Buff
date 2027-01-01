using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace SBAB
{
    // Register only these explicit combinations with the OS. No keyboard hook, polling,
    // service, or interception of ordinary input. Roll back a partial registration.
    internal sealed class GlobalHotkeys
    {
        internal const int MessageId = 0x0312;
        internal const int VolumeUp = 0x5341, VolumeDown = 0x5342, Mute = 0x5343, NextPreset = 0x5344;
        internal const uint Modifiers = 0x4007; // MOD_NOREPEAT | CTRL | ALT | SHIFT
        private static readonly uint[] KeysToRegister = { 0x26, 0x28, 0x4d, 0x50 };
        private readonly Func<IntPtr, int, uint, uint, bool> register;
        private readonly Func<IntPtr, int, bool> unregister;
        private IntPtr handle;
        private int count;

        [DllImport("user32.dll", SetLastError = true, ExactSpelling = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool RegisterHotKey(IntPtr hwnd, int id, uint modifiers, uint key);
        [DllImport("user32.dll", SetLastError = true, ExactSpelling = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool UnregisterHotKey(IntPtr hwnd, int id);

        internal GlobalHotkeys() : this(RegisterHotKey, UnregisterHotKey) { }

        internal GlobalHotkeys(Func<IntPtr, int, uint, uint, bool> register, Func<IntPtr, int, bool> unregister)
        {
            this.register = register;
            this.unregister = unregister;
        }

        internal bool Enabled { get { return count == KeysToRegister.Length; } }

        internal bool TryEnable(IntPtr hwnd, out string error)
        {
            error = null;
            if (Enabled && handle == hwnd) return true;
            Disable();
            if (hwnd == IntPtr.Zero) { error = "Window unavailable."; return false; }
            handle = hwnd;
            try
            {
                foreach (uint key in KeysToRegister)
                {
                    if (!register(handle, VolumeUp + count, Modifiers, key))
                    {
                        error = "A shortcut is already reserved or unavailable (Windows " + Marshal.GetLastWin32Error() + ").";
                        Disable();
                        return false;
                    }
                    count++;
                }
                return true;
            }
            catch (Exception ex) { Disable(); error = ex.Message; return false; }
        }

        internal void Disable()
        {
            for (int i = 0; i < count; i++) unregister(handle, VolumeUp + i);
            count = 0;
            handle = IntPtr.Zero;
        }

        internal bool Accepts(int command, int keyData)
        {
            if (!Enabled || command < VolumeUp || command > NextPreset) return false;
            // WM_HOTKEY low word carries the chord; high word carries the VK.
            // MOD_NOREPEAT need not be reflected in the message.
            return (keyData & 0x000f) == 7 && (uint)((keyData >> 16) & 0xffff) == KeysToRegister[command - VolumeUp];
        }
    }

    internal sealed partial class MainForm
    {
        private static readonly string HotkeyPath = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "SB Audio Buff", "hotkeys.txt");
        private readonly GlobalHotkeys hotkeys = new GlobalHotkeys();
        private bool hotkeysWanted;

        private void RestoreHotkeys()
        {
            try
            {
                hotkeysWanted = File.Exists(HotkeyPath) && new FileInfo(HotkeyPath).Length <= 32 &&
                    File.ReadAllText(HotkeyPath).Trim() == "on";
                if (hotkeysWanted) RegisterSavedHotkeys();
            }
            catch (Exception error) { status.Text = "Hotkey preference unavailable: " + error.Message; }
        }

        private void RegisterSavedHotkeys()
        {
            string error;
            if (!hotkeys.TryEnable(Handle, out error))
                status.Text = "Global hotkeys unavailable: " + error;
        }

        private void ConfigureHotkeys()
        {
            const string shortcuts = "Ctrl + Alt + Shift + Up / Down: default Windows master volume ±5%\n" +
                "Ctrl + Alt + Shift + M: toggle default Windows mute\n" +
                "Ctrl + Alt + Shift + P: next preset in the selected category\n\n" +
                "Presets require an attached, available EQ target. Shortcuts work while hidden in the tray.";
            bool disable = hotkeys.Enabled || hotkeysWanted;
            if (MessageBox.Show(this, shortcuts + "\n\n" + (disable ? "Disable global hotkeys?" : "Enable global hotkeys?"),
                "Global hotkeys", MessageBoxButtons.YesNo, MessageBoxIcon.Question, MessageBoxDefaultButton.Button2) != DialogResult.Yes) return;
            try
            {
                if (disable)
                {
                    hotkeysWanted = false;
                    hotkeys.Disable();
                    Profiles.WriteFile(HotkeyPath, new[] { "off" });
                    status.Text = "Global hotkeys disabled.";
                    return;
                }
                string error;
                if (!hotkeys.TryEnable(Handle, out error))
                {
                    status.Text = "Global hotkeys not enabled. " + error;
                    MessageBox.Show(this, error + "\nNo shortcuts were registered.", "Global hotkeys", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    return;
                }
                try { Profiles.WriteFile(HotkeyPath, new[] { "on" }); }
                catch { hotkeys.Disable(); throw; }
                hotkeysWanted = true;
                status.Text = "Global hotkeys enabled.";
            }
            catch (Exception error) { status.Text = "Hotkey change not saved: " + error.Message; }
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            if (hotkeys != null && hotkeysWanted) RegisterSavedHotkeys();
        }

        protected override void OnHandleDestroyed(EventArgs e)
        {
            if (hotkeys != null) hotkeys.Disable();
            base.OnHandleDestroyed(e);
        }

        protected override void WndProc(ref Message message)
        {
            if (message.Msg == GlobalHotkeys.MessageId && hotkeys != null &&
                hotkeys.Accepts(message.WParam.ToInt32(), message.LParam.ToInt32()))
            {
                if (IsWindowEnabled(Handle) && !devices.DroppedDown && !presetChoices.DroppedDown &&
                    (settingsMenu == null || !settingsMenu.Visible) && (trayMenu == null || !trayMenu.Visible))
                    ExecuteHotkey(message.WParam.ToInt32());
                return;
            }
            base.WndProc(ref message);
        }

        private void ExecuteHotkey(int command)
        {
            try
            {
                if (command == GlobalHotkeys.NextPreset)
                {
                    if (!TrayCanControl() || presetChoices.Items.Count == 0)
                    {
                        status.Text = "Connect an available EQ target before switching presets.";
                        return;
                    }
                    int next = (presetChoices.SelectedIndex + 1) % presetChoices.Items.Count;
                    TrayApplyPreset((TuningPreset)presetChoices.Items[next]);
                }
                else status.Text = MixerNative.AdjustDefaultMaster(command == GlobalHotkeys.VolumeUp ? 5 : -5,
                    command == GlobalHotkeys.Mute);
            }
            catch (Exception error) { status.Text = "Hotkey action unavailable: " + error.Message; }
        }
    }
}
