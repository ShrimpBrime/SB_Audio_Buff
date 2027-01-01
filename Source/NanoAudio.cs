using System;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;

namespace SBAB
{
    internal sealed partial class MainForm
    {
        private NanoAudioWindow nanoAudio;

        private void OpenNanoAudio()
        {
            if (!IsWindowEnabled(Handle)) return;
            if (nanoAudio != null && !nanoAudio.IsDisposed)
            {
                nanoAudio.Activate();
                return;
            }
            NanoAudioWindow window = null;
            try
            {
                // Intentionally independent of main form visibility: hiding the main
                // window must not hide the compact control surface.
                window = new NanoAudioWindow(skin, SyncNanoTuning, NanoApplyPreset,
                    NanoToggleBypass, ShowFromTray) { Icon = Icon };
                nanoAudio = window;
                window.FormClosed += delegate { if (nanoAudio == window) nanoAudio = null; };
                window.Show();
            }
            catch (Exception error)
            {
                if (window != null) window.Dispose();
                nanoAudio = null;
                ShowFromTray();
                ShowProblem(error);
            }
        }

        private void SyncNanoTuning(NanoAudioWindow window)
        {
            var target = devices.SelectedItem as Endpoint;
            EqSettings applied = config == null ? null : config.Settings;
            bool canControl = TrayCanControl();
            window.SetTuning(customPresets, target == null ? null : target.Name,
                canControl, applied != null && applied.Bypass);
        }

        private string NanoApplyPreset(TuningPreset preset)
        {
            if (!TrayCanControl()) return "Connect an available EQ target.";
            if (preset.Custom)
            {
                // Resolve again so a deleted/replaced custom profile cannot be applied
                // from a stale dropdown item.
                preset = customPresets.FirstOrDefault(p => Profiles.SameName(p.Name, preset.Name));
                if (preset == null) return "Profile no longer exists.";
            }
            if (!presetChoices.Items.Contains(preset))
                presetCategories.SelectedIndex = (int)preset.Category;
            presetChoices.SelectedItem = preset;
            return ApplyPreset(preset) ? "Applied " + preset.Name + "." : status.Text;
        }

        private string NanoToggleBypass()
        {
            if (!TrayCanControl()) return "Connect an available EQ target.";
            bool target = !config.Settings.Bypass;
            return Save(bypassEnabled: target) ? (target ? "EQ bypassed." : "EQ enabled.") : status.Text;
        }
    }

    internal sealed class NanoAudioWindow : Form
    {
        private readonly Skin skin;
        private readonly Action<NanoAudioWindow> readTuning;
        private readonly Func<TuningPreset, string> applyPreset;
        private readonly Func<string> toggleBypass;
        private readonly Label output = new Label();
        private readonly Label eqTarget = new Label();
        private readonly Label status = new Label();
        private readonly ComboBox presets = new ComboBox();
        private readonly Button apply = new Button();
        private readonly Button bypass = new ReadableButton();
        private readonly MixerRow master;
        private readonly Timer refresh = new Timer { Interval = 200 };
        private MixerEngine engine;
        private MixerSnapshot previous;
        private TuningPreset[] lastCustom;
        private bool disposed;
        private bool hasActionStatus;

        internal NanoAudioWindow(Skin skin, Action<NanoAudioWindow> readTuning,
            Func<TuningPreset, string> applyPreset, Func<string> toggleBypass, Action openMain,
            Func<MixerEngine> createEngine = null)
        {
            this.skin = skin;
            this.readTuning = readTuning;
            this.applyPreset = applyPreset;
            this.toggleBypass = toggleBypass;
            Text = "SB Audio Buff | Nano Audio";
            Font = new Font("Segoe UI", 10F);
            BackColor = skin.Window; ForeColor = skin.Text;
            AutoScaleMode = AutoScaleMode.Font;
            FormBorderStyle = FormBorderStyle.FixedToolWindow;
            ShowInTaskbar = false; MaximizeBox = false; MinimizeBox = false;
            StartPosition = FormStartPosition.Manual;
            ClientSize = new Size(450, 268);
            var root = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 6,
                Padding = new Padding(12, 8, 12, 8), Margin = Padding.Empty };
            foreach (int height in new[] { 32, 26, 72, 28, 36 })
                root.RowStyles.Add(new RowStyle(SizeType.Absolute, height));
            root.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            Controls.Add(root);
            var header = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 3, RowCount = 1, Margin = Padding.Empty };
            header.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            header.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 64));
            header.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 120));
            var title = new Label { Text = "Nano Audio", ForeColor = skin.Accent, Dock = DockStyle.Fill,
                TextAlign = ContentAlignment.MiddleLeft, Font = new Font("Segoe UI Semibold", 16F), Margin = Padding.Empty };
            header.Controls.Add(title, 0, 0);
            var pin = new CheckBox { Text = "Pin", Dock = DockStyle.Fill, Margin = Padding.Empty,
                AccessibleName = "Keep Nano Audio on top" };
            pin.CheckedChanged += delegate { TopMost = pin.Checked; };
            header.Controls.Add(pin, 1, 0);
            var full = new Button { Text = "Open full app" };
            StyleAction(full);
            full.Click += delegate { openMain(); };
            header.Controls.Add(full, 2, 0);
            root.Controls.Add(header, 0, 0);

            SetupLabel(output, "Reading Windows default output…", skin.Muted);
            root.Controls.Add(output, 0, 1);
            master = new MixerRow(skin, Send) { Dock = DockStyle.Fill, Margin = new Padding(0, 0, 0, 4) };
            master.Clear("Master volume", "Default output");
            root.Controls.Add(master, 0, 2);
            SetupLabel(eqTarget, "EQ target: not connected", skin.Muted);
            root.Controls.Add(eqTarget, 0, 3);

            var actions = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 3, RowCount = 1, Margin = Padding.Empty };
            actions.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            actions.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 68));
            actions.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 112));
            presets.Dock = DockStyle.Fill; presets.DropDownStyle = ComboBoxStyle.DropDownList;
            presets.BackColor = skin.Plot; presets.ForeColor = skin.Text; presets.Margin = new Padding(0, 5, 4, 0);
            presets.AccessibleName = "Nano Audio preset";
            actions.Controls.Add(presets, 0, 0);
            apply.Text = "Apply"; StyleAction(apply);
            apply.Click += delegate
            {
                var preset = presets.SelectedItem as TuningPreset;
                if (preset != null) ShowAction(applyPreset(preset));
                readTuning(this);
            };
            actions.Controls.Add(apply, 1, 0);
            bypass.Text = "Bypass EQ"; StyleAction(bypass);
            bypass.Click += delegate { ShowAction(toggleBypass()); readTuning(this); };
            actions.Controls.Add(bypass, 2, 0);
            root.Controls.Add(actions, 0, 4);
            SetupLabel(status, "Windows master volume · EQ target independent", skin.Muted);
            status.AutoEllipsis = true;
            root.Controls.Add(status, 0, 5);
            SetTuning(new TuningPreset[0], null, false, false);

            refresh.Tick += delegate { ReadSnapshot(); readTuning(this); };
            Shown += delegate
            {
                Rectangle area = Screen.FromPoint(Cursor.Position).WorkingArea;
                Location = new Point(Math.Max(area.Left, area.Right - Width - 12),
                    Math.Max(area.Top, area.Bottom - Height - 12));
                UiStyle.FitToWorkingArea(this);
                readTuning(this);
                try
                {
                    engine = createEngine == null ? MixerEngine.CreateMasterOnly() : createEngine();
                }
                catch (Exception error) { ShowAction("Master volume unavailable: " + error.Message); }
                refresh.Start();
            };
        }

        private void StyleAction(Button button)
        {
            button.Dock = DockStyle.Fill; button.Margin = new Padding(2, 1, 0, 2);
            button.EnabledChanged += delegate { UiStyle.ApplyButton(button, skin, false); };
            UiStyle.ApplyButton(button, skin, false);
        }

        private static void SetupLabel(Label label, string text, Color color)
        {
            label.Text = text; label.ForeColor = color; label.Dock = DockStyle.Fill;
            label.AutoEllipsis = true; label.Margin = Padding.Empty; label.TextAlign = ContentAlignment.MiddleLeft;
        }

        private void ShowAction(string message)
        {
            hasActionStatus = true; status.Text = message;
        }

        private long Send(string id, MixerGroup group, int? volume, bool? mute)
        {
            hasActionStatus = false;
            return engine == null ? 0 : engine.Set(id, group, volume, mute);
        }

        private void ReadSnapshot()
        {
            MixerSnapshot snapshot = engine == null ? null : engine.Latest;
            if (snapshot == null || ReferenceEquals(snapshot, previous)) return;
            if (previous == null || !string.Equals(previous.EndpointId, snapshot.EndpointId, StringComparison.Ordinal))
                master.Clear("Master volume", "Default output");
            previous = snapshot;
            output.Text = snapshot.EndpointId == null ? "Windows default output unavailable" : "Windows default: " + snapshot.EndpointName;
            if (snapshot.Master != null) master.Apply(snapshot.EndpointId, snapshot.Master, snapshot.Through, "Default output");
            else master.Clear("Master volume", "Unavailable");
            if (snapshot.Message != null) hasActionStatus = false;
            if (!hasActionStatus)
                status.Text = snapshot.Message ?? "Windows master volume · EQ target independent";
        }

        internal void SetTuning(TuningPreset[] custom, string target, bool canControl, bool bypassed)
        {
            // Do not repopulate a dropdown while the user is selecting a preset.
            if (!ReferenceEquals(lastCustom, custom) && !presets.DroppedDown)
            {
                var selected = presets.SelectedItem as TuningPreset;
                lastCustom = custom;
                var available = TuningPreset.BuiltIns.Concat(custom).ToArray();
                presets.BeginUpdate();
                try
                {
                    presets.Items.Clear(); presets.Items.AddRange(available);
                    presets.SelectedItem = selected == null ? available[0] :
                        available.FirstOrDefault(p => p.Custom == selected.Custom && Profiles.SameName(p.Name, selected.Name))
                        ?? available[0];
                }
                finally { presets.EndUpdate(); }
            }
            eqTarget.Text = "EQ: " + (target ?? "not selected") + (canControl ? (bypassed ? " · bypassed" : " · active") : " · unavailable");
            presets.Enabled = apply.Enabled = bypass.Enabled = canControl;
            string caption = bypassed && canControl ? "Enable EQ" : "Bypass EQ";
            if (bypass.Text != caption) bypass.Text = caption;
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing && !disposed)
            {
                disposed = true; refresh.Stop(); refresh.Dispose();
                if (engine != null) { engine.Dispose(); engine = null; }
            }
            base.Dispose(disposing);
        }
    }
}
