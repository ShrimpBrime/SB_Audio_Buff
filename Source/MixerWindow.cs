using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;

namespace SBAB
{
    internal sealed partial class MainForm
    {
        private MixerWindow audioMixer;

        private void OpenMixer()
        {
            if (audioMixer != null && !audioMixer.IsDisposed)
            {
                if (audioMixer.WindowState == FormWindowState.Minimized) audioMixer.WindowState = FormWindowState.Normal;
                if (!audioMixer.Visible) audioMixer.Show(this);
                audioMixer.Activate();
                return;
            }
            MixerWindow window = null;
            try
            {
                window = new MixerWindow(skin) { Icon = Icon };
                audioMixer = window;
                window.FormClosed += delegate { if (audioMixer == window) audioMixer = null; };
                window.Show(this);
            }
            catch (Exception error)
            {
                if (window != null) window.Dispose();
                audioMixer = null;
                MessageBox.Show(this, error.Message, "Audio Mixer", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
        }
    }

    internal sealed class MixerWindow : Form
    {
        private readonly Skin skin;
        private readonly Label output = new Label();
        private readonly Label status = new Label();
        private readonly Label empty = new Label();
        private readonly FlowLayoutPanel list = new FlowLayoutPanel();
        private readonly Dictionary<string, MixerRow> rows = new Dictionary<string, MixerRow>(StringComparer.OrdinalIgnoreCase);
        private readonly MixerRow master;
        private readonly Timer refresh = new Timer { Interval = 150 };
        private MixerEngine engine;
        private MixerSnapshot previous;
        private string endpoint;
        private bool disposed;

        internal MixerWindow(Skin skin)
        {
            this.skin = skin;
            Text = "SB Audio Buff | Audio Mixer";
            Font = new Font("Segoe UI", 10F);
            BackColor = skin.Window;
            ForeColor = skin.Text;
            AutoScaleMode = AutoScaleMode.Font;
            StartPosition = FormStartPosition.CenterParent;
            ClientSize = new Size(684, 510);
            MinimumSize = new Size(550, 365);
            ShowInTaskbar = false;

            var root = new TableLayoutPanel
            {
                Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 6,
                Padding = new Padding(16, 12, 16, 10), Margin = Padding.Empty
            };
            foreach (int h in new[] { 48, 32, 80, 39 }) root.RowStyles.Add(new RowStyle(SizeType.Absolute, h));
            root.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            root.RowStyles.Add(new RowStyle(SizeType.Absolute, 48));
            Controls.Add(root);

            root.Controls.Add(new Label { Dock = DockStyle.Fill, Text = "Audio Mixer", ForeColor = skin.Accent,
                Font = new Font("Segoe UI Semibold", 22F), Margin = Padding.Empty, TextAlign = ContentAlignment.MiddleLeft }, 0, 0);
            output.Dock = DockStyle.Fill; output.ForeColor = skin.Muted;
            output.AutoEllipsis = true; output.TextAlign = ContentAlignment.MiddleLeft; output.Text = "Opening Windows default playback device…";
            root.Controls.Add(output, 0, 1);

            master = new MixerRow(skin, Send) { Dock = DockStyle.Fill, Margin = new Padding(0, 2, 0, 5) };
            master.Clear("Master volume", "Default output");
            root.Controls.Add(master, 0, 2);

            var section = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, Margin = Padding.Empty };
            section.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            section.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 95));
            section.Controls.Add(new Label { Text = "Applications", Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleLeft,
                Font = new Font("Segoe UI Semibold", 12F), ForeColor = skin.Text, Margin = Padding.Empty }, 0, 0);
            var reload = new Button { Text = "Refresh", Dock = DockStyle.Fill, BackColor = skin.Panel,
                ForeColor = skin.Text, FlatStyle = FlatStyle.Flat, Margin = new Padding(3, 1, 0, 4) };
            UiStyle.ApplyButton(reload, skin, false);
            reload.Click += delegate { if (engine != null) engine.Refresh(); };
            section.Controls.Add(reload, 1, 0);
            root.Controls.Add(section, 0, 3);

            list.Dock = DockStyle.Fill; list.FlowDirection = FlowDirection.TopDown;
            list.WrapContents = false; list.AutoScroll = true; list.Margin = Padding.Empty;
            list.BackColor = skin.Window;
            empty.Text = "Play audio in an application to see it here.";
            empty.ForeColor = skin.Muted; empty.TextAlign = ContentAlignment.MiddleLeft;
            empty.Height = 54; empty.Margin = new Padding(4, 4, 4, 4);
            list.Controls.Add(empty);
            list.ClientSizeChanged += delegate { ResizeRows(); };
            root.Controls.Add(list, 0, 4);

            status.Dock = DockStyle.Fill; status.ForeColor = skin.Muted;
            status.Text = "Reading Windows audio sessions…";
            status.TextAlign = ContentAlignment.MiddleLeft;
            root.Controls.Add(status, 0, 5);

            refresh.Tick += delegate { ReadSnapshot(); };
            Shown += delegate
            {
                UiStyle.FitToWorkingArea(this);
                // No session worker or timer exists outside this window's lifetime.
                try
                {
                    engine = new MixerEngine();
                    refresh.Start();
                }
                catch (Exception error) { status.Text = "Could not open mixer: " + error.Message; status.ForeColor = Skin.Warning; }
            };
        }

        private long Send(string id, MixerGroup group, int? volume, bool? mute)
        {
            return engine == null ? 0 : engine.Set(id, group, volume, mute);
        }

        private void ResizeRows()
        {
            int width = Math.Max(1, list.ClientSize.Width - SystemInformation.VerticalScrollBarWidth - 10);
            foreach (MixerRow row in rows.Values) if (row.Width != width) row.Width = width;
            empty.Width = width;
        }

        private void ReadSnapshot()
        {
            MixerSnapshot snapshot = engine == null ? null : engine.Latest;
            if (snapshot == null || ReferenceEquals(previous, snapshot)) return;
            previous = snapshot;
            bool changed = !string.Equals(endpoint, snapshot.EndpointId, StringComparison.Ordinal);
            endpoint = snapshot.EndpointId;
            if (changed)
            {
                master.Clear("Master volume", "Default output");
                foreach (MixerRow row in rows.Values.ToArray()) { list.Controls.Remove(row); row.Dispose(); }
                rows.Clear();
            }

            output.Text = string.IsNullOrEmpty(endpoint) ? "Windows default output unavailable" :
                "Default output: " + snapshot.EndpointName;
            if (snapshot.Master != null)
                master.Apply(endpoint, snapshot.Master, snapshot.Through, "Default output");
            else master.Clear("Master volume", "Unavailable");

            var keys = new HashSet<string>(snapshot.Apps.Select(g => g.Key), StringComparer.OrdinalIgnoreCase);
            bool topology = changed || keys.Count != rows.Count || rows.Keys.Any(k => !keys.Contains(k));
            if (topology)
            {
                list.SuspendLayout();
                foreach (string removed in rows.Keys.Where(k => !keys.Contains(k)).ToArray())
                {
                    MixerRow row = rows[removed];
                    list.Controls.Remove(row); rows.Remove(removed); row.Dispose();
                }
                foreach (MixerGroup group in snapshot.Apps)
                {
                    if (rows.ContainsKey(group.Key)) continue;
                    var row = new MixerRow(skin, Send) { Margin = new Padding(0, 0, 0, 5) };
                    rows.Add(group.Key, row);
                    list.Controls.Add(row);
                }
                for (int i = 0; i < snapshot.Apps.Length; i++)
                    list.Controls.SetChildIndex(rows[snapshot.Apps[i].Key], i);
                list.ResumeLayout();
                ResizeRows();
            }

            foreach (MixerGroup group in snapshot.Apps)
                rows[group.Key].Apply(endpoint, group, snapshot.Through, group.Detail);

            empty.Visible = rows.Count == 0;
            empty.Text = endpoint == null ? "No playback device available." : "Play audio in an application to see it here.";
            status.Text = snapshot.Message ?? (rows.Count + (rows.Count == 1 ? " application" : " applications") +
                " · Windows mixer levels · follows default device");
            status.ForeColor = snapshot.Message == null ? skin.Muted : Skin.Warning;
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing && !disposed)
            {
                disposed = true;
                refresh.Stop(); refresh.Dispose();
                if (engine != null) { engine.Dispose(); engine = null; }
            }
            base.Dispose(disposing);
        }
    }

    internal sealed class MixerRow : UserControl
    {
        private readonly Label title = new Label();
        private readonly Label detail = new Label();
        private readonly Label amount = new Label();
        private readonly TrackBar slider = new TrackBar();
        private readonly Button mute = new Button();
        private readonly Skin skin;
        private readonly Func<string, MixerGroup, int?, bool?, long> send;
        private MixerGroup current;
        private string endpoint;
        private long pendingVolume, pendingMute;
        private bool desiredMute;

        internal MixerRow(Skin skin, Func<string, MixerGroup, int?, bool?, long> send)
        {
            this.skin = skin; this.send = send;
            Height = 78; BackColor = skin.Panel; ForeColor = skin.Text;
            var layout = new TableLayoutPanel
            {
                Dock = DockStyle.Fill, RowCount = 2, ColumnCount = 3,
                Margin = Padding.Empty, Padding = new Padding(11, 5, 11, 4)
            };
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 25));
            layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            layout.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 90));
            layout.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 93));
            Controls.Add(layout);

            title.Dock = DockStyle.Fill; title.AutoEllipsis = true; title.TextAlign = ContentAlignment.MiddleLeft;
            title.Font = new Font("Segoe UI Semibold", 11F); title.Margin = Padding.Empty; title.ForeColor = skin.Text;
            layout.Controls.Add(title, 0, 0);
            detail.Dock = DockStyle.Fill; detail.TextAlign = ContentAlignment.MiddleRight; detail.AutoEllipsis = true;
            detail.ForeColor = skin.Muted; detail.Font = new Font("Segoe UI", 9F); detail.Margin = Padding.Empty;
            layout.Controls.Add(detail, 1, 0); layout.SetColumnSpan(detail, 2);

            slider.Dock = DockStyle.Fill; slider.AutoSize = false; slider.TickStyle = TickStyle.None;
            slider.Minimum = 0; slider.Maximum = 100; slider.SmallChange = 1; slider.LargeChange = 5;
            slider.BackColor = skin.Panel; slider.Margin = new Padding(0, 2, 0, 0);
            slider.Scroll += delegate
            {
                if (current == null || endpoint == null) return;
                long sequence = send(endpoint, current, slider.Value, null);
                if (sequence > 0) { pendingVolume = sequence; amount.Text = slider.Value + "%"; }
            };
            layout.Controls.Add(slider, 0, 1);
            amount.Dock = DockStyle.Fill; amount.TextAlign = ContentAlignment.MiddleCenter;
            amount.ForeColor = skin.Accent; amount.Margin = Padding.Empty;
            layout.Controls.Add(amount, 1, 1);

            mute.Dock = DockStyle.Fill; mute.FlatStyle = FlatStyle.Flat; mute.Margin = new Padding(3, 2, 0, 1);
            UiStyle.ApplyButton(mute, skin, false);
            mute.Click += delegate
            {
                if (current == null || endpoint == null) return;
                bool target = !(pendingMute != 0 ? desiredMute : current.AllMuted);
                long sequence = send(endpoint, current, null, target);
                if (sequence > 0) { desiredMute = target; pendingMute = sequence; ShowMute(target, target); }
            };
            layout.Controls.Add(mute, 2, 1);
        }

        internal void Clear(string name, string description)
        {
            current = null; endpoint = null; pendingMute = pendingVolume = 0;
            title.Text = name; detail.Text = description; amount.Text = "—";
            slider.Enabled = mute.Enabled = false; slider.Value = 0; ShowMute(false, false);
        }

        internal void Apply(string endpointId, MixerGroup group, long through, string description)
        {
            current = group; endpoint = endpointId;
            if (pendingVolume <= through) pendingVolume = 0;
            if (pendingMute <= through) pendingMute = 0;
            title.Text = group.Name;
            detail.Text = description;
            slider.AccessibleName = group.Name + " volume";
            mute.AccessibleName = group.Name + " mute";
            slider.Enabled = mute.Enabled = true;
            if (pendingVolume == 0 && !slider.Capture)
            {
                // Programmatic Value updates don't fire Scroll, hence don't write to Windows.
                if (slider.Value != group.Volume) slider.Value = group.Volume;
                amount.Text = group.VolumeText;
            }
            if (pendingMute == 0) ShowMute(group.AllMuted, group.AnyMuted);
        }

        private void ShowMute(bool all, bool any)
        {
            mute.Text = all ? "Unmute" : any ? "Mute all" : "Mute";
            UiStyle.ApplyButton(mute, skin, all);
        }
    }
}
