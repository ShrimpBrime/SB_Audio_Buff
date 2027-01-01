using System;
using System.Drawing;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading;
using System.Windows.Forms;

namespace SBAB
{
    internal sealed partial class MainForm
    {
        private AudioDiagnosticsWindow diagnosticsWindow;

        private void OpenAudioDiagnostics()
        {
            if (diagnosticsWindow != null && !diagnosticsWindow.IsDisposed)
            {
                if (diagnosticsWindow.WindowState == FormWindowState.Minimized)
                    diagnosticsWindow.WindowState = FormWindowState.Normal;
                diagnosticsWindow.Activate();
                return;
            }
            AudioDiagnosticsWindow window = null;
            try
            {
                var target = devices.SelectedItem as Endpoint;
                string preferred = target == null || !target.Available ? AudioEndpoints.DefaultPlaybackId() : target.EndpointId;
                window = new AudioDiagnosticsWindow(skin, preferred, () =>
                    phoneSpeaker == null || phoneSpeaker.IsDisposed ? null : phoneSpeaker.LatestLatency, () =>
                    phoneSpeaker == null || phoneSpeaker.IsDisposed ? null : phoneSpeaker.ActiveDiagnostics) { Icon = Icon };
                diagnosticsWindow = window;
                window.FormClosed += delegate { if (diagnosticsWindow == window) diagnosticsWindow = null; };
                window.Show(this);
            }
            catch (Exception error)
            {
                if (window != null) window.Dispose();
                diagnosticsWindow = null;
                MessageBox.Show(this, error.Message, "Audio diagnostics", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
        }
    }

    internal sealed class AudioDiagnosticsWindow : Form
    {
        private readonly Skin skin;
        private readonly Func<PhoneLatencyReport> phoneReport;
        private readonly Func<PhoneDiagnosticsTap> phoneTap;
        private readonly ComboBox levelSource = new ComboBox();
        private readonly NumericUpDown frequency = new NumericUpDown();
        private readonly Label peakReadout = new Label();
        private readonly Label clipReadout = new Label();
        private readonly SignalPeakBar peakBar;
        private readonly Button startLevels, stopLevels, resetLevels;
        private static readonly NativeWorkerSlot JobSlot = new NativeWorkerSlot();
        private bool resourcesReleased;
        private readonly System.Windows.Forms.Timer levelTimer = new System.Windows.Forms.Timer { Interval = 200 };
        private SignalLevelMeter activeMeter;
        private LocalLevelCapture localCapture;
        private PhoneDiagnosticsTap activePhone;
        private readonly ComboBox outputs = new ComboBox();
        private readonly Label deviceResult = new Label();
        private readonly Label phoneResult = new Label();
        private readonly Label status = new Label();
        private readonly Button readDevice, refresh, left, right, both, stop, exportReport;
        private DateTimeOffset? deviceReadAt;
        private bool deviceReadSucceeded;
        private bool levelObserved, refreshingOutputs, outputRefreshPending;
        private string levelSourceName;
        private SignalLevelSnapshot lastLevelSnapshot;
        private Thread worker;
        private volatile bool cancel;
        private bool playingTone;

        internal AudioDiagnosticsWindow(Skin skin, string preferred, Func<PhoneLatencyReport> phoneReport,
            Func<PhoneDiagnosticsTap> phoneTap)
        {
            this.skin = skin;
            this.phoneReport = phoneReport;
            this.phoneTap = phoneTap;
            peakBar = new SignalPeakBar(skin);
            Text = "SB Audio Buff | Audio diagnostics";
            Font = new Font("Segoe UI", 10F);
            BackColor = skin.Window;
            ForeColor = skin.Text;
            AutoScaleMode = AutoScaleMode.Font;
            StartPosition = FormStartPosition.CenterParent;
            ShowInTaskbar = false;
            ClientSize = new Size(820, 760);
            MinimumSize = new Size(740, 780);

            var root = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 7,
                Margin = Padding.Empty, Padding = new Padding(16, 12, 16, 10) };
            foreach (int height in new[] { 44, 42, 146, 142, 110 }) root.RowStyles.Add(new RowStyle(SizeType.Absolute, height));
            root.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            root.RowStyles.Add(new RowStyle(SizeType.Absolute, 34));
            Controls.Add(root);
            var heading = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 1, Margin = Padding.Empty };
            heading.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            heading.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 145));
            heading.Controls.Add(new Label { Text = "Audio diagnostics", Dock = DockStyle.Fill, Margin = Padding.Empty,
                TextAlign = ContentAlignment.MiddleLeft, ForeColor = skin.Accent, Font = new Font("Segoe UI Semibold", 22F) }, 0, 0);
            exportReport = MakeButton("Export report", ExportReport);
            exportReport.AutoSize = false;
            exportReport.Dock = DockStyle.Fill;
            exportReport.Margin = new Padding(0, 4, 0, 6);
            heading.Controls.Add(exportReport, 1, 0);
            root.Controls.Add(heading, 0, 0);

            var output = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 3, RowCount = 1, Margin = Padding.Empty };
            output.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 110));
            output.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            output.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 105));
            output.Controls.Add(TextLabel("Windows output", skin.Muted), 0, 0);
            outputs.Dock = DockStyle.Fill;
            outputs.DropDownStyle = ComboBoxStyle.DropDownList;
            outputs.FlatStyle = FlatStyle.Flat;
            outputs.BackColor = skin.Plot;
            outputs.ForeColor = skin.Text;
            outputs.Margin = new Padding(0, 7, 8, 0);
            outputs.AccessibleName = "Diagnostic playback output";
            output.Controls.Add(outputs, 1, 0);
            refresh = MakeButton("Refresh", () => RefreshOutputs(SelectedId()));
            refresh.Dock = DockStyle.Fill;
            refresh.AutoSize = false;
            refresh.Margin = new Padding(0, 3, 0, 7);
            output.Controls.Add(refresh, 2, 0);
            root.Controls.Add(output, 0, 1);

            var windows = Card(3);
            windows.RowStyles.Add(new RowStyle(SizeType.Absolute, 27));
            windows.RowStyles.Add(new RowStyle(SizeType.Absolute, 38));
            windows.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            windows.Controls.Add(Heading("Windows audio · reported latency"), 0, 0);
            readDevice = MakeButton("Read device and latency", ReadDevice, true);
            var deviceActions = Actions(readDevice);
            windows.Controls.Add(deviceActions, 0, 1);
            ConfigureResult(deviceResult, "Choose an output and read its shared-mode audio information.");
            windows.Controls.Add(deviceResult, 0, 2);
            root.Controls.Add(windows, 0, 2);

            var levels = Card(5);
            levels.RowStyles.Add(new RowStyle(SizeType.Absolute, 25));
            levels.RowStyles.Add(new RowStyle(SizeType.Absolute, 36));
            levels.RowStyles.Add(new RowStyle(SizeType.Absolute, 17));
            levels.RowStyles.Add(new RowStyle(SizeType.Absolute, 22));
            levels.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            levels.Controls.Add(Heading("Signal monitor · peak hold & clipping"), 0, 0);
            levelSource.DropDownStyle = ComboBoxStyle.DropDownList;
            levelSource.FlatStyle = FlatStyle.Flat;
            levelSource.Width = 165;
            levelSource.Margin = new Padding(0, 5, 9, 0);
            levelSource.BackColor = skin.Plot;
            levelSource.ForeColor = skin.Text;
            levelSource.AccessibleName = "Signal monitor and test tone source";
            levelSource.Items.AddRange(new object[] { "Windows output", "Phone stream" });
            levelSource.SelectedIndex = 0;
            startLevels = MakeButton("Start monitor", StartLevels, true);
            stopLevels = MakeButton("Stop monitor", () => StopLevels(true));
            resetLevels = MakeButton("Reset hold", ResetLevels);
            levels.Controls.Add(Actions(levelSource, startLevels, stopLevels, resetLevels), 0, 1);
            peakBar.Dock = DockStyle.Fill;
            peakBar.Margin = new Padding(0, 1, 0, 2);
            levels.Controls.Add(peakBar, 0, 2);
            ConfigureResult(peakReadout, "Start monitoring to see live sample peaks.");
            peakReadout.AccessibleName = "Peak and held peak readout";
            levels.Controls.Add(peakReadout, 0, 3);
            ConfigureResult(clipReadout, "Full-scale samples / possible clipping: 0");
            clipReadout.AccessibleName = "Full-scale sample count";
            levels.Controls.Add(clipReadout, 0, 4);
            root.Controls.Add(levels, 0, 3);

            var speakers = Card(3);
            speakers.RowStyles.Add(new RowStyle(SizeType.Absolute, 25));
            speakers.RowStyles.Add(new RowStyle(SizeType.Absolute, 35));
            speakers.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            speakers.Controls.Add(Heading("Speaker test · adjustable quiet sine tone"), 0, 0);
            left = MakeButton("Left", () => Play(SpeakerChannel.Left));
            right = MakeButton("Right", () => Play(SpeakerChannel.Right));
            both = MakeButton("Both", () => Play(SpeakerChannel.Both));
            stop = MakeButton("Stop", StopTest);
            frequency.Minimum = SpeakerTone.MinimumFrequency;
            frequency.Maximum = SpeakerTone.MaximumFrequency;
            frequency.Value = SpeakerTone.DefaultFrequency;
            frequency.Increment = 50;
            frequency.ThousandsSeparator = true;
            frequency.Width = 88;
            frequency.Margin = new Padding(0, 5, 10, 0);
            frequency.BackColor = skin.Plot;
            frequency.ForeColor = skin.Text;
            frequency.AccessibleName = "Test tone frequency in Hz";
            var frequencyLabel = new Label { Text = "Frequency (Hz)", ForeColor = skin.Muted,
                Width = 110, Height = 32, Margin = Padding.Empty, TextAlign = ContentAlignment.MiddleLeft };
            speakers.Controls.Add(Actions(frequencyLabel, frequency, left, right, both, stop), 0, 1);
            var hint = TextLabel("Tone follows signal source. Use comfortable volume; center balance and turn mono/effects off for stereo tests.", skin.Muted);
            hint.TextAlign = ContentAlignment.TopLeft;
            speakers.Controls.Add(hint, 0, 2);
            root.Controls.Add(speakers, 0, 4);

            var phone = Card(4);
            phone.RowStyles.Add(new RowStyle(SizeType.Absolute, 26));
            phone.RowStyles.Add(new RowStyle(SizeType.Absolute, 40));
            phone.RowStyles.Add(new RowStyle(SizeType.Absolute, 37));
            phone.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            phone.Controls.Add(Heading("Phone speaker · network & estimated delay"), 0, 0);
            var instructions = TextLabel("Tap Test phone latency on the first connected receiver, then Read phone result here.", skin.Muted);
            instructions.TextAlign = ContentAlignment.TopLeft;
            phone.Controls.Add(instructions, 0, 1);
            phone.Controls.Add(Actions(MakeButton("Read phone result", ReadPhone, true)), 0, 2);
            ConfigureResult(phoneResult, "No fresh phone result. A test is valid for 60 seconds.");
            phone.Controls.Add(phoneResult, 0, 3);
            root.Controls.Add(phone, 0, 5);

            status.Dock = DockStyle.Fill;
            status.Margin = Padding.Empty;
            status.ForeColor = skin.Muted;
            status.AutoEllipsis = true;
            status.TextAlign = ContentAlignment.MiddleLeft;
            status.Text = "Tests and monitoring are on demand. Volume and EQ settings remain unchanged.";
            root.Controls.Add(status, 0, 6);

            outputs.SelectedIndexChanged += delegate
            {
                if (!refreshingOutputs) OutputSelectionChanged();
            };
            levelSource.SelectedIndexChanged += delegate
            {
                ResetLevels();
                UpdateButtons();
            };
            levelTimer.Tick += delegate { UpdateLevels(); };
            FormClosing += delegate { cancel = true; StopLevels(false); };
            FormClosed += delegate { ReleaseResources(); };
            Shown += delegate { UiStyle.FitToWorkingArea(this); };
            RefreshOutputs(preferred);
            ReadPhone();
        }

        private void ReleaseResources()
        {
            if (resourcesReleased) return;
            resourcesReleased = true;
            cancel = true;
            StopLevels(false);
            levelTimer.Dispose();
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing) ReleaseResources();
            base.Dispose(disposing);
        }

        private TableLayoutPanel Card(int rows)
        {
            var result = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = rows,
                Margin = new Padding(0, 0, 0, 8), Padding = new Padding(10, 7, 10, 7), BackColor = skin.Panel };
            result.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            return result;
        }

        private Label TextLabel(string text, Color color)
        {
            return new Label { Text = text, Dock = DockStyle.Fill, Margin = Padding.Empty,
                ForeColor = color, TextAlign = ContentAlignment.MiddleLeft };
        }

        private Label Heading(string text)
        {
            var label = TextLabel(text, skin.Accent);
            label.Font = new Font("Segoe UI Semibold", 12F);
            return label;
        }

        private void ConfigureResult(Label label, string text)
        {
            label.Dock = DockStyle.Fill;
            label.Margin = Padding.Empty;
            label.TextAlign = ContentAlignment.TopLeft;
            label.ForeColor = skin.Text;
            label.Text = text;
            label.UseCompatibleTextRendering = true;
        }

        private Button MakeButton(string caption, Action click, bool primary = false)
        {
            var button = new ReadableButton { Text = caption, AutoSize = true,
                MinimumSize = new Size(80, 30), Margin = new Padding(0, 1, 7, 1) };
            UiStyle.ApplyButton(button, skin, primary);
            button.EnabledChanged += delegate { UiStyle.ApplyButton(button, skin, primary); };
            button.Click += delegate { click(); };
            return button;
        }

        private static FlowLayoutPanel Actions(params Control[] buttons)
        {
            var panel = new FlowLayoutPanel { Dock = DockStyle.Fill, Margin = Padding.Empty, WrapContents = false };
            panel.Controls.AddRange(buttons);
            return panel;
        }

        private string SelectedId()
        {
            var endpoint = outputs.SelectedItem as Endpoint;
            return endpoint == null || !endpoint.Available ? null : endpoint.EndpointId;
        }

        private void OutputSelectionChanged()
        {
            deviceReadAt = null;
            deviceReadSucceeded = false;
            deviceResult.Text = "Choose Read device and latency for this output.";
            if (!IsPhoneSource && activeMeter == null) ResetLevels();
            UpdateButtons();
        }

        internal bool NeedsOutputRefresh
        {
            get
            {
                var endpoint = outputs.SelectedItem as Endpoint;
                return outputRefreshPending || endpoint == null || !endpoint.Available;
            }
        }

        internal void OnOutputsChanged(IEnumerable<Endpoint> found)
        {
            if (worker != null || outputs.DroppedDown)
            {
                outputRefreshPending = true;
                return;
            }
            var previous = outputs.SelectedItem as Endpoint;
            if (localCapture != null)
            {
                if (previous != null && found.Any(e => e.Available && e.Id == previous.Id))
                {
                    outputRefreshPending = false;
                    return;
                }
                StopLevels(true);
            }
            RefreshOutputList(found, SelectedId());
        }

        private void RefreshOutputs(string preferred)
        {
            if (worker != null || localCapture != null) return;
            try { RefreshOutputList(AudioEndpoints.List(), preferred); }
            catch (Exception error) { status.Text = "Output discovery failed: " + error.Message; }
            UpdateButtons();
        }

        private void RefreshOutputList(IEnumerable<Endpoint> found, string preferred)
        {
            var endpoints = found.Where(e => e.Available && !string.IsNullOrEmpty(e.EndpointId)).ToArray();
            var previous = outputs.SelectedItem as Endpoint;
            Endpoint selected = previous == null
                ? endpoints.FirstOrDefault(e => OutputRecall.SameEndpoint(e.EndpointId, preferred))
                : DeviceRecovery.Preserve(previous, Guid.Empty, endpoints);
            if (selected == null)
            {
                string defaultId = null;
                try { defaultId = AudioEndpoints.DefaultPlaybackId(); } catch (Exception) { }
                selected = endpoints.FirstOrDefault(e => OutputRecall.SameEndpoint(e.EndpointId, defaultId)) ?? endpoints.FirstOrDefault();
            }
            refreshingOutputs = true;
            outputs.BeginUpdate();
            try
            {
                outputs.Items.Clear();
                outputs.Items.AddRange(endpoints);
                if (selected != null && !selected.Available) outputs.Items.Add(selected);
                outputs.SelectedItem = selected;
            }
            finally { outputs.EndUpdate(); refreshingOutputs = false; }
            outputRefreshPending = false;
            if (previous == null || selected == null || previous.Id != selected.Id || previous.Available != selected.Available)
                OutputSelectionChanged();
            if (selected == null) status.Text = "No active Windows output. Connect one and refresh.";
            else if (!selected.Available) status.Text = "Output disconnected. Reconnect the same device or select another.";
            else if (previous != null && !previous.Available) status.Text = "Output reconnected. Start a new diagnostic measurement.";
            UpdateButtons();
        }

        private string OutputName(string id)
        {
            var endpoint = outputs.Items.Cast<Endpoint>().FirstOrDefault(e => OutputRecall.SameEndpoint(e.EndpointId, id));
            return endpoint == null ? "Phone capture output (name unavailable)" : endpoint.Name;
        }

        private void ExportReport()
        {
            if (worker != null) return;
            using (var dialog = new SaveFileDialog { Title = "Export audio diagnostics report",
                Filter = "Text report (*.txt)|*.txt", DefaultExt = "txt", AddExtension = true,
                OverwritePrompt = true, FileName = "SBAB_Diagnostics_" + DateTime.Now.ToString("yyyyMMdd_HHmmss") + ".txt" })
            {
                if (dialog.ShowDialog(this) != DialogResult.OK) return;
                try
                {
                    if (activeMeter != null) UpdateLevels();
                    ReadPhone(); // report only a fresh, current receiver result
                    var endpoint = outputs.SelectedItem as Endpoint;
                    var tap = phoneTap == null ? null : phoneTap();
                    var lines = DiagnosticReport.Build(DateTimeOffset.Now, endpoint == null ? null : endpoint.Name,
                        deviceReadAt, deviceReadSucceeded ? deviceResult.Text : "Device reading unavailable.", levelSourceName, activeMeter != null, levelObserved,
                        lastLevelSnapshot, phoneResult.Text, tap == null ? null : OutputName(tap.EndpointId));
                    Profiles.WriteFile(dialog.FileName, lines);
                    status.Text = "Diagnostics report saved.";
                }
                catch (Exception error) { status.Text = "Report could not be saved: " + error.Message; }
            }
        }

        private void UpdateButtons()
        {
            bool idle = worker == null;
            bool available = idle && SelectedId() != null;
            bool toneAvailable = idle && (IsPhoneSource || SelectedId() != null);
            outputs.Enabled = refresh.Enabled = idle && localCapture == null;
            readDevice.Enabled = available;
            frequency.Enabled = left.Enabled = right.Enabled = both.Enabled = toneAvailable;
            stop.Enabled = !idle && playingTone && !cancel;
            levelSource.Enabled = idle && activeMeter == null;
            startLevels.Enabled = activeMeter == null && (IsPhoneSource || SelectedId() != null);
            stopLevels.Enabled = activeMeter != null;
            resetLevels.Enabled = true;
            exportReport.Enabled = idle;
        }

        private void ReadDevice()
        {
            string id = SelectedId();
            if (id == null) return;
            StartJob(() =>
            {
                var data = LoopbackAudio.ReadAudioDiagnostics(id);
                return string.Format(CultureInfo.CurrentCulture,
                    "{0:N0} Hz · {1} channels · {2}-bit {3} mix format\n" +
                    "WASAPI reported maximum: {4} · engine period: {5:0.0} ms (exclusive min {6:0.0})\n" +
                    "Diagnostic buffer: {7:0.0} ms ({8:N0} frames). Not acoustic latency.",
                    data.SampleRate, data.Channels, data.Bits, data.Encoding, data.FormatReportedLatency(CultureInfo.CurrentCulture),
                    data.PeriodMs, data.MinimumPeriodMs, data.BufferMs, data.BufferFrames);
            }, false);
        }

        private bool IsPhoneSource { get { return levelSource.SelectedIndex == 1; } }

        private void StartLevels()
        {
            if (activeMeter != null) return;
            try
            {
                if (IsPhoneSource)
                {
                    var tap = phoneTap == null ? null : phoneTap();
                    if (tap == null)
                    {
                        status.Text = "Start listening on your phone first.";
                        return;
                    }
                    activePhone = tap;
                    levelSourceName = "Phone stream (sent PCM) · " + OutputName(tap.EndpointId);
                    activeMeter = tap.Meter;
                    activeMeter.Start();
                }
                else
                {
                    string id = SelectedId();
                    if (id == null) return;
                    localCapture = new LocalLevelCapture(id);
                    levelSourceName = "Windows output · " + OutputName(id);
                    activeMeter = localCapture.Meter;
                }
                levelObserved = false;
                ShowLevels(activeMeter.ReadInterval());
                levelTimer.Start();
                status.Text = IsPhoneSource ? "Monitoring sent phone PCM (after stream processing)." : "Monitoring the selected Windows playback output.";
            }
            catch (Exception error)
            {
                StopLevels(false);
                status.Text = "Monitor unavailable: " + error.Message;
            }
            UpdateButtons();
        }

        private void UpdateLevels()
        {
            if (activeMeter == null) return;
            if (activePhone != null && (phoneTap == null || phoneTap() != activePhone || !activeMeter.Enabled))
            {
                StopLevels(true);
                status.Text = "Phone session ended. Restart monitoring after reconnecting.";
                return;
            }
            if (localCapture != null && localCapture.Error != null)
            {
                string error = localCapture.Error;
                StopLevels(true);
                status.Text = "Local monitor stopped: " + error;
                return;
            }
            ShowLevels(activeMeter.ReadInterval());
        }

        private void StopLevels(bool display)
        {
            levelTimer.Stop();
            if (activeMeter != null)
            {
                activeMeter.Stop();
                if (display)
                {
                    var last = activeMeter.ReadInterval();
                    levelObserved |= last.HasSamples;
                    ShowLevels(new SignalLevelSnapshot(0, last.Hold, last.FullScaleSamples, false));
                    peakReadout.Text = "Monitor stopped · held peak " + SignalLevelSnapshot.Db(last.Hold, CultureInfo.CurrentCulture);
                    status.Text = "Monitoring stopped. Reset hold or start a new measurement.";
                }
            }
            if (localCapture != null) localCapture.Dispose();
            localCapture = null;
            activePhone = null;
            activeMeter = null;
            if (display) UpdateButtons();
        }

        private void ResetLevels()
        {
            if (activeMeter != null) activeMeter.Reset();
            else levelSourceName = null;
            levelObserved = false;
            ShowLevels(new SignalLevelSnapshot(0, 0, 0, false));
            if (activeMeter == null) peakReadout.Text = "Start monitoring to see live sample peaks.";
        }

        private void ShowLevels(SignalLevelSnapshot levels)
        {
            lastLevelSnapshot = levels;
            levelObserved |= levels.HasSamples;
            peakBar.SetLevels(levels);
            string held = SignalLevelSnapshot.Db(levels.Hold, CultureInfo.CurrentCulture);
            peakReadout.Text = (levels.HasSamples
                ? "Peak " + SignalLevelSnapshot.Db(levels.Peak, CultureInfo.CurrentCulture)
                : "Waiting for PCM") + "  ·  Hold " + held;
            clipReadout.Text = levels.FullScaleSamples > 0
                ? "CLIP / full scale: " + levels.FullScaleSamples.ToString("N0", CultureInfo.CurrentCulture) + " samples since reset (possible clipping)"
                : "Full-scale samples / possible clipping: 0";
            clipReadout.ForeColor = levels.FullScaleSamples > 0 ? Skin.Warning : skin.Muted;
        }

        private void Play(SpeakerChannel channel)
        {
            string id = SelectedId();
            bool phone = IsPhoneSource;
            if (phone)
            {
                var tap = phoneTap == null ? null : phoneTap();
                if (tap == null)
                {
                    status.Text = "Start listening on your phone first.";
                    return;
                }
                id = tap.EndpointId;
            }
            if (id == null) return;
            int hz = decimal.ToInt32(frequency.Value);
            StartJob(() =>
            {
                LoopbackAudio.PlaySpeakerTest(id, channel, hz, () => !cancel);
                return cancel ? "Speaker test stopped." : channel + " " + hz + " Hz tone sent" +
                    (phone ? " to the phone capture output; allow for stream delay." : " to the selected output.");
            }, true);
        }

        private void StartJob(Func<string> operation, bool tone)
        {
            if (worker != null || resourcesReleased) return;
            var lease = JobSlot.TryAcquire();
            if (lease == null)
            {
                status.Text = "Previous diagnostic is still closing; retry shortly.";
                return;
            }
            cancel = false;
            playingTone = tone;
            status.Text = tone ? "Playing test tone…" : "Reading shared-mode audio information…";
            try
            {
                worker = new Thread(() =>
                {
                    string message;
                    bool failed = false;
                    try { message = operation(); }
                    catch (Exception error) { message = error.Message; failed = true; }
                    finally { lease.Dispose(); }
                    try
                    {
                        BeginInvoke((MethodInvoker)delegate
                        {
                            worker = null;
                            if (IsDisposed || resourcesReleased) return;
                            if (!tone)
                            {
                                deviceReadAt = DateTimeOffset.Now;
                                deviceReadSucceeded = !failed;
                                deviceResult.Text = failed ? "Unavailable: " + message : message;
                            }
                            status.Text = failed ? "Diagnostic failed: " + message : tone ? message : "Windows latency information read.";
                            UpdateButtons();
                        });
                    }
                    catch (InvalidOperationException) { } // The owner closed; cancellation/release happens in the worker.
                }) { IsBackground = true, Name = "SBAB on-demand audio diagnostic" };
                worker.SetApartmentState(ApartmentState.MTA);
                UpdateButtons();
                worker.Start();
            }
            catch (Exception error)
            {
                lease.Dispose();
                worker = null;
                status.Text = "Could not start diagnostic: " + error.Message;
                UpdateButtons();
            }
        }

        private void StopTest()
        {
            cancel = true;
            status.Text = "Stopping diagnostic…";
            stop.Enabled = false;
        }

        private void ReadPhone()
        {
            PhoneLatencyReport report = phoneReport == null ? null : phoneReport();
            if (report == null)
            {
                phoneResult.Text = "No fresh phone result. Run the test on the first connected receiver.";
                return;
            }
            string browser = (report.BaseLatencyMs < 0 ? "unknown" : report.BaseLatencyMs + " ms") +
                " / " + (report.OutputLatencyMs < 0 ? "unknown" : report.OutputLatencyMs + " ms");
            phoneResult.Text = string.Format(CultureInfo.CurrentCulture,
                "Snapshot · HTTP RTT (5 trips): {0} ms median · {1}–{2} ms range\n" +
                "Sender queue {3} ms · receiver buffer {4} ms · browser base/output {5}\n" +
                "Estimated queued stream delay: ~{6:0} ms{7}\n" +
                "Not acoustic latency; excludes capture, hidden socket and hardware delay.",
                report.MedianRttMs, report.MinimumRttMs, report.MaximumRttMs, report.SenderQueuedMs,
                report.ReceiverBufferedMs, browser, report.EstimateMs, report.OutputKnown ? "" : " (partial)");
        }
    }

    // One lightweight bar: skin-colored live peak, thin held-peak marker.
    internal sealed class SignalPeakBar : Control
    {
        private readonly Skin skin;
        private SignalLevelSnapshot levels = new SignalLevelSnapshot(0, 0, 0, false);

        internal SignalPeakBar(Skin skin)
        {
            this.skin = skin;
            DoubleBuffered = true;
            SetStyle(ControlStyles.ResizeRedraw, true);
            AccessibleName = "Live peak and held peak meter";
        }

        internal void SetLevels(SignalLevelSnapshot value)
        {
            levels = value;
            Invalidate();
        }

        private static double Position(double value)
        {
            if (value <= 0) return 0;
            return Math.Max(0, Math.Min(1, (20 * Math.Log10(value) + 60) / 60));
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            int w = ClientSize.Width, h = ClientSize.Height;
            if (w <= 0 || h <= 0) return;
            using (var background = new SolidBrush(skin.Plot))
            using (var fill = new SolidBrush(levels.FullScaleSamples > 0 ? Skin.Warning : skin.Spectrum))
            using (var marker = new SolidBrush(skin.Text))
            {
                e.Graphics.FillRectangle(background, ClientRectangle);
                int live = (int)Math.Round(w * Position(levels.Peak));
                if (levels.HasSamples && live > 0) e.Graphics.FillRectangle(fill, 0, 0, live, h);
                if (levels.Hold > 0)
                {
                    int x = Math.Max(0, Math.Min(w - 2, (int)Math.Round(w * Position(levels.Hold))));
                    e.Graphics.FillRectangle(marker, x, 0, Math.Min(2, w), h);
                }
            }
        }
    }

}
