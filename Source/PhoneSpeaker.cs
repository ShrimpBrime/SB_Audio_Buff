using System;
using System.Drawing;
using System.Diagnostics;
using System.Threading;
using System.Collections.Generic;
using System.Linq;
using System.Windows.Forms;

namespace SBAB
{
    internal sealed partial class MainForm
    {
        private PhoneSpeakerDialog phoneSpeaker;
        private Button phoneButton;

        private bool PhoneServerRunning
        {
            get { return phoneSpeaker != null && !phoneSpeaker.IsDisposed && phoneSpeaker.ServerRunning; }
        }

        private void UpdatePhoneServerUi()
        {
            if (phoneButton != null)
                phoneButton.Text = PhoneServerRunning ? "Phone speaker · on" : "Phone speaker";
            UpdateTrayTooltip();
        }

        private void StopPhoneSharing()
        {
            if (phoneSpeaker != null && !phoneSpeaker.IsDisposed) phoneSpeaker.StopSharing();
        }

        // Invoked only on the main UI thread, independent of which endpoint the phone captures.
        private PhoneTuning PhoneTuningSnapshot()
        {
            // Follow the committed EQ state, not a slider edit which failed to save.
            // During a temporary local audio check, keep the user's normal tuning.
            return PhoneTuning.FromEq(config == null ? null : config.Settings);
        }

        private void OpenPhoneSpeaker() { OpenPhoneSpeaker(null); }

        private void StartPhoneAutomatically()
        {
            var saved = PhoneSharingPreference.Load();
            if (saved != null) OpenPhoneSpeaker(saved);
        }

        private void OpenPhoneSpeaker(PhoneSharingPreference automatic)
        {
            if (phoneSpeaker != null && !phoneSpeaker.IsDisposed)
            {
                if (automatic == null) phoneSpeaker.ShowForOwner(this);
                return;
            }
            PhoneSpeakerDialog window = null;
            try
            {
                string defaultId = AudioEndpoints.DefaultPlaybackId();
                window = new PhoneSpeakerDialog(skin, defaultId, PhoneTuningSnapshot, ReadPhoneRemoteTuning, ApplyPhoneRemoteTuning) { Icon = Icon };
                phoneSpeaker = window;
                window.ServerStateChanged += delegate { UpdatePhoneServerUi(); };
                window.FormClosed += delegate
                {
                    if (phoneSpeaker == window) phoneSpeaker = null;
                    UpdatePhoneServerUi();
                };
                if (automatic == null) window.ShowForOwner(this);
                else if (!window.TryStartAutomatically(this, automatic))
                {
                    window.Dispose();
                    phoneSpeaker = null;
                    status.Text = "Phone auto-start skipped · saved output or trusted network unavailable.";
                    UpdatePhoneServerUi();
                }
            }
            catch (Exception error)
            {
                if (window != null) window.Dispose();
                phoneSpeaker = null;
                UpdatePhoneServerUi();
                if (automatic == null) MessageBox.Show(this, error.Message, "Phone speaker", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                else status.Text = "Phone auto-start skipped: " + error.Message;
            }
        }
    }

    internal sealed partial class PhoneSpeakerDialog : Form
    {
        private PhoneDeviceManager deviceManager;
        private readonly CheckBox autoStart = new CheckBox();
        private readonly bool settingsEnabled;
        private PhoneSharingPreference savedAutoStart, autoGuard;
        private bool changingAutoStart, autoCheckPending;
        private long nextAutoCheck, autoCheckDeadline;
        private readonly ComboBox outputs = new ComboBox();
        private readonly ComboBox networks = new ComboBox();
        private readonly TextBox url = new TextBox();
        private readonly Button start = new ReadableButton();
        private readonly Button stop = new ReadableButton();
        private readonly Button copy = new ReadableButton();
        private readonly Label status = new Label();
        private readonly CheckBox directEq = new CheckBox();
        private readonly Label dspStatus = new Label();
        private readonly Func<PhoneTuning> tuningSource;
        private readonly PictureBox qrImage = new PictureBox();
        private readonly Label qrHint = new Label();
        private readonly ComboBox sleepChoice = new ComboBox();
        private readonly Label sleepReadout = new Label();
        private static readonly int[] SleepMinutes = { 0, 1, 15, 30, 60, 120 };
        private Endpoint[] lastOutputs = new Endpoint[0];
        private bool closing, backgrounded, refreshingOutputs, outputRefreshPending;
        private readonly System.Windows.Forms.Timer timer = new System.Windows.Forms.Timer { Interval = 400 };
        private PhoneAudioServer server;

        internal event EventHandler ServerStateChanged;

        internal bool ServerRunning
        {
            get { return server != null && !server.IsStopped; }
        }

        internal void ShowForOwner(Form owner)
        {
            if (WindowState == FormWindowState.Minimized) WindowState = FormWindowState.Normal;
            if (!Visible) Show(owner);
            backgrounded = false;
            Activate();
        }

        internal void StopSharing()
        {
            if (closing || IsDisposed || server == null) return;
            StopServer();
        }

        private void NotifyServerStateChanged()
        {
            if (ServerStateChanged != null) ServerStateChanged(this, EventArgs.Empty);
        }

        // A user closing only this tool window hides an active listener.
        // Owner/app/OS shutdown and actual disposal must still release it.
        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            base.OnFormClosing(e);
            if (!closing && e.CloseReason == CloseReason.UserClosing && ServerRunning)
            {
                e.Cancel = true;
                backgrounded = true;
                CloseDeviceManager();
                Hide();
            }
        }

        internal PhoneLatencyReport LatestLatency
        {
            get { return server == null ? null : server.LatestLatency; }
        }

        internal PhoneDiagnosticsTap ActiveDiagnostics
        {
            get { return server == null ? null : server.ActiveDiagnostics; }
        }

        internal PhoneSpectrumTap ActiveSpectrum
        {
            get { return server == null ? null : server.ActiveSpectrum; }
        }

        internal PhoneSpeakerDialog(Skin skin, string defaultId, Func<PhoneTuning> tuningSource,
            Action<PhoneRemoteState> readRemote, Func<PhoneRemoteCommand, PhoneRemoteReply> applyRemote)
            : this(skin, defaultId, tuningSource, AudioEndpoints.List(), PhoneNetwork.List(), readRemote, applyRemote, true)
        {
        }

        // Supply inventory explicitly for lifecycle tests without touching Core Audio
        // or exposing a test listener to the LAN. The real server stays unchanged.
        internal PhoneSpeakerDialog(Skin skin, string defaultId, Func<PhoneTuning> tuningSource,
            IEnumerable<Endpoint> initialOutputs, IEnumerable<PhoneNetwork> initialNetworks,
            Action<PhoneRemoteState> readRemote = null, Func<PhoneRemoteCommand, PhoneRemoteReply> applyRemote = null, bool settingsEnabled = false)
        {
            this.tuningSource = tuningSource;
            this.settingsEnabled = settingsEnabled;
            savedAutoStart = settingsEnabled ? PhoneSharingPreference.Load() : null;
            this.readRemote = readRemote;
            this.applyRemote = applyRemote;
            Text = "SB Audio Buff | Phone speaker";
            StartPosition = FormStartPosition.CenterParent;
            Font = new Font("Segoe UI", 10F);
            AutoScaleMode = AutoScaleMode.Font;
            ClientSize = new Size(860, 650);
            MinimumSize = SizeFromClientSize(new Size(790, 625));
            BackColor = skin.Window;
            ForeColor = skin.Text;
            Padding = new Padding(16, 12, 16, 10);
            SuspendLayout();

            // Reserve a real top strip before fill-docking the connection cards.
            // A nested table's implicit AutoSize row previously retained its larger
            // preferred height and painted the caption/button under the body.
            var header = new Panel { Name = "PhoneHeader", Dock = DockStyle.Top, Height = 64,
                Padding = new Padding(0, 3, 0, 12), Margin = Padding.Empty };
            header.SuspendLayout();
            var title = new Label { Text = "Phone speaker", Dock = DockStyle.Fill,
                Margin = Padding.Empty, TextAlign = ContentAlignment.MiddleLeft,
                ForeColor = skin.Accent, Font = new Font("Segoe UI Semibold", 22F) };
            var manage = new ReadableButton { Text = "Connected devices", AutoSize = false,
                Dock = DockStyle.Right, Width = 192, Margin = Padding.Empty };
            UiStyle.ApplyButton(manage, skin, false);
            manage.Click += delegate { OpenDeviceManager(skin); };
            // Reverse z-order reserves the right-hand button before laying out the title.
            header.Controls.Add(title);
            header.Controls.Add(manage);

            var body = new TableLayoutPanel { Name = "PhoneBody", Dock = DockStyle.Fill, ColumnCount = 2,
                RowCount = 1, Margin = Padding.Empty, AutoSize = false };
            body.SuspendLayout();
            body.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            body.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 264));
            body.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            var layout = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 11,
                BackColor = skin.Panel, Padding = new Padding(12, 10, 12, 10), Margin = new Padding(0, 0, 8, 0) };
            layout.SuspendLayout();
            foreach (int h in new[] { 27, 23, 36, 23, 36, 32, 48, 37, 37, 37 })
                layout.RowStyles.Add(new RowStyle(SizeType.Absolute, h));
            layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            body.Controls.Add(layout, 0, 0);

            var qrPanel = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 6,
                BackColor = skin.Panel, Padding = new Padding(10), Margin = Padding.Empty };
            qrPanel.SuspendLayout();
            qrPanel.RowStyles.Add(new RowStyle(SizeType.Absolute, 34));
            qrPanel.RowStyles.Add(new RowStyle(SizeType.Absolute, 220));
            qrPanel.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            qrPanel.RowStyles.Add(new RowStyle(SizeType.Absolute, 35));
            qrPanel.RowStyles.Add(new RowStyle(SizeType.Absolute, 45));
            qrPanel.RowStyles.Add(new RowStyle(SizeType.Absolute, 30));
            qrPanel.Controls.Add(new Label { Text = "Scan to connect", Dock = DockStyle.Fill,
                TextAlign = ContentAlignment.MiddleCenter, ForeColor = skin.Text, Margin = Padding.Empty,
                Font = new Font("Segoe UI Semibold", 13F) }, 0, 0);
            qrImage.Dock = DockStyle.Fill;
            qrImage.SizeMode = PictureBoxSizeMode.CenterImage;
            qrImage.Margin = Padding.Empty;
            qrImage.AccessibleName = "Phone connection QR code";
            qrPanel.Controls.Add(qrImage, 0, 1);
            qrHint.Dock = DockStyle.Fill;
            qrHint.TextAlign = ContentAlignment.TopCenter;
            qrHint.Padding = new Padding(0, 8, 0, 0);
            qrHint.ForeColor = skin.Muted;
            qrHint.Text = "Start the server to generate a new QR code.";
            qrPanel.Controls.Add(qrHint, 0, 2);
            AddRemoteOptions(qrPanel, skin);
            autoStart.Text = "Start saved server with SBAB";
            autoStart.Dock = DockStyle.Fill; autoStart.Margin = Padding.Empty;
            autoStart.Font = new Font("Segoe UI", 9F);
            autoStart.AccessibleDescription = "Opt-in. Only the saved output and verified Private network profile. Remote control stays off.";
            autoStart.Enabled = settingsEnabled; autoStart.Checked = savedAutoStart != null;
            autoStart.CheckedChanged += delegate { ConfigureAutoStart(); };
            qrPanel.Controls.Add(autoStart, 0, 5);
            body.Controls.Add(qrPanel, 1, 0);

            layout.Controls.Add(new Label { Text = "Connection", Dock = DockStyle.Fill, Margin = Padding.Empty,
                TextAlign = ContentAlignment.MiddleLeft, ForeColor = skin.Text, Font = new Font("Segoe UI Semibold", 13F) }, 0, 0);
            layout.Controls.Add(new Label { Text = "Capture Windows playback from", Dock = DockStyle.Fill, Margin = Padding.Empty,
                TextAlign = ContentAlignment.MiddleLeft, ForeColor = skin.Muted }, 0, 1);
            SetupCombo(outputs, skin);
            lastOutputs = initialOutputs.ToArray();
            foreach (var endpoint in lastOutputs) outputs.Items.Add(endpoint);
            var selected = outputs.Items.Cast<Endpoint>().FirstOrDefault(e => e.EndpointId == defaultId);
            if (selected != null) outputs.SelectedItem = selected;
            else if (outputs.Items.Count > 0) outputs.SelectedIndex = 0;
            layout.Controls.Add(outputs, 0, 2);
            layout.Controls.Add(new Label { Text = "Local network adapter", Dock = DockStyle.Fill, Margin = Padding.Empty,
                TextAlign = ContentAlignment.MiddleLeft, ForeColor = skin.Muted }, 0, 3);
            SetupCombo(networks, skin);
            foreach (var network in initialNetworks) networks.Items.Add(network);
            if (networks.Items.Count > 0) networks.SelectedIndex = 0;
            layout.Controls.Add(networks, 0, 4);
            directEq.Text = "Apply main audio tuning to phone stream";
            directEq.Checked = true;
            directEq.Dock = DockStyle.Fill;
            directEq.Margin = Padding.Empty;
            directEq.CheckedChanged += delegate { RefreshTuning(); };
            layout.Controls.Add(directEq, 0, 5);
            dspStatus.Dock = DockStyle.Fill;
            dspStatus.ForeColor = skin.Muted;
            dspStatus.Margin = Padding.Empty;
            layout.Controls.Add(dspStatus, 0, 6);

            var sleepRow = new FlowLayoutPanel { Dock = DockStyle.Fill, Margin = Padding.Empty, WrapContents = false };
            sleepRow.Controls.Add(new Label { Text = "Sleep timer", Width = 86, Height = 30, Margin = Padding.Empty,
                ForeColor = skin.Muted, TextAlign = ContentAlignment.MiddleLeft });
            SetupCombo(sleepChoice, skin);
            sleepChoice.Dock = DockStyle.None;
            sleepChoice.Width = 122;
            sleepChoice.AccessibleName = "Phone speaker sleep timer";
            sleepChoice.Items.AddRange(new object[] { "Off", "1 minute", "15 minutes", "30 minutes", "60 minutes", "120 minutes" });
            sleepChoice.SelectedIndex = 0;
            sleepRow.Controls.Add(sleepChoice);
            sleepReadout.Text = "Off";
            sleepReadout.Width = 175;
            sleepReadout.Height = 30;
            sleepReadout.Margin = new Padding(6, 0, 0, 0);
            sleepReadout.ForeColor = skin.Muted;
            sleepReadout.TextAlign = ContentAlignment.MiddleLeft;
            sleepRow.Controls.Add(sleepReadout);
            sleepChoice.SelectedIndexChanged += delegate { ApplySleepSetting(); };
            layout.Controls.Add(sleepRow, 0, 7);

            var actions = new FlowLayoutPanel { Dock = DockStyle.Fill, Margin = Padding.Empty, WrapContents = false };
            ButtonStyle(start, "Start server", skin, true);
            ButtonStyle(stop, "Stop server", skin);
            stop.Enabled = false;
            start.Enabled = CanStartServer();
            start.Click += delegate { StartServer(); };
            stop.Click += delegate { StopServer(); };
            actions.Controls.Add(start);
            actions.Controls.Add(stop);
            layout.Controls.Add(actions, 0, 8);
            var address = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 1, Margin = Padding.Empty };
            address.SuspendLayout();
            address.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            address.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            address.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 85));
            url.ReadOnly = true; url.Dock = DockStyle.Top; url.BackColor = skin.Plot; url.ForeColor = skin.Accent;
            url.Font = new Font("Consolas", 11F);
            url.Margin = new Padding(0, 5, 6, 0);
            url.AccessibleName = "Phone connection address";
            ButtonStyle(copy, "Copy", skin);
            copy.Dock = DockStyle.Fill;
            copy.AutoSize = false;
            copy.Margin = new Padding(0, 0, 0, 4);
            copy.Enabled = false;
            copy.Click += delegate
            {
                if (server == null || server.IsStopped) return;
                try { Clipboard.SetText(server.Url); }
                catch (System.Runtime.InteropServices.ExternalException)
                { status.Text = "Clipboard busy; try Copy again or scan the QR code."; }
            };
            address.Controls.Add(url, 0, 0);
            address.Controls.Add(copy, 1, 0);
            layout.Controls.Add(address, 0, 9);
            status.Dock = DockStyle.Fill; status.ForeColor = skin.Accent;
            status.Padding = new Padding(0, 7, 0, 0);
            status.Margin = Padding.Empty;
            status.Text = start.Enabled ? "Server off · no audio shared" : "No active audio output or private IPv4 network. Reopen after connecting one.";
            layout.Controls.Add(status, 0, 10);
            var footer = new Label { Name = "PhoneFooter", Dock = DockStyle.Bottom, Height = 34,
                ForeColor = skin.Muted, TextAlign = ContentAlignment.MiddleLeft, Margin = Padding.Empty,
                Font = new Font("Segoe UI", 9F),
                Text = "Trusted LAN only · HTTP is unencrypted · X hides while the server runs. Stop server to disconnect." };

            // Reserve header/footer first in WinForms' reverse docking order.
            // Attach the completed controls before the first real layout pass.
            Controls.Add(body);
            Controls.Add(footer);
            Controls.Add(header);
            ResumeLayout(true);
            header.ResumeLayout(true);
            body.ResumeLayout(true);
            layout.ResumeLayout(true);
            qrPanel.ResumeLayout(true);
            address.ResumeLayout(true);
            outputs.SelectedIndexChanged += delegate
            {
                if (!refreshingOutputs && server == null)
                {
                    start.Enabled = CanStartServer();
                    status.Text = IdleStatus();
                }
            };
            timer.Tick += delegate
            {
                if (server != null && server.IsStopped)
                {
                    StopServer(server.StopReason);
                    return;
                }
                RefreshTuning();
                UpdateSleepReadout();
                ProcessRemoteRequests();
                CheckAutomaticNetwork();
                if (closing) return;
                if (deviceManager != null && !deviceManager.IsDisposed) deviceManager.RefreshRows();
                if (server != null) status.Text = server.State + "\n" +
                    (server.Bytes / 1024) + " KiB total · " + server.Drops + " dropped blocks\n" +
                    "Worst sender queue: " + (server.QueueDepth * 20) + " ms · peak " + (server.QueuePeak * 20) +
                    " ms · " + server.WriteStalls + " slow writes";
            };
            RefreshTuning();
            Shown += delegate { UiStyle.FitToWorkingArea(this); };
            FormClosed += delegate { ReleaseResources(); };
        }

        private PhoneTuning RefreshTuning()
        {
            PhoneTuning tuning = directEq.Checked ? tuningSource() : PhoneTuning.Raw;
            if (server != null) server.SetTuning(tuning);
            double reduction = server == null ? 0 : server.ReadLimiterReductionDb();
            remoteReduction = tuning.Active && tuning.Limiter && server != null && server.Remote.Enabled && server.HasReceiver
                ? Math.Max(remoteReduction, reduction) : 0;
            if (!directEq.Checked) dspStatus.Text = "Raw capture · no additional processing";
            else if (!tuning.Active) dspStatus.Text = "Main EQ bypassed or disconnected · raw capture";
            else
            {
                string effect = tuning.Space == SpaceMode.Off ? "Effect off" :
                    SpaceEffects.Name(tuning.Space) + " " + tuning.SpaceAmount + "%";
                string limit = !tuning.Limiter ? "Limiter off" :
                    server != null && server.HasReceiver ? "Limiter −1 dBFS · " + reduction.ToString("0.0") + " dB reduction" :
                    "Limiter −1 dBFS · ready";
                dspStatus.Text = (server == null ? "Direct stream DSP ready" :
                    "Direct stream DSP active · turn off if processed twice") + "\n" + effect + " · " + limit;
            }
            return tuning;
        }

        private static void SetupCombo(ComboBox box, Skin skin)
        {
            box.Dock = DockStyle.Top; box.DropDownStyle = ComboBoxStyle.DropDownList;
            box.BackColor = skin.Plot; box.ForeColor = skin.Text; box.FlatStyle = FlatStyle.Flat;
            box.Margin = new Padding(0, 3, 0, 3);
        }

        private static void ButtonStyle(Button button, string text, Skin skin, bool primary = false)
        {
            button.Text = text;
            button.AutoSize = false;
            button.Size = new Size(116, 32);
            button.MinimumSize = new Size(80, 30);
            button.Margin = new Padding(0, 2, 8, 2);
            button.EnabledChanged += delegate { UiStyle.ApplyButton(button, skin, primary); };
            UiStyle.ApplyButton(button, skin, primary);
        }

        private void OpenDeviceManager(Skin skin)
        {
            if (deviceManager != null && !deviceManager.IsDisposed) { deviceManager.Activate(); return; }
            var window = new PhoneDeviceManager(skin,
                () => server == null ? new PhoneReceiverSession[0] : server.ReceiverSnapshot(),
                id => server != null && server.DisconnectReceiver(id)) { Icon = Icon };
            deviceManager = window;
            window.FormClosed += delegate { if (deviceManager == window) deviceManager = null; };
            window.Show(this);
        }

        private void CloseDeviceManager()
        {
            if (deviceManager == null) return;
            var window = deviceManager; deviceManager = null; window.Close(); window.Dispose();
        }

        private void ConfigureAutoStart()
        {
            if (changingAutoStart || !settingsEnabled) return;
            try
            {
                if (autoStart.Checked)
                {
                    var output = outputs.SelectedItem as Endpoint;
                    var network = networks.SelectedItem as PhoneNetwork;
                    Guid profile = PhoneNetworkTrust.PrivateProfile(network);
                    if (output == null || !output.Available || profile == Guid.Empty)
                        throw new InvalidOperationException("Select an active output and a verified Windows Private network first.");
                    if (MessageBox.Show(this, "Automatically start the phone server when SB Audio Buff opens on this saved Private network?\n\nAudio is shared only when a receiver joins using the new QR link. Remote control stays off. HTTP is not encrypted.",
                        "Phone auto-start", MessageBoxButtons.YesNo, MessageBoxIcon.Question, MessageBoxDefaultButton.Button2) != DialogResult.Yes)
                        return;
                    var candidate = new PhoneSharingPreference(output.EndpointId, network, profile);
                    PhoneSharingPreference.Save(candidate); savedAutoStart = candidate;
                }
                else { PhoneSharingPreference.Save(null); savedAutoStart = null; }
                status.Text = savedAutoStart == null ? "Phone auto-start disabled." : "Phone auto-start saved for this output and network.";
            }
            catch (Exception error) { MessageBox.Show(this, error.Message, "Phone auto-start", MessageBoxButtons.OK, MessageBoxIcon.Warning); }
            finally
            {
                changingAutoStart = true; autoStart.Checked = savedAutoStart != null; changingAutoStart = false;
            }
        }

        internal bool TryStartAutomatically(Form owner, PhoneSharingPreference saved)
        {
            if (!settingsEnabled || saved == null) return false;
            var output = lastOutputs.FirstOrDefault(e => e.Available && OutputRecall.SameEndpoint(e.EndpointId, saved.EndpointId));
            var network = networks.Items.Cast<PhoneNetwork>().FirstOrDefault(saved.Matches);
            if (output == null || network == null || !saved.Trusted(network, PhoneNetworkTrust.PrivateProfile(network))) return false;
            outputs.SelectedItem = output; networks.SelectedItem = network;
            Owner = owner;
            if (!IsHandleCreated) CreateHandle();
            backgrounded = true;
            StartServer();
            if (!ServerRunning) return false;
            autoGuard = saved;
            nextAutoCheck = Stopwatch.GetTimestamp() + Stopwatch.Frequency * 10;
            return true;
        }

        private void CheckAutomaticNetwork()
        {
            var guard = autoGuard; var current = server;
            if (guard == null || current == null) return;
            long now = Stopwatch.GetTimestamp();
            if (autoCheckPending)
            {
                if (now >= autoCheckDeadline) StopServer("Auto-start stopped · network verification timed out.");
                return;
            }
            if (now < nextAutoCheck) return;
            autoCheckPending = true; autoCheckDeadline = now + Stopwatch.Frequency * 5;
            ThreadPool.QueueUserWorkItem(delegate
            {
                bool trusted = guard.StillTrusted();
                try
                {
                    BeginInvoke(new Action(delegate
                    {
                        if (closing || server != current || autoGuard != guard) return;
                        autoCheckPending = false;
                        nextAutoCheck = Stopwatch.GetTimestamp() + Stopwatch.Frequency * 10;
                        if (!trusted) StopServer("Auto-start stopped · saved Private network changed.");
                    }));
                }
                catch (InvalidOperationException) { }
            });
        }

        private void StartServer()
        {
            if (server != null) return;
            try
            {
                var output = outputs.SelectedItem as Endpoint;
                var network = networks.SelectedItem as PhoneNetwork;
                if (output == null || !output.Available || network == null) return;
                server = new PhoneAudioServer(network, output.EndpointId, RefreshTuning(), settingsEnabled ? PhoneAudioServer.PreferredPort : 0);
                url.Text = server.Url;
                url.SelectionStart = 0; url.SelectionLength = 0;
                url.ScrollToCaret();
                outputs.Enabled = networks.Enabled = start.Enabled = false;
                stop.Enabled = copy.Enabled = true;
                remoteAllowed.Enabled = readRemote != null && applyRemote != null;
                status.Text = server.State;
                RefreshTuning();
                ApplySleepSetting();
                timer.Start();
                try
                {
                    SetQr(PhoneQr.Create(server.Url));
                    qrHint.Text = "Scan the same QR on up to 6 devices.\nTap Start listening on each.";
                }
                catch (Exception)
                {
                    SetQr(null);
                    qrHint.Text = "QR unavailable. Copy the connection address instead.";
                }
                NotifyServerStateChanged();
            }
            catch (Exception error)
            {
                if (server != null) StopServer("Could not start: " + error.Message);
                else status.Text = "Could not start: " + error.Message;
            }
        }

        private void SetQr(Image image)
        {
            Image old = qrImage.Image;
            qrImage.Image = image;
            if (old != null) old.Dispose();
        }

        private void StopServer(string reason = null)
        {
            timer.Stop();
            autoGuard = null; autoCheckPending = false;
            if (server != null) { server.Dispose(); server = null; }
            if (deviceManager != null && !deviceManager.IsDisposed) deviceManager.RefreshRows();
            ResetRemoteOptions();
            url.Clear();
            SetQr(null);
            qrHint.Text = "Start the server to generate a new QR code.";
            outputs.Enabled = networks.Enabled = true;
            if (!closing) RefreshOutputs(lastOutputs);
            start.Enabled = CanStartServer();
            stop.Enabled = copy.Enabled = false;
            status.Text = reason ?? IdleStatus();
            UpdateSleepReadout();
            dspStatus.Text = directEq.Checked ? "Main tuning will be applied when the server starts" : "Raw capture · no additional processing";
            NotifyServerStateChanged();
            // No idle hidden card: release it after a background stop or expiry.
            // A subsequent open refreshes the available network adapters.
            if (backgrounded && !Visible && !closing) Close();
        }

        private bool CanStartServer()
        {
            var endpoint = outputs.SelectedItem as Endpoint;
            return endpoint != null && endpoint.Available && networks.Items.Count > 0;
        }

        private string IdleStatus()
        {
            var endpoint = outputs.SelectedItem as Endpoint;
            if (endpoint != null && !endpoint.Available) return "Selected output disconnected. Reconnect it or choose another output.";
            return CanStartServer() ? "Server off · no audio shared" : "No active audio output or private IPv4 network.";
        }

        internal bool NeedsOutputRefresh
        {
            get
            {
                var endpoint = outputs.SelectedItem as Endpoint;
                return outputRefreshPending || (server != null ? !server.CaptureAvailable : endpoint == null || !endpoint.Available);
            }
        }

        internal void RefreshOutputs(IEnumerable<Endpoint> found)
        {
            if (closing || IsDisposed) return;
            lastOutputs = found.Where(e => e.Available).ToArray();
            var previous = outputs.SelectedItem as Endpoint;
            if (server != null)
            {
                // Never switch the server to a different capture device. The URL
                // stays valid while disconnected; the user can reconnect safely.
                server.SetEndpointAvailable(previous != null &&
                    lastOutputs.Any(e => OutputRecall.SameEndpoint(e.EndpointId, previous.EndpointId)));
                return;
            }
            if (outputs.DroppedDown) { outputRefreshPending = true; return; }
            outputRefreshPending = false;
            var selected = DeviceRecovery.Preserve(previous, Guid.Empty, lastOutputs);
            refreshingOutputs = true;
            outputs.BeginUpdate();
            try
            {
                outputs.Items.Clear();
                outputs.Items.AddRange(lastOutputs);
                if (selected != null && !selected.Available) outputs.Items.Add(selected);
                outputs.SelectedItem = selected ?? lastOutputs.FirstOrDefault();
            }
            finally { outputs.EndUpdate(); refreshingOutputs = false; }
            start.Enabled = CanStartServer();
            status.Text = previous != null && !previous.Available && selected != null && selected.Available
                ? "Output reconnected · ready to start server." : IdleStatus();
        }

        private void ReleaseResources()
        {
            if (closing) return;
            closing = true;
            timer.Stop();
            timer.Dispose();
            autoGuard = null; autoCheckPending = false;
            CloseDeviceManager();
            if (server != null) { server.Dispose(); server = null; }
            ReleaseRemoteMaster();
            SetQr(null);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing) ReleaseResources();
            base.Dispose(disposing);
        }

        private void ApplySleepSetting()
        {
            int index = Math.Max(0, sleepChoice.SelectedIndex);
            if (server != null) server.SetSleepMinutes(SleepMinutes[index]);
            UpdateSleepReadout();
        }

        private void UpdateSleepReadout()
        {
            if (sleepChoice.SelectedIndex <= 0) sleepReadout.Text = "Off";
            else if (server == null) sleepReadout.Text = "Starts with server";
            else sleepReadout.Text = "Remaining " + TimeSpan.FromSeconds(server.SleepRemainingSeconds).ToString(@"hh\:mm\:ss");
        }
    }
}
