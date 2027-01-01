using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;
using Microsoft.Win32;

namespace SBAB
{
    internal static class Program
    {
        [STAThread]
        private static void Main(string[] args)
        {
            bool startInTray = StartupPreference.StartsInTray(args);
            bool started;
            using (var mutex = new Mutex(true, @"Local\SBAB.SoundbarPreview", out started))
            {
                if (!started)
                {
                    if (!startInTray) MessageBox.Show("SB Audio Buff is already open in this Windows session.", "SB Audio Buff");
                    return;
                }
                Application.EnableVisualStyles();
                Application.SetCompatibleTextRenderingDefault(false);
                using (Stream artwork = typeof(Program).Assembly.GetManifestResourceStream("SBAB.ico"))
                using (var appIcon = artwork == null ? (Icon)SystemIcons.Application.Clone() : new Icon(artwork))
                using (var window = new MainForm(appIcon, startInTray))
                    Application.Run(window);
            }
        }
    }

    internal sealed partial class MainForm : Form
    {
        private const uint PrintClientOnly = 1;
        private const uint PrintFullContent = 2;

        [DllImport("user32.dll", ExactSpelling = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool PrintWindow(IntPtr window, IntPtr deviceContext, uint flags);

        [DllImport("user32.dll", ExactSpelling = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool IsWindowEnabled(IntPtr window);

        private static readonly string SkinPath = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "SB Audio Buff", "appearance.txt");
        private Skin skin = Skin.Load(SkinPath);
        private Color Ink { get { return skin.Text; } }
        private Color Muted { get { return skin.Muted; } }
        private Color Accent { get { return skin.Accent; } }
        private Color PanelColor { get { return skin.Panel; } }
        private readonly ComboBox devices = new ComboBox();
        private readonly TrackBar[] bands = new TrackBar[EqSettings.Frequencies.Length];
        private readonly Label[] gains = new Label[EqSettings.Frequencies.Length];
        private readonly TrackBar[] tones = new TrackBar[EqSettings.ToneNames.Length];
        private readonly Label[] toneValues = new Label[EqSettings.ToneNames.Length];
        private readonly ResponseGraph response = new ResponseGraph();
        private readonly PlaybackMonitor monitor = new PlaybackMonitor();
        private readonly CheckBox liveSpectrum = new CheckBox();
        private ContextMenuStrip settingsMenu;
        private readonly ComboBox spectrumSource = new ComboBox();
        private readonly System.Windows.Forms.Timer monitorTimer = new System.Windows.Forms.Timer { Interval = 60 };
        private readonly System.Windows.Forms.Timer recallTimer = new System.Windows.Forms.Timer { Interval = 600 };
        private readonly System.Windows.Forms.Timer limiterTimer = new System.Windows.Forms.Timer { Interval = 60 };
        private readonly Label limiterStatus = new Label();
        private readonly ReductionBar reductionMeter = new ReductionBar();
        private bool limiterInstalled;
        private bool limiterUpdated;
        private Guid limiterMeterDevice;
        private int limiterMeterRevision;
        private bool limiterMeterTesting;
        private int nextLimiterRead;
        private int reductionHoldUntil;
        private double displayedReduction;
        private readonly OutputRecall outputRecall = new OutputRecall();
        private readonly OutputTunings outputTunings = new OutputTunings(Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "SB Audio Buff", "output-tunings.txt"));
        private Dictionary<Guid, OutputTuning> remembered = new Dictionary<Guid, OutputTuning>();
        private AudioEndpoints.Watcher outputWatcher;
        private int recallPoll;
        private int recallRetries;
        private readonly ComboBox presetCategories = new ComboBox();
        private readonly ComboBox presetChoices = new ComboBox();
        private readonly Label presetDescription = new Label();
        private TuningPreset[] customPresets = new TuningPreset[0];
        private readonly Label routeStatus = new Label();
        private readonly Label outputProfile = new Label();
        private readonly Profiles profiles = new Profiles(Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "SB Audio Buff", "profiles.txt"));
        private readonly FlowLayoutPanel controls = new FlowLayoutPanel();
        private readonly CheckBox bypass = new CheckBox();
        private readonly NumericUpDown trim = new NumericUpDown();
        private readonly Label preamp = new Label();
        private readonly Label status = new Label();
        private readonly Button connect;
        private readonly Button signal;
        private readonly Button deleteProfile;
        private readonly Button applyPreset;
        private readonly Button undo;
        private readonly TuningHistory history = new TuningHistory();
        private TuningSlider lastSlider;
        private long sliderGesture;
        private long nextGesture;
        private readonly Button rememberOutput;
        private readonly Button forgetOutput;
        private readonly Button applyLimiter;
        private readonly ComboBox effectChoices = new ComboBox();
        private readonly TuningSlider effectAmount = new TuningSlider();
        private readonly Label effectReadout = new Label();
        private readonly Button effectsSetup;
        private readonly TuningSlider balance = new TuningSlider();
        private readonly Label balanceReadout = new Label();
        private readonly CheckBox monoAudio = new CheckBox();
        private readonly Label channelHint = new Label();
        private bool effectsInstalled, expandedEffectsInstalled;
        private int lastEffectIndex;
        private readonly System.Windows.Forms.Timer timer = new System.Windows.Forms.Timer { Interval = 125 };
        private const string ApoDownload = "https://sourceforge.net/projects/equalizerapo/files/1.4.2/";
        private ApoConfig config;
        private string configPath;
        private string configError;
        private string apoDirectory;
        private bool updating;
        private bool dirty;
        private bool deviceRefreshPending;
        private bool layoutReady;

        public MainForm(Icon appIcon, bool startInTray = false)
        {
            Text = "SB Audio Buff | 1.0.0";
            Icon = appIcon;
            ShowIcon = true;
            ShowInTaskbar = true;
            Font = new Font("Segoe UI", 10F);
            BackColor = skin.Window;
            ForeColor = Ink;
            AutoScaleMode = AutoScaleMode.Font;
            StartPosition = FormStartPosition.CenterScreen;
            ClientSize = new Size(1140, 820);
            MinimumSize = new Size(1020, 780);

            // Keep the native controls and their event handlers; only reorganize their presentation.
            var layout = new TableLayoutPanel { Dock = DockStyle.Fill, RowCount = 5, ColumnCount = 1,
                Padding = new Padding(16, 12, 16, 10), Margin = Padding.Empty };
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 54));
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 122));
            layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 116));
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 34));
            Controls.Add(layout);
            layout.SuspendLayout();

            // Header: frequent actions stay visible; appearance and utilities are in Settings.
            var header = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 7, RowCount = 1, Margin = Padding.Empty };
            header.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            foreach (int width in new[] { 112, 76, 136, 100, 72, 112 })
                header.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, width));
            var title = new Label { Text = "SB Audio Buff", Dock = DockStyle.Fill, Margin = Padding.Empty,
                TextAlign = ContentAlignment.MiddleLeft, Font = new Font("Segoe UI Semibold", 25F), ForeColor = Accent };
            header.Controls.Add(title, 0, 0);
            var setup = ActionButton("Audio setup", OpenSetup);
            var mixer = ActionButton("Mixer", OpenMixer);
            var phone = phoneButton = ActionButton("Phone speaker", OpenPhoneSpeaker, true);
            var settings = ActionButton("Settings ▾", null);
            settings.Click += delegate { ShowSettingsMenu(settings); };
            var help = ActionButton("Help", OpenHelp);
            help.AccessibleDescription = "Open the offline user guide. Shortcut: F1.";
            var hide = ActionButton("Hide to tray", HideToTray);
            foreach (Button button in new[] { setup, mixer, phone, settings, help, hide })
            {
                button.Dock = DockStyle.Fill;
                button.AutoSize = false;
                button.Margin = new Padding(5, 7, 0, 9);
            }
            header.Controls.Add(setup, 1, 0);
            header.Controls.Add(mixer, 2, 0);
            header.Controls.Add(phone, 3, 0);
            header.Controls.Add(settings, 4, 0);
            header.Controls.Add(help, 5, 0);
            header.Controls.Add(hide, 6, 0);
            layout.Controls.Add(header, 0, 0);
            response.ApplySkin(skin);

            // Playback card: target/connection in one line; monitoring and limiter in the next.
            var playback = Card(3);
            playback.RowStyles.Add(new RowStyle(SizeType.Absolute, 24));
            playback.RowStyles.Add(new RowStyle(SizeType.Absolute, 36));
            playback.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            var playbackHeading = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 1, Margin = Padding.Empty };
            playbackHeading.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            playbackHeading.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 226));
            playbackHeading.Controls.Add(SectionTitle("Playback"), 0, 0);
            routeStatus.Dock = DockStyle.Fill;
            routeStatus.Margin = Padding.Empty;
            routeStatus.TextAlign = ContentAlignment.MiddleRight;
            routeStatus.Padding = new Padding(0, 0, 5, 0);
            routeStatus.Font = new Font("Segoe UI Semibold", 9.5F);
            routeStatus.ForeColor = Muted;
            playbackHeading.Controls.Add(routeStatus, 1, 0);
            playback.Controls.Add(playbackHeading, 0, 0);

            var output = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 5, RowCount = 1, Margin = Padding.Empty };
            output.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 84));
            output.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            foreach (int width in new[] { 82, 132, 118 })
                output.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, width));
            output.Controls.Add(new Label { Text = "EQ target", Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleLeft,
                Margin = Padding.Empty, ForeColor = Muted }, 0, 0);
            StyleList(devices);
            devices.AccessibleName = "EQ target";
            devices.SelectedIndexChanged += delegate
            {
                SyncControls();
                Changed();
                if (!updating) SelectMonitorOutput();
            };
            output.Controls.Add(devices, 1, 0);
            var refreshOutput = ActionButton("Refresh", RefreshDevices);
            connect = ActionButton("Connect EQ", ConnectOrDetach);
            signal = ActionButton("Signal check", () => SignalCheck(this));
            foreach (Button button in new[] { refreshOutput, connect, signal })
            {
                button.Dock = DockStyle.Fill;
                button.AutoSize = false;
                button.Margin = new Padding(4, 2, 0, 2);
            }
            output.Controls.Add(refreshOutput, 2, 0);
            output.Controls.Add(connect, 3, 0);
            output.Controls.Add(signal, 4, 0);
            playback.Controls.Add(output, 0, 1);

            var audioActions = new FlowLayoutPanel { Dock = DockStyle.Fill, Margin = Padding.Empty, WrapContents = false };
            bypass.Text = "Bypass EQ";
            bypass.AutoSize = true;
            bypass.Margin = new Padding(0, 9, 10, 0);
            bypass.CheckedChanged += delegate { UpdateReadouts(); if (!updating) Save(); };
            audioActions.Controls.Add(bypass);
            liveSpectrum.Text = "Live spectrum";
            liveSpectrum.AutoSize = true;
            liveSpectrum.Checked = true;
            liveSpectrum.Margin = new Padding(0, 9, 8, 0);
            liveSpectrum.CheckedChanged += delegate { SelectMonitorOutput(); };
            audioActions.Controls.Add(liveSpectrum);
            StyleList(spectrumSource);
            spectrumSource.Dock = DockStyle.None;
            spectrumSource.Width = 118;
            spectrumSource.AccessibleName = "Live spectrum source";
            spectrumSource.Items.AddRange(new object[] { "Auto source", "EQ target" });
            spectrumSource.SelectedIndex = 0;
            spectrumSource.SelectedIndexChanged += delegate { SelectMonitorOutput(); };
            audioActions.Controls.Add(spectrumSource);
            // As in the 0.9.15 interface, keep the limiter's preferred-size controls
            // in a single, non-wrapping flow rather than stretching across table cells.
            applyLimiter = ActionButton("Apply limiter", ToggleLimiter, true);
            UiStyle.AppendLimiterControls(audioActions, applyLimiter, reductionMeter, limiterStatus, skin);
            playback.Controls.Add(audioActions, 0, 2);
            layout.Controls.Add(playback, 0, 1);

            // Main tuning workspace: graph and sliders on the left, sound shaping on the right.
            var workspace = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 1, Margin = Padding.Empty };
            workspace.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            workspace.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 326));
            var equalizer = Card(3);
            equalizer.Margin = new Padding(0, 0, 8, 8);
            equalizer.RowStyles.Add(new RowStyle(SizeType.Absolute, 34));
            equalizer.RowStyles.Add(new RowStyle(SizeType.Percent, 51));
            equalizer.RowStyles.Add(new RowStyle(SizeType.Percent, 49));
            var eqHeader = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 4, RowCount = 1, Margin = Padding.Empty };
            eqHeader.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            eqHeader.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 82));
            eqHeader.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 64));
            eqHeader.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 135));
            eqHeader.Controls.Add(SectionTitle("Equalizer"), 0, 0);
            eqHeader.Controls.Add(new Label { Text = "Extra trim", Dock = DockStyle.Fill,
                TextAlign = ContentAlignment.MiddleRight, ForeColor = Muted, Margin = Padding.Empty }, 1, 0);
            trim.BackColor = skin.Plot;
            trim.ForeColor = Ink;
            trim.Minimum = -18;
            trim.Maximum = 0;
            trim.Dock = DockStyle.Fill;
            trim.AccessibleName = "Extra preamp trim in decibels";
            trim.Margin = new Padding(5, 3, 4, 0);
            trim.ValueChanged += delegate { UpdateReadouts(); Changed(); };
            eqHeader.Controls.Add(trim, 2, 0);
            preamp.Dock = DockStyle.Fill;
            preamp.ForeColor = Accent;
            preamp.TextAlign = ContentAlignment.MiddleRight;
            preamp.Margin = Padding.Empty;
            eqHeader.Controls.Add(preamp, 3, 0);
            equalizer.Controls.Add(eqHeader, 0, 0);
            response.Dock = DockStyle.Fill;
            response.Margin = new Padding(0, 3, 0, 6);
            equalizer.Controls.Add(response, 0, 1);

            var graph = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = bands.Length, RowCount = 3,
                Padding = new Padding(1, 4, 1, 0), Margin = Padding.Empty };
            graph.RowStyles.Add(new RowStyle(SizeType.Absolute, 24));
            graph.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            graph.RowStyles.Add(new RowStyle(SizeType.Absolute, 24));
            for (int index = 0; index < bands.Length; index++)
            {
                int hz = EqSettings.Frequencies[index];
                string name = hz < 1000 ? hz + " Hz" : (hz / 1000) + " kHz";
                string brief = hz < 1000 ? hz.ToString() : (hz / 1000) + "k";
                graph.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F / bands.Length));
                graph.Controls.Add(new Label { Text = brief, Dock = DockStyle.Fill, Margin = Padding.Empty,
                    Font = new Font("Segoe UI", 9F), TextAlign = ContentAlignment.MiddleCenter, ForeColor = Muted,
                    AccessibleName = name }, index, 0);
                var control = new TuningSlider { Orientation = Orientation.Vertical, Minimum = -12, Maximum = 12,
                    AutoSize = false, TickStyle = TickStyle.None, TickFrequency = 6, LargeChange = 3,
                    Dock = DockStyle.Fill, Margin = new Padding(1, 0, 1, 0),
                    BackColor = PanelColor, AccessibleName = name + " EQ gain" };
                BindSlider(control);
                bands[index] = control;
                graph.Controls.Add(control, index, 1);
                gains[index] = new Label { Dock = DockStyle.Fill, Margin = Padding.Empty, TextAlign = ContentAlignment.MiddleCenter,
                    Font = new Font("Segoe UI Semibold", 9F), ForeColor = Accent };
                graph.Controls.Add(gains[index], index, 2);
            }
            equalizer.Controls.Add(graph, 0, 2);
            workspace.Controls.Add(equalizer, 0, 0);

            var sound = Card(9);
            sound.RowStyles.Add(new RowStyle(SizeType.Absolute, 26));
            sound.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            foreach (int height in new[] { 24, 34, 33, 24, 23, 30, 29 })
                sound.RowStyles.Add(new RowStyle(SizeType.Absolute, height));
            sound.Controls.Add(SectionTitle("Sound tuning"), 0, 0);
            sound.Controls.Add(BuildTones(), 0, 1);
            sound.Controls.Add(SectionTitle("Sound effects", true), 0, 2);

            var effects = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 1, Margin = Padding.Empty };
            effects.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            effects.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            StyleList(effectChoices);
            effectChoices.AccessibleName = "Sound effect";
            effectChoices.Items.AddRange(SpaceEffects.Names);
            effectChoices.SelectedIndex = 0;
            effectChoices.SelectedIndexChanged += delegate
            {
                int choice = Math.Max(0, effectChoices.SelectedIndex);
                if (layoutReady && !updating && !SpaceModeAvailable((SpaceMode)choice))
                {
                    // Refuse only a newly-selected missing local plug-in. Never send
                    // the extended chunk to the old DLL, or write a missing DLL path.
                    updating = true;
                    try { effectChoices.SelectedIndex = lastEffectIndex; }
                    finally { updating = false; }
                    UpdateEffects();
                    status.Text = "Install " + SpaceEffects.PluginForMode((SpaceMode)choice) +
                        " using Sound effects > Setup, then recheck.";
                    return;
                }
                lastEffectIndex = choice;
                UpdateEffects();
                if (!updating) Changed();
            };
            effects.Controls.Add(effectChoices, 0, 0);
            effectsSetup = ActionButton("Setup", OpenEffectsSetup);
            effectsSetup.AccessibleName = "Effects setup";
            effectsSetup.AccessibleDescription = "Install or locate the optional SBAB sound-effects add-on.";
            effectsSetup.AutoSize = false;
            effectsSetup.Size = new Size(70, 30);
            effectsSetup.Margin = new Padding(3, 1, 0, 1);
            effects.Controls.Add(effectsSetup, 1, 0);
            sound.Controls.Add(effects, 0, 3);

            var amountRow = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 1, Margin = Padding.Empty };
            amountRow.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 112));
            amountRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            effectReadout.ForeColor = Accent;
            effectReadout.Dock = DockStyle.Fill;
            effectReadout.TextAlign = ContentAlignment.MiddleLeft;
            effectReadout.Margin = Padding.Empty;
            effectReadout.Font = new Font("Segoe UI", 9F);
            amountRow.Controls.Add(effectReadout, 0, 0);
            effectAmount.Dock = DockStyle.Fill;
            effectAmount.AutoSize = false;
            effectAmount.Maximum = 100;
            effectAmount.TickStyle = TickStyle.None;
            effectAmount.TickFrequency = 25;
            effectAmount.Value = SpaceEffects.DefaultAmount;
            effectAmount.Margin = Padding.Empty;
            effectAmount.BackColor = PanelColor;
            effectAmount.AccessibleName = "Effect amount";
            BindSlider(effectAmount);
            effectAmount.AccessibleDescription = "Adjusts the effect mix. Double-click for zero effect.";
            amountRow.Controls.Add(effectAmount, 1, 0);
            sound.Controls.Add(amountRow, 0, 4);
            sound.Controls.Add(SectionTitle("Channels", true), 0, 5);

            balanceReadout.ForeColor = Accent;
            balanceReadout.Dock = DockStyle.Fill;
            balanceReadout.TextAlign = ContentAlignment.MiddleLeft;
            balanceReadout.Margin = Padding.Empty;
            balanceReadout.Font = new Font("Segoe UI Semibold", 9.5F);
            sound.Controls.Add(balanceReadout, 0, 6);
            balance.AutoSize = false;
            balance.Dock = DockStyle.Fill;
            balance.Minimum = -100;
            balance.Maximum = 100;
            balance.TickStyle = TickStyle.None;
            balance.TickFrequency = 25;
            balance.SmallChange = 5;
            balance.LargeChange = 10;
            balance.Margin = Padding.Empty;
            balance.BackColor = PanelColor;
            balance.AccessibleName = "Left and right channel balance";
            BindSlider(balance);
            balance.AccessibleDescription = "Left attenuates right, right attenuates left. Double-click to center.";
            sound.Controls.Add(balance, 0, 7);

            var monoRow = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 1, Margin = Padding.Empty };
            monoRow.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 116));
            monoRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            monoAudio.Text = "Mono audio";
            monoAudio.Dock = DockStyle.Fill;
            monoAudio.Margin = Padding.Empty;
            monoAudio.AccessibleDescription = "Mixes both stereo channels equally before balance. Applies to the selected EQ output.";
            monoAudio.CheckedChanged += delegate { UpdateChannels(); Changed(); };
            monoRow.Controls.Add(monoAudio, 0, 0);
            channelHint.ForeColor = Muted;
            channelHint.Dock = DockStyle.Fill;
            channelHint.Margin = Padding.Empty;
            channelHint.AutoEllipsis = true;
            channelHint.Font = new Font("Segoe UI", 9F);
            channelHint.TextAlign = ContentAlignment.MiddleRight;
            monoRow.Controls.Add(channelHint, 1, 0);
            sound.Controls.Add(monoRow, 0, 8);
            workspace.Controls.Add(sound, 1, 0);
            layout.Controls.Add(workspace, 0, 2);

            // Profiles and per-output recall belong together, not scattered among audio controls.
            var profilesCard = Card(3);
            profilesCard.RowStyles.Add(new RowStyle(SizeType.Absolute, 24));
            profilesCard.RowStyles.Add(new RowStyle(SizeType.Absolute, 36));
            profilesCard.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            var profilesHeading = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 1, Margin = Padding.Empty };
            profilesHeading.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 103));
            profilesHeading.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            profilesHeading.Controls.Add(SectionTitle("Profiles"), 0, 0);
            outputProfile.Dock = DockStyle.Fill;
            outputProfile.TextAlign = ContentAlignment.MiddleRight;
            outputProfile.AutoEllipsis = true;
            outputProfile.ForeColor = Ink;
            outputProfile.Margin = Padding.Empty;
            profilesHeading.Controls.Add(outputProfile, 1, 0);
            profilesCard.Controls.Add(profilesHeading, 0, 0);

            controls.Dock = DockStyle.Fill;
            controls.Margin = Padding.Empty;
            controls.WrapContents = false;
            StyleList(presetCategories);
            presetCategories.Dock = DockStyle.None;
            presetCategories.Width = 144;
            presetCategories.AccessibleName = "Preset category";
            presetCategories.Items.AddRange(new object[] { "All presets", "Music", "Movies & Voice", "Gaming", "Soundbar", "Custom profiles" });
            presetCategories.SelectedIndex = (int)PresetCategory.All;
            controls.Controls.Add(presetCategories);
            StyleList(presetChoices);
            presetChoices.Dock = DockStyle.None;
            presetChoices.Width = 238;
            presetChoices.AccessibleName = "Preset or custom profile";
            presetChoices.SelectedIndexChanged += delegate { SyncControls(); };
            controls.Controls.Add(presetChoices);
            applyPreset = ActionButton("Apply", ApplyPreset, true);
            controls.Controls.Add(applyPreset);
            undo = ActionButton("Undo", UndoTuning);
            undo.AccessibleName = "Undo tuning (Ctrl+Z)";
            controls.Controls.Add(undo);
            controls.Controls.Add(ActionButton("Save profile", SaveProfile));
            deleteProfile = ActionButton("Delete", DeleteProfile);
            controls.Controls.Add(deleteProfile);
            foreach (Button button in controls.Controls.OfType<Button>())
            {
                button.Height = 32;
                button.MinimumSize = new Size(64, 30);
                button.Margin = new Padding(0, 2, 8, 1);
            }
            profilesCard.Controls.Add(controls, 0, 1);
            presetCategories.SelectedIndexChanged += delegate { ShowPresets(null); };

            var recallRow = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 3, RowCount = 1, Margin = Padding.Empty };
            recallRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            recallRow.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 211));
            recallRow.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 76));
            presetDescription.Dock = DockStyle.Fill;
            presetDescription.ForeColor = Muted;
            presetDescription.AutoEllipsis = true;
            presetDescription.TextAlign = ContentAlignment.MiddleLeft;
            presetDescription.Margin = new Padding(0, 0, 8, 0);
            presetDescription.AccessibleName = "Selected preset description";
            recallRow.Controls.Add(presetDescription, 0, 0);
            rememberOutput = ActionButton("Remember for this output", RememberOutput);
            forgetOutput = ActionButton("Forget", ForgetOutput);
            forgetOutput.AccessibleName = "Forget remembered output tuning";
            foreach (Button button in new[] { rememberOutput, forgetOutput })
            {
                button.Dock = DockStyle.Fill;
                button.AutoSize = false;
                button.Margin = new Padding(4, 1, 0, 1);
            }
            recallRow.Controls.Add(rememberOutput, 1, 0);
            recallRow.Controls.Add(forgetOutput, 2, 0);
            profilesCard.Controls.Add(recallRow, 0, 2);
            layout.Controls.Add(profilesCard, 0, 3);

            status.Dock = DockStyle.Fill;
            status.ForeColor = Muted;
            status.TextAlign = ContentAlignment.MiddleLeft;
            status.AutoEllipsis = true;
            status.Padding = new Padding(0, 1, 0, 0);
            status.Margin = Padding.Empty;
            layout.Controls.Add(status, 0, 4);
            layout.ResumeLayout(true);
            timer.Tick += delegate { timer.Stop(); Save(); };
            monitorTimer.Tick += delegate { UpdatePlayback(); };
            recallTimer.Tick += delegate { CheckDefaultOutput(); };
            limiterTimer.Tick += delegate { ReadLimiterMeter(); };
            FormClosing += delegate(object sender, FormClosingEventArgs args)
            {
                if (!dirty || Save()) return;
                if (args.CloseReason == CloseReason.WindowsShutDown || args.CloseReason == CloseReason.TaskManagerClosing) return;
                if (!Visible) ShowFromTray();
                args.Cancel = MessageBox.Show(this, status.Text + "\n\nClose without saving this change?", "SB Audio Buff",
                    MessageBoxButtons.YesNo, MessageBoxIcon.Warning) != DialogResult.Yes;
            };
            FormClosed += delegate
            {
                timer.Stop();
                timer.Dispose();
                recallTimer.Stop();
                limiterTimer.Stop();
                monitorTimer.Stop();
                if (audioMixer != null) audioMixer.Close();
                if (nanoAudio != null) nanoAudio.Close();
                // Closing the main app must not take the phone dialog hide path.
                if (phoneSpeaker != null)
                {
                    var window = phoneSpeaker;
                    phoneSpeaker = null;
                    window.Dispose();
                }
                if (settingsMenu != null) settingsMenu.Dispose();
                if (helpWindow != null) helpWindow.Close();
                if (diagnosticsWindow != null) diagnosticsWindow.Close();
                hotkeys.Disable();
                DisposeTray();
                recallTimer.Dispose();
                limiterTimer.Dispose();
                monitorTimer.Dispose();
                try { if (outputWatcher != null) outputWatcher.Dispose(); }
                catch (Exception error) { System.Diagnostics.Debug.WriteLine(error); }
                finally { monitor.Dispose(); }
            };

            layoutReady = true;
            LoadConfig();
            ReloadProfiles(null);
            try { remembered = outputTunings.Read(); }
            catch (Exception error) { status.Text = "Remembered outputs could not be loaded. " + error.Message; }
            UpdateOutputProfile();
            Resize += delegate
            {
                if (WindowState != FormWindowState.Minimized) trayWindowState = WindowState;
            };
            Shown += delegate
            {
                if (!startInTray) UiStyle.FitToWorkingArea(this);
                InitializeTray();
                recallTimer.Start();
                CheckDefaultOutput();
                RestoreHotkeys();
                if (startInTray) HideToTray();
                StartPhoneAutomatically();
            };
            if (startInTray) WindowState = FormWindowState.Minimized;
        }

        private void StyleList(ComboBox list)
        {
            list.Dock = DockStyle.Fill;
            list.DropDownStyle = ComboBoxStyle.DropDownList;
            list.FlatStyle = FlatStyle.Flat;
            list.BackColor = PanelColor;
            list.ForeColor = Ink;
            list.Margin = new Padding(0, 7, 8, 0);
            list.DrawMode = DrawMode.OwnerDrawFixed;
            list.ItemHeight = Font.Height + 4;
            list.DrawItem += delegate(object sender, DrawItemEventArgs args)
            {
                bool highlighted = (args.State & DrawItemState.Selected) != 0 &&
                    (args.State & DrawItemState.ComboBoxEdit) == 0;
                Color background = highlighted ? skin.Accent : list.BackColor;
                Color foreground = highlighted ? skin.Window : list.Enabled ? list.ForeColor : skin.Muted;
                using (var fill = new SolidBrush(background)) args.Graphics.FillRectangle(fill, args.Bounds);
                if (args.Index < 0 || args.Index >= list.Items.Count) return;
                Rectangle inset = new Rectangle(args.Bounds.X + 5, args.Bounds.Y,
                    Math.Max(0, args.Bounds.Width - 9), args.Bounds.Height);
                TextRenderer.DrawText(args.Graphics, list.GetItemText(list.Items[args.Index]), list.Font, inset, foreground,
                    TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
                args.DrawFocusRectangle();
            };
        }

        private void SelectSkin(Skin chosen)
        {
            if (chosen == skin) return;
            Skin previous = skin;
            skin = chosen;
            ApplySkinToControls(this, previous);
            if (helpWindow != null && !helpWindow.IsDisposed) helpWindow.ApplySkin(chosen);
            if (nanoAudio != null && !nanoAudio.IsDisposed) nanoAudio.Close();
            response.ApplySkin(chosen);
            UpdateRouteStatus();
            Invalidate(true);
            try { Profiles.WriteFile(SkinPath, new[] { chosen.Name }); }
            catch (IOException error) { status.Text = "Could not save skin. " + error.Message; }
            catch (UnauthorizedAccessException) { status.Text = "This account could not save the skin preference."; }
        }

        private void ApplySkinToControls(Control control, Skin previous)
        {
            if (control is ResponseGraph) return;
            var button = control as Button;
            if (button != null) StyleButton(button);
            else
            {
                if (control.BackColor == previous.Window) control.BackColor = skin.Window;
                else if (control.BackColor == previous.Panel) control.BackColor = skin.Panel;
                else if (control.BackColor == previous.Border) control.BackColor = skin.Border;
                else if (control.BackColor == previous.Plot) control.BackColor = skin.Plot;

                if (control.ForeColor == previous.Text) control.ForeColor = skin.Text;
                else if (control.ForeColor == previous.Muted) control.ForeColor = skin.Muted;
                else if (control.ForeColor == previous.Accent) control.ForeColor = skin.Accent;
            }
            foreach (Control child in control.Controls) ApplySkinToControls(child, previous);
        }

        private TableLayoutPanel Card(int rows)
        {
            var panel = new TableLayoutPanel { Dock = DockStyle.Fill, RowCount = rows, ColumnCount = 1,
                Margin = new Padding(0, 0, 0, 8), Padding = new Padding(10, 8, 10, 8),
                BackColor = PanelColor };
            panel.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            return panel;
        }

        private Label SectionTitle(string title, bool compact = false)
        {
            return new Label { Text = title, Dock = DockStyle.Fill, Margin = Padding.Empty,
                TextAlign = ContentAlignment.MiddleLeft, ForeColor = compact ? Muted : Ink,
                Font = new Font("Segoe UI Semibold", compact ? 10F : 13F) };
        }

        private void ShowSettingsMenu(Control anchor)
        {
            if (settingsMenu != null) settingsMenu.Dispose();
            settingsMenu = new ContextMenuStrip { Font = Font, BackColor = PanelColor, ForeColor = Ink,
                Renderer = new SkinMenuRenderer(skin), ShowImageMargin = false, ShowCheckMargin = true };
            var appearance = new ToolStripMenuItem("Appearance") { ForeColor = Ink };
            foreach (Skin item in Skin.Choices)
            {
                Skin choice = item;
                appearance.DropDownItems.Add(new ToolStripMenuItem(choice.Name, null, delegate { SelectSkin(choice); })
                    { Checked = choice == skin, ForeColor = Ink });
            }
            settingsMenu.Items.Add(appearance);
            settingsMenu.Items.Add(new ToolStripSeparator());
            settingsMenu.Items.Add(new ToolStripMenuItem("Nano Audio", null, delegate { OpenNanoAudio(); }) { ForeColor = Ink });
            settingsMenu.Items.Add(BuildComparisonMenu());
            settingsMenu.Items.Add(new ToolStripMenuItem("Restore defaults…", null, delegate { RestoreDefaults(); })
                { Enabled = TrayCanControl(), ForeColor = Ink });
            settingsMenu.Items.Add(new ToolStripMenuItem("Audio diagnostics", null, delegate { OpenAudioDiagnostics(); }) { ForeColor = Ink });
            var profileTransfer = new ToolStripMenuItem("Profile import / export") { ForeColor = Ink };
            profileTransfer.DropDownItems.Add(new ToolStripMenuItem("Import profiles…", null, delegate { ImportProfiles(); }) { ForeColor = Ink });
            profileTransfer.DropDownItems.Add(new ToolStripMenuItem("Export profiles…", null, delegate { ExportProfiles(); }) { ForeColor = Ink });
            settingsMenu.Items.Add(profileTransfer);
            settingsMenu.Items.Add(new ToolStripMenuItem("Global hotkeys…", null, delegate { ConfigureHotkeys(); })
                { Checked = hotkeys.Enabled, ForeColor = Ink });
            settingsMenu.Items.Add(BuildStartupMenu());
            settingsMenu.Items.Add(new ToolStripMenuItem("Windows Sound", null, delegate { OpenSound(); }) { ForeColor = Ink });
            settingsMenu.Items.Add(new ToolStripMenuItem("Save screenshot", null, delegate { SaveScreenshot(); }) { ForeColor = Ink });
            settingsMenu.Items.Add(new ToolStripSeparator());
            settingsMenu.Items.Add(new ToolStripMenuItem("About SB Audio Buff", null, delegate { OpenAbout(); }) { ForeColor = Ink });
            settingsMenu.Show(anchor, new Point(0, anchor.Height));
        }

        private Control BuildTones()
        {
            var panel = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = tones.Length,
                Margin = Padding.Empty, Padding = Padding.Empty };
            panel.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 141));
            panel.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            for (int index = 0; index < tones.Length; index++)
            {
                panel.RowStyles.Add(new RowStyle(SizeType.Percent, 100F / tones.Length));
                var label = new Label { ForeColor = Accent, Dock = DockStyle.Fill, Margin = Padding.Empty,
                    TextAlign = ContentAlignment.MiddleLeft, Font = new Font("Segoe UI", 9.5F) };
                toneValues[index] = label;
                panel.Controls.Add(label, 0, index);
                var slider = new TuningSlider { Minimum = -6, Maximum = 6, TickStyle = TickStyle.None,
                    TickFrequency = 3, Dock = DockStyle.Fill, BackColor = PanelColor,
                    AutoSize = false, Margin = Padding.Empty, AccessibleName = EqSettings.ToneNames[index] + " gain" };
                tones[index] = slider;
                BindSlider(slider);
                slider.AccessibleDescription = EqSettings.ToneDescriptions[index] + ". Double-click to reset to 0 dB.";
                panel.Controls.Add(slider, 1, index);
            }
            return panel;
        }

        private Button ActionButton(string text, Action action, bool primary = false)
        {
            var button = new ReadableButton { AutoSize = true, Height = 34, Text = text, FlatStyle = FlatStyle.Flat,
                UseVisualStyleBackColor = false, Margin = new Padding(0, 3, 8, 3), Tag = primary };
            StyleButton(button);
            button.EnabledChanged += delegate { StyleButton(button); };
            if (action != null) button.Click += delegate { action(); };
            return button;
        }

        private void StyleButton(Button button)
        {
            UiStyle.ApplyButton(button, skin, Equals(button.Tag, true));
        }

        private void LoadConfig()
        {
            EqSettings previous = config == null ? null : config.Settings;
            config = null;
            configError = null;
            try
            {
                string directory;
                string installed;
                using (var key = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\EqualizerAPO"))
                {
                    directory = key == null ? null : key.GetValue("ConfigPath") as string;
                    installed = key == null ? null : key.GetValue("InstallPath") as string;
                }
                apoDirectory = string.IsNullOrWhiteSpace(installed)
                    ? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "EqualizerAPO") : installed;
                CheckLimiterInstall();
                if (string.IsNullOrWhiteSpace(directory))
                    directory = Path.Combine(apoDirectory, "config");
                configPath = Path.Combine(directory, "config.txt");
                config = File.Exists(configPath) ? ApoConfig.Read(configPath) : null;
                status.Text = config == null
                    ? "Equalizer APO config is missing. Click Audio setup to install or recheck it."
                    : config.Settings == null
                        ? "Select your playback output and click Connect EQ."
                        : "Settings loaded. Use Signal check to verify audio processing.";
                if (config != null && config.Settings != null)
                {
                    EqSettings restored = config.Settings.Copy();
                    if (restored.SignalCheck > 0)
                    {
                        restored.SignalCheck = 0;
                        config = config.Write(configPath, UseInstalledLimiter(restored));
                        status.Text = "Restored your EQ after an interrupted audio check.";
                    }
                    else if (restored.Limiter && limiterUpdated && restored.LimiterRevision < 2)
                        config = config.Write(configPath, UseInstalledLimiter(restored));
                }
            }
            catch (Exception ex)
            {
                ShowProblem(ex);
                if (config == null) configError = status.Text;
                else if (config.Settings != null && config.Settings.SignalCheck != 0)
                {
                    // Preserve the real on-disk check state when restoration was denied.
                    dirty = true;
                    status.Text = "Audio check still active; restore failed. " + status.Text;
                }
            }

            if (!TuningHistory.SameTuning(previous, config == null ? null : config.Settings)) history.Clear();
            RefreshDevices();
            LoadTuning(config == null || config.Settings == null ? new EqSettings() : config.Settings);
            SyncControls();
            UpdateReadouts();
        }

        private void RefreshDevices()
        {
            bool wasUpdating = updating;
            updating = true;
            deviceRefreshPending = true;
            try
            {
                Endpoint current = devices.SelectedItem as Endpoint;
                Guid saved = config != null && config.Settings != null ? config.Settings.Device : Guid.Empty;
                var found = AudioEndpoints.List();
                Endpoint selected = DeviceRecovery.Preserve(current, saved, found);
                devices.BeginUpdate();
                try
                {
                    devices.Items.Clear();
                    foreach (Endpoint endpoint in found.OrderBy(item => item.Name)) devices.Items.Add(endpoint);
                    if (selected != null && !selected.Available) devices.Items.Add(selected);
                    if (selected != null) devices.SelectedItem = selected;
                }
                finally { devices.EndUpdate(); }
                if (current != null && selected != null && current.Available != selected.Available)
                    status.Text = selected.Available
                        ? "Output reconnected: " + selected.Name + ". Existing tuning retained."
                        : "Output disconnected. Tuning and selection retained; reconnect the same device.";

                // Reuse the existing Core Audio inventory, even if the phone dialog
                // is hidden or behind the main window. No extra watcher/polling loop.
                if (phoneSpeaker != null && !phoneSpeaker.IsDisposed) phoneSpeaker.RefreshOutputs(found);
                if (diagnosticsWindow != null && !diagnosticsWindow.IsDisposed) diagnosticsWindow.OnOutputsChanged(found);
                deviceRefreshPending = false;
            }
            catch (Exception ex) { ShowProblem(ex); }
            finally { updating = wasUpdating; SyncControls(); SelectMonitorOutput(); }
        }

        private void SelectMonitorOutput()
        {
            monitorTimer.Enabled = liveSpectrum.Checked;
            spectrumSource.Enabled = liveSpectrum.Checked;
            UpdatePlayback();
        }

        private void UpdatePlayback()
        {
            bool enabled = liveSpectrum.Checked;
            bool eqOnly = spectrumSource.SelectedIndex == 1;
            var phone = phoneSpeaker != null && !phoneSpeaker.IsDisposed ? phoneSpeaker.ActiveSpectrum : null;
            if (SpectrumRouting.UsePhone(enabled, eqOnly, phone))
            {
                bool switched = monitor.SelectPhone(phone);
                response.SetPlayback(monitor.Latest, "Waiting for PCM", "Phone stream", switched);
                return;
            }
            var target = devices.SelectedItem as Endpoint;
            string eqId = target != null && target.Available ? target.EndpointId : null;
            string defaultId = outputRecall.DefaultId;
            string id = SpectrumRouting.LocalEndpoint(enabled, eqOnly, defaultId, eqId);
            bool changed = monitor.Select(id);
            string source = enabled ? SpectrumRouting.LocalLabel(eqOnly, defaultId) : null;
            string fallback = !enabled ? "Live spectrum off" : id != null ? "Opening monitor" :
                target != null && !target.Available ? "Output disconnected" : "Select an output";
            response.SetPlayback(monitor.Latest, fallback, source, changed);
        }

        private string LimiterFolder()
        {
            return string.IsNullOrEmpty(apoDirectory) ? null : Path.Combine(apoDirectory, "VSTPlugins");
        }

        private void CheckLimiterInstall()
        {
            string folder = LimiterFolder();
            limiterUpdated = folder != null && File.Exists(Path.Combine(folder, LimiterTelemetry.UpdatedPluginFile));
            limiterInstalled = limiterUpdated || (folder != null && File.Exists(Path.Combine(folder, LimiterTelemetry.PluginFile)));
            effectsInstalled = folder != null && File.Exists(Path.Combine(folder, SpaceEffects.PluginFile));
            expandedEffectsInstalled = folder != null && File.Exists(Path.Combine(folder, SpaceEffects.ExpandedPluginFile));
        }

        private EqSettings UseInstalledLimiter(EqSettings settings)
        {
            var copy = settings.Copy();
            if (copy.Limiter && limiterInstalled)
                copy.LimiterRevision = limiterUpdated ? 2 : 1;
            return copy;
        }

        private void ToggleLimiter()
        {
            var target = devices.SelectedItem as Endpoint;
            EqSettings active = config == null ? null : config.Settings;
            if (target == null || !target.Available || active == null) return;

            CheckLimiterInstall();
            bool enable = !active.Limiter;
            if (enable && !limiterInstalled)
            {
                status.Text = "Install the limiter add-on under Audio setup.";
                UpdateLimiterMeter();
                return;
            }
            if (!Save(enable)) return;

            status.Text = enable ? "Limiter applied at −1 dBFS." : "Limiter disabled.";
        }

        private void UpdateLimiterMeter()
        {
            var target = devices.SelectedItem as Endpoint;
            EqSettings active = config == null ? null : config.Settings;
            bool applied = active != null && active.Limiter && !active.Bypass && active.SignalCheck == 0;
            bool testing = active != null && active.SignalCheck == 3;
            bool live = (testing || (applied && !bypass.Checked)) && limiterInstalled && target != null &&
                target.Available && active.Device == target.Id;
            if (live)
            {
                if (!limiterTimer.Enabled || limiterMeterDevice != target.Id ||
                    limiterMeterRevision != active.LimiterRevision || limiterMeterTesting != testing)
                {
                    limiterMeterDevice = target.Id;
                    limiterMeterRevision = active.LimiterRevision;
                    limiterMeterTesting = testing;
                    nextLimiterRead = Environment.TickCount;
                    reductionHoldUntil = nextLimiterRead;
                    displayedReduction = 0;
                    reductionMeter.Value = 0;
                    limiterStatus.Text = "Gain reduction · waiting for audio";
                    limiterTimer.Start();
                }
                return;
            }

            limiterTimer.Stop();
            reductionMeter.Value = 0;
            limiterStatus.Text = !limiterInstalled ? "Limiter add-on required" :
                active == null || !active.Limiter ? "Limiter off" :
                bypass.Checked ? "Limiter bypassed" : "Gain reduction · inactive";
        }

        private void ReadLimiterMeter()
        {
            int now = Environment.TickCount;
            if (unchecked(now - nextLimiterRead) < 0) return;

            double reduction;
            LimiterMeterState state = LimiterTelemetry.Read(limiterMeterDevice, limiterMeterRevision, out reduction);
            if (state != LimiterMeterState.Streaming)
            {
                displayedReduction = 0;
                reductionMeter.Value = 0;
                limiterStatus.Text = state == LimiterMeterState.Waiting ? "Limiter connected · waiting for samples" :
                    state == LimiterMeterState.Unreadable ? "Limiter meter access unavailable" : "No limiter meter connection";
                nextLimiterRead = unchecked(now + 270);
                return;
            }

            if (reduction >= displayedReduction)
            {
                displayedReduction = reduction;
                reductionHoldUntil = unchecked(now + 220);
            }
            else if (unchecked(now - reductionHoldUntil) >= 0)
                displayedReduction = Math.Max(reduction, displayedReduction - 0.65);

            reductionMeter.Value = LimiterTelemetry.MeterValue(displayedReduction);
            limiterStatus.Text = "Gain reduction  " + displayedReduction.ToString("0.0") + " dB" +
                (displayedReduction == 0 ? " · below ceiling" : string.Empty);
        }

        private void CheckDefaultOutput()
        {
            // Leave EQ and device selection alone while a modal test or menu owns the UI.
            if (!IsWindowEnabled(Handle) || devices.DroppedDown) return;
            try
            {
                if (outputWatcher == null) outputWatcher = new AudioEndpoints.Watcher();
                var events = outputWatcher.Events;
                bool topologyChanged = events.TakeChanges();
                if (!topologyChanged && outputRecall.PendingId == null && recallPoll-- > 0) return;
                recallPoll = 3;

                bool departed = events.DrainDeparted(outputRecall.DefaultId);
                string current = outputWatcher.GetDefaultId();
                if (outputRecall.Observe(current, departed)) recallRetries = 5;

                var selected = devices.SelectedItem as Endpoint;
                bool recovering = deviceRefreshPending || selected != null && !selected.Available ||
                    devices.Items.Count == 0 || (phoneSpeaker != null && !phoneSpeaker.IsDisposed && phoneSpeaker.NeedsOutputRefresh) ||
                    (diagnosticsWindow != null && !diagnosticsWindow.IsDisposed && diagnosticsWindow.NeedsOutputRefresh);
                if (topologyChanged || !outputWatcher.Registered || outputRecall.PendingId != null || recovering)
                    RefreshDevices();
                if (!deviceRefreshPending) ApplyRememberedDefault();
            }
            catch (Exception error)
            {
                deviceRefreshPending = true;
                outputRecall.Complete();
                if (outputWatcher != null)
                {
                    try { outputWatcher.Dispose(); } catch (Exception) { }
                    outputWatcher = null; // reopen the notification connection after an audio service restart
                }
                status.Text = "Windows output check failed; will retry. " + error.Message;
            }
        }

        private void ApplyRememberedDefault()
        {
            string pending = outputRecall.PendingId;
            if (pending == null) return;
            if (config == null || config.Settings == null)
            {
                outputRecall.Complete();
                return;
            }
            if (dirty)
            {
                if (!timer.Enabled) outputRecall.Complete();
                return;
            }

            Endpoint target = devices.Items.Cast<Endpoint>().FirstOrDefault(device =>
                device.Available && OutputRecall.SameEndpoint(device.EndpointId, pending));
            if (target == null)
            {
                if (--recallRetries <= 0) outputRecall.Complete();
                return;
            }

            outputRecall.Complete();
            OutputTuning tuning;
            if (!remembered.TryGetValue(target.Id, out tuning)) return;

            try
            {
                EqSettings previous = config.Settings;
                config = config.Write(configPath, UseInstalledLimiter(tuning.Settings));
                if (!TuningHistory.SameTuning(previous, config.Settings)) history.Clear();
                updating = true;
                try { devices.SelectedItem = target; }
                finally { updating = false; }
                LoadTuning(tuning.Settings);
                SelectMonitorOutput();
                SyncControls();
                status.Text = "Recalled " + tuning.Name + " for " + target.Name + ".";
            }
            catch (Exception error) { ShowProblem(error); }
        }

        private string ActiveTuningName(EqSettings settings, OutputTuning saved)
        {
            if (saved != null && OutputTuning.SameCurve(settings, saved.Settings)) return saved.Name;
            var selected = presetChoices.SelectedItem as TuningPreset;
            if (selected != null && OutputTuning.SameCurve(settings, selected.Settings)) return selected.ToString();
            var match = TuningPreset.BuiltIns.Concat(customPresets)
                .FirstOrDefault(preset => OutputTuning.SameCurve(settings, preset.Settings));
            return match == null ? "Custom tuning" : match.ToString();
        }

        private void UpdateOutputProfile()
        {
            Endpoint target = devices.SelectedItem as Endpoint;
            bool attached = config != null && config.Settings != null;
            OutputTuning saved = null;
            if (target != null) remembered.TryGetValue(target.Id, out saved);
            rememberOutput.Enabled = attached && target != null && target.Available;
            forgetOutput.Enabled = saved != null;
            if (target == null || !attached)
            {
                outputProfile.Text = saved == null ? "Connect EQ to remember tuning for this output." :
                    "Remembered: " + saved.Name + " · Connect EQ to restore";
                return;
            }

            EqSettings tuning = config.Settings;
            if (tuning.Device != target.Id)
            {
                outputProfile.Text = target.Name + "  ·  EQ has not been applied to this output";
                return;
            }
            string active = ActiveTuningName(tuning, saved);
            string recallStatus = saved == null ? "Auto recall off" :
                TuningHistory.SameTuning(tuning, saved.Settings)
                    ? "Remembered" : "Saved for recall: " + saved.Name;
            outputProfile.Text = "Tuning: " + active + "  ·  " + recallStatus;
        }

        private void RememberOutput()
        {
            var target = devices.SelectedItem as Endpoint;
            if (target == null || !target.Available || config == null || config.Settings == null) return;
            if ((dirty || config.Settings.Device != target.Id) && !Save()) return;
            try
            {
                EqSettings settings = CurrentSettings();
                OutputTuning previous;
                remembered.TryGetValue(target.Id, out previous);
                string name = ActiveTuningName(settings, previous);
                remembered = outputTunings.Remember(new OutputTuning(name, settings));
                UpdateOutputProfile();
                status.Text = "Will recall " + name + " when " + target.Name + " becomes the Windows default output.";
            }
            catch (Exception error) { status.Text = "Could not remember the output. " + error.Message; }
        }

        private void ForgetOutput()
        {
            var target = devices.SelectedItem as Endpoint;
            if (target == null) return;
            try
            {
                remembered = outputTunings.Forget(target.Id);
                UpdateOutputProfile();
                status.Text = "Automatic recall turned off for " + target.Name + ".";
            }
            catch (Exception error) { status.Text = "Could not forget the output. " + error.Message; }
        }

        private void SyncControls()
        {
            if (!layoutReady) return;
            bool attached = config != null && config.Settings != null;
            foreach (Control element in controls.Controls)
                element.Enabled = attached;
            foreach (TrackBar band in bands)
                band.Enabled = attached;
            foreach (TrackBar tone in tones)
                tone.Enabled = attached;
            trim.Enabled = attached;
            Endpoint target = devices.SelectedItem as Endpoint;
            connect.Enabled = config != null;
            connect.Text = attached ? "Disconnect EQ" : "Connect EQ";
            bypass.Enabled = attached;
            applyLimiter.Text = attached && config.Settings.Limiter ? "Disable limiter" : "Apply limiter";
            applyLimiter.Enabled = attached && target != null && target.Available &&
                (limiterInstalled || config.Settings.Limiter);
            signal.Enabled = attached && target != null && target.Available;
            var preset = presetChoices.SelectedItem as TuningPreset;
            presetCategories.Enabled = true;
            presetChoices.Enabled = presetChoices.Items.Count > 0;
            applyPreset.Enabled = attached && preset != null;
            UpdateUndo();
            UpdateEffects();
            UpdateChannels();
            deleteProfile.Enabled = attached && preset != null && preset.Custom;
            presetDescription.Text = preset != null ? preset.Description : "Use Save profile to add your own tuning here.";
            UpdateRouteStatus();
            UpdateOutputProfile();
            UpdateLimiterMeter();
            UpdateTrayTooltip();
        }

        private void UpdateChannels()
        {
            var target = devices.SelectedItem as Endpoint;
            bool attached = config != null && config.Settings != null;
            balance.Enabled = monoAudio.Enabled = attached && target != null && target.Available;
            balanceReadout.Text = "Balance  ·  L " + StereoChannels.LeftPercent(balance.Value) + "%  /  R " +
                StereoChannels.RightPercent(balance.Value) + "%";
            channelHint.Text = !attached ? "Connect EQ" :
                bypass.Checked ? "Stereo only · EQ bypassed" : "Stereo only";
        }

        private bool SpaceModeAvailable(SpaceMode mode)
        {
            return mode == SpaceMode.Off || (SpaceEffects.IsExpanded(mode) ? expandedEffectsInstalled : effectsInstalled);
        }

        private void UpdateEffects()
        {
            if (effectsSetup == null) return;
            bool attached = config != null && config.Settings != null;
            var mode = (SpaceMode)Math.Max(0, effectChoices.SelectedIndex);
            // Let a user turn off a saved effect even after removing its plug-in.
            effectChoices.Enabled = attached && (effectsInstalled || expandedEffectsInstalled || mode != SpaceMode.Off);
            effectAmount.Enabled = attached && mode != SpaceMode.Off && SpaceModeAvailable(mode);
            effectsSetup.Visible = !effectsInstalled || !expandedEffectsInstalled;
            effectReadout.Text = !SpaceModeAvailable(mode) || (!effectsInstalled && !expandedEffectsInstalled)
                ? "Add-on required" : "Amount " + effectAmount.Value + "%";
        }

        private void OpenEffectsSetup()
        {
            CheckLimiterInstall();
            UpdateEffects();
            if (effectsInstalled && expandedEffectsInstalled)
            {
                status.Text = "All seven sound effects are available.";
                return;
            }

            string folder = LimiterFolder();
            string instruction = string.IsNullOrEmpty(folder)
                ? "Use Audio setup to install Equalizer APO and connect your playback output."
                : "Keep SBABSpace.dll for Echo, Hallway and Amphitheater.\n" +
                    "Use SBABSpace19.dll for the four expanded effects. Copy both DLLs from Effects_Addon in the portable package into:\n\n" + folder +
                    "\n\nCreate VSTPlugins if necessary. Press Recheck in Audio setup, or reopen Setup here after copying.";
            MessageBox.Show(this, instruction, "Effects setup", MessageBoxButtons.OK, MessageBoxIcon.Information);
        }

        private void UpdateRouteStatus()
        {
            Endpoint target = devices.SelectedItem as Endpoint;
            EqSettings active = config == null ? null : config.Settings;
            bool online = target != null && target.Available && active != null && active.Device == target.Id;
            routeStatus.Text = config == null ? "SETUP NEEDED" : target == null ? "SELECT OUTPUT" :
                !target.Available ? "OUTPUT OFFLINE" : active == null || !online ? "EQ DISCONNECTED" :
                active.SignalCheck > 0 ? "AUDIO CHECK" : active.Bypass ? "EQ BYPASSED" : "EQ ON";
            routeStatus.ForeColor = online && !active.Bypass ? Accent : Muted;
        }

        private void UpdateReadouts()
        {
            if (!layoutReady || bands.Any(control => control == null) || gains.Any(label => label == null) ||
                tones.Any(control => control == null) || toneValues.Any(label => label == null))
                return;
            for (int index = 0; index < bands.Length; index++)
                gains[index].Text = bands[index].Value.ToString("+0;-0;0") + " dB";
            for (int index = 0; index < tones.Length; index++)
                toneValues[index].Text = EqSettings.ToneNames[index] + "  " + tones[index].Value.ToString("+0;-0;0") + " dB";
            EqSettings tuning = CurrentSettings();
            preamp.Text = bypass.Checked ? "Preamp bypassed" : "Preamp " + tuning.Preamp + " dB";
            response.SetCurve(tuning.EffectiveBands, tuning.Bypass, config != null && config.Settings != null);
            UpdateEffects();
            UpdateChannels();
            if (!updating) UpdateOutputProfile();
        }

        protected override bool ProcessCmdKey(ref Message message, Keys keyData)
        {
            if (keyData == Keys.F1)
            {
                OpenHelp();
                return true;
            }
            if (keyData == (Keys.Control | Keys.Z) && undo.Enabled)
            {
                UndoTuning();
                return true;
            }
            return base.ProcessCmdKey(ref message, keyData);
        }

        private void BindSlider(TuningSlider slider)
        {
            slider.AccessibleDescription = "Double-click to reset to zero decibels.";
            slider.ValueChanged += delegate { UpdateReadouts(); Changed(); };
            slider.EditStarted += joinPrevious =>
            {
                if (dirty && timer.Enabled) Save();
                if (!joinPrevious || lastSlider != slider) nextGesture++;
                lastSlider = slider;
                sliderGesture = nextGesture;
            };
            slider.EditEnded += delegate
            {
                if (dirty && timer.Enabled) Save();
                sliderGesture = 0;
            };
        }

        private void UpdateUndo()
        {
            var target = devices.SelectedItem as Endpoint;
            EqSettings active = config == null ? null : config.Settings;
            undo.Enabled = target != null && target.Available && active != null &&
                active.Device == target.Id && active.SignalCheck == 0 && (dirty || history.Peek(target.Id) != null);
        }

        private void UndoTuning()
        {
            if (!undo.Enabled) return;
            if (dirty && !Save()) return;
            var target = devices.SelectedItem as Endpoint;
            EqSettings previous = history.Peek(target.Id);
            if (previous == null) return;

            try
            {
                config = config.Write(configPath, previous);
                history.RemoveLast();
                lastSlider = null;
                sliderGesture = 0;
                LoadTuning(previous);
                SyncControls();
                status.Text = "Undid the last tuning change for " + target.Name + ".";
            }
            catch (Exception error) { ShowProblem(error); }
        }

        private void Changed()
        {
            if (updating || config == null || config.Settings == null || devices.SelectedItem == null)
                return;
            dirty = true;
            timer.Stop();
            timer.Start();
            UpdateUndo();
        }

        private EqSettings CurrentSettings()
        {
            var target = devices.SelectedItem as Endpoint;
            return new EqSettings
            {
                Device = target == null ? Guid.Empty : target.Id,
                Bypass = bypass.Checked,
                Trim = (int)trim.Value,
                Bands = bands.Select(band => band.Value).ToArray(),
                Tones = tones.Select(tone => tone.Value).ToArray(),
                Limiter = config != null && config.Settings != null && config.Settings.Limiter,
                LimiterRevision = limiterUpdated ? 2 : 1,
                Space = (SpaceMode)Math.Max(0, effectChoices.SelectedIndex),
                SpaceAmount = effectAmount.Value,
                Balance = balance.Value,
                Mono = monoAudio.Checked
            };
        }

        private void LoadTuning(EqSettings settings, bool enable = false)
        {
            updating = true;
            try
            {
                for (int index = 0; index < bands.Length; index++)
                    bands[index].Value = settings.Bands[index];
                for (int index = 0; index < tones.Length; index++)
                    tones[index].Value = settings.Tones[index];
                trim.Value = settings.Trim;
                bypass.Checked = !enable && settings.Bypass;
                if (!enable)
                {
                    effectChoices.SelectedIndex = (int)settings.Space;
                    effectAmount.Value = settings.SpaceAmount;
                    balance.Value = settings.Balance;
                    monoAudio.Checked = settings.Mono;
                }
            }
            finally { updating = false; }
            UpdateReadouts();
            UpdateLimiterMeter();
        }

        private bool Save(bool? limiterEnabled = null, bool? bypassEnabled = null)
        {
            timer.Stop();
            Endpoint endpoint = devices.SelectedItem as Endpoint;
            if (config == null || config.Settings == null || endpoint == null)
            {
                status.Text = "Select the EQ target before saving.";
                return false;
            }

            dirty = true;
            try
            {
                EqSettings settings = CurrentSettings();
                if (bypassEnabled.HasValue) settings.Bypass = bypassEnabled.Value;
                if (limiterEnabled.HasValue) settings.Limiter = limiterEnabled.Value;
                if (limiterEnabled == true) settings.Bypass = false;
                EqSettings before = config.Settings;
                config = config.Write(configPath, settings);
                history.Record(before, settings, sliderGesture);
                dirty = false;
                if (bypass.Checked != settings.Bypass)
                {
                    updating = true;
                    try { bypass.Checked = settings.Bypass; }
                    finally { updating = false; }
                    UpdateReadouts();
                }
                SyncControls();
                status.Text = (settings.Bypass ? "SBAB bypass saved" : "EQ settings saved") + " for " + endpoint.Name + ".";
                return true;
            }
            catch (Exception ex) { ShowProblem(ex); return false; }
        }

        private void ConnectOrDetach()
        {
            timer.Stop();
            try
            {
                if (config.Settings != null)
                {
                    config = config.Write(configPath, null);
                    history.Clear();
                    dirty = false;
                    status.Text = "SBAB controls removed from the Equalizer APO config.";
                }
                else
                {
                    Endpoint endpoint = devices.SelectedItem as Endpoint;
                    if (endpoint == null || !endpoint.Available)
                    {
                        status.Text = "Select an available playback output first.";
                        return;
                    }
                    OutputTuning saved;
                    bool restore = remembered.TryGetValue(endpoint.Id, out saved);
                    config = config.Write(configPath, restore ? UseInstalledLimiter(saved.Settings) : new EqSettings { Device = endpoint.Id });
                    history.Clear();
                    LoadTuning(config.Settings);
                    status.Text = restore ? "Restored " + saved.Name + " for " + endpoint.Name + "." :
                        "Connected in bypass. Play audio, then click Signal check.";
                }
                SyncControls();
                UpdateReadouts();
            }
            catch (Exception ex) { ShowProblem(ex); }
        }

        private void OpenSound()
        {
            try { System.Diagnostics.Process.Start("ms-settings:sound"); }
            catch (Exception ex) { ShowProblem(ex); }
        }

        private void OpenSetup()
        {
            using (var dialog = NewDialog("Audio setup", 760, 655))
            using (var testTimer = new System.Windows.Forms.Timer { Interval = 8000 })
            {
                EqSettings beforeCheck = null;
                double peakReduction = 0;
                var panel = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 4, Padding = new Padding(14) };
                foreach (int height in new[] { 120, 201, 194 })
                    panel.RowStyles.Add(new RowStyle(SizeType.Absolute, height));
                panel.RowStyles.Add(new RowStyle(SizeType.Percent, 100));

                var apoDetails = SetupLabel(40);
                var apoCard = SetupCard("Equalizer APO", apoDetails);
                var getApo = ActionButton("Get Equalizer APO", () => OpenLink(ApoDownload, dialog));
                var deviceSelector = ActionButton("Device Selector", () => OpenDeviceSelector(dialog));
                apoCard.Controls.Add(getApo);
                apoCard.Controls.Add(deviceSelector);
                panel.Controls.Add(apoCard, 0, 0);

                var outputDetails = SetupLabel(41);
                var defaults = SetupLabel(37);
                var outputCard = SetupCard("Playback output", outputDetails);
                outputCard.Controls.Add(defaults);
                outputCard.SetFlowBreak(defaults, true);
                var targetChoices = new ComboBox { Width = 430, AccessibleName = "EQ target" };
                StyleList(targetChoices);
                targetChoices.Dock = DockStyle.None;
                outputCard.Controls.Add(targetChoices);
                outputCard.SetFlowBreak(targetChoices, true);
                var windowsSound = ActionButton("Windows Sound", OpenSound);
                var attach = ActionButton("Connect EQ", ConnectOrDetach);
                var checkSignal = ActionButton("Signal check", () => SignalCheck(dialog));
                outputCard.Controls.Add(windowsSound);
                outputCard.Controls.Add(attach);
                outputCard.Controls.Add(checkSignal);
                panel.Controls.Add(outputCard, 0, 1);

                var limiterDetails = SetupLabel(39);
                var folderDetails = SetupLabel(36);
                var limiterCard = SetupCard("Limiter", limiterDetails);
                limiterCard.Controls.Add(folderDetails);
                limiterCard.SetFlowBreak(folderDetails, true);
                var addonFiles = ActionButton("Open add-on files", () => OpenLimiterFolder(dialog, true));
                var vstFolder = ActionButton("Open VSTPlugins", () => OpenLimiterFolder(dialog, false));
                var setLimiter = ActionButton("Apply limiter", ToggleLimiter, true);
                var checkMeter = ActionButton("Check meter", null);
                limiterCard.Controls.Add(addonFiles);
                limiterCard.Controls.Add(vstFolder);
                limiterCard.Controls.Add(setLimiter);
                limiterCard.Controls.Add(checkMeter);
                limiterCard.SetFlowBreak(checkMeter, true);
                var checkResult = SetupLabel(29);
                limiterCard.Controls.Add(checkResult);
                panel.Controls.Add(limiterCard, 0, 2);

                var footer = new FlowLayoutPanel { Dock = DockStyle.Fill, Margin = Padding.Empty };
                var setupStatus = SetupLabel(42);
                var recheck = ActionButton("Recheck", () =>
                {
                    if (!dirty || Save()) LoadConfig();
                });
                var done = ActionButton("Done", dialog.Close);
                footer.Controls.Add(recheck);
                footer.Controls.Add(done);
                footer.SetFlowBreak(done, true);
                footer.Controls.Add(setupStatus);
                panel.Controls.Add(footer, 0, 3);
                dialog.CancelButton = done;

                bool fillingChoices = false;
                Action refreshStatus = () =>
                {
                    CheckLimiterInstall();
                    string defaultId = null;
                    bool defaultKnown = false;
                    try
                    {
                        if (outputWatcher == null) outputWatcher = new AudioEndpoints.Watcher();
                        defaultId = outputWatcher.GetDefaultId();
                        defaultKnown = true;
                    }
                    catch (COMException) { }
                    var endpoints = devices.Items.Cast<Endpoint>().ToArray();
                    var target = devices.SelectedItem as Endpoint;
                    Endpoint defaultDevice = endpoints.FirstOrDefault(item => item.Available &&
                        OutputRecall.SameEndpoint(item.EndpointId, defaultId));
                    Guid attached = config != null && config.Settings != null ? config.Settings.Device : Guid.Empty;
                    bool limiterActive = attached != Guid.Empty && config.Settings.Limiter;
                    var details = new AudioSetupStatus(config != null, configError, attached, target, defaultKnown,
                        defaultId, defaultDevice == null ? null : defaultDevice.Name, limiterInstalled, limiterUpdated, limiterActive);

                    apoDetails.Text = details.Apo;
                    outputDetails.Text = details.Output;
                    defaults.Text = details.WindowsOutput;
                    limiterDetails.Text = details.Limiter;
                    folderDetails.Text = LimiterFolder() ?? "Install Equalizer APO to find the add-on folder.";
                    vstFolder.Enabled = LimiterFolder() != null;
                    bool testing = beforeCheck != null;
                    attach.Enabled = !testing && details.CanConnect;
                    checkSignal.Enabled = !testing && details.CanCheckSignal;
                    targetChoices.Enabled = !testing;
                    windowsSound.Enabled = !testing;
                    recheck.Enabled = !testing;
                    setLimiter.Text = limiterActive ? "Disable limiter" : "Apply limiter";
                    setLimiter.Enabled = !testing && details.CanApplyLimiter;
                    checkMeter.Text = testing ? "Stop check" : "Check meter";
                    checkMeter.Enabled = testing || (details.CanCheckSignal && limiterUpdated);
                    setupStatus.Text = status.Text;

                    fillingChoices = true;
                    targetChoices.BeginUpdate();
                    try
                    {
                        targetChoices.Items.Clear();
                        targetChoices.Items.AddRange(endpoints);
                        targetChoices.SelectedItem = target;
                    }
                    finally { targetChoices.EndUpdate(); fillingChoices = false; }
                    SyncControls();
                };

                Action restoreAfterCheck = () =>
                {
                    if (beforeCheck == null) return;
                    testTimer.Stop();
                    EqSettings original = beforeCheck;
                    beforeCheck = null;
                    try
                    {
                        config = config.Write(configPath, original);
                        status.Text = "Meter check ended. Previous audio settings restored.";
                        checkResult.Text = peakReduction > 0
                            ? "Check peak · " + peakReduction.ToString("0.0") + " dB of gain reduction"
                            : "Check peak · No reduction detected. Check playback on the selected output.";
                    }
                    catch (Exception error) { dirty = true; ShowProblem(error); }
                    refreshStatus();
                };

                EventHandler showCheckReading = delegate
                {
                    if (beforeCheck == null) return;
                    peakReduction = Math.Max(peakReduction, displayedReduction);
                    checkResult.Text = "−24 dBFS check · " + limiterStatus.Text;
                };
                checkMeter.Click += delegate
                {
                    if (beforeCheck != null) { restoreAfterCheck(); return; }
                    if (dirty && !Save()) { refreshStatus(); return; }
                    EqSettings original = config.Settings;
                    EqSettings test = CurrentSettings();
                    test.SignalCheck = 3;
                    test.LimiterRevision = 2;
                    try { config = config.Write(configPath, test); }
                    catch (Exception error) { ShowProblem(error); refreshStatus(); return; }
                    beforeCheck = original;
                    peakReduction = displayedReduction = 0;
                    status.Text = "Keep playback running. The meter check restores your sound after 8 seconds.";
                    checkResult.Text = "−24 dBFS check · Waiting for audio";
                    testTimer.Start();
                    refreshStatus();
                };
                testTimer.Tick += delegate { restoreAfterCheck(); };
                dialog.FormClosing += delegate { restoreAfterCheck(); };
                targetChoices.SelectionChangeCommitted += delegate
                {
                    if (fillingChoices || targetChoices.SelectedItem == null) return;
                    devices.SelectedItem = targetChoices.SelectedItem;
                    if (dirty) Save();
                    refreshStatus();
                };
                attach.Click += delegate { refreshStatus(); };
                checkSignal.Click += delegate { refreshStatus(); };
                setLimiter.Click += delegate { refreshStatus(); };
                recheck.Click += delegate { refreshStatus(); };
                dialog.Activated += delegate { refreshStatus(); };
                dialog.Controls.Add(panel);
                refreshStatus();
                limiterStatus.TextChanged += showCheckReading;
                try { dialog.ShowDialog(this); }
                finally
                {
                    limiterStatus.TextChanged -= showCheckReading;
                    restoreAfterCheck();
                }
            }
        }

        private Label SetupLabel(int height)
        {
            return new Label { Width = 691, Height = height, ForeColor = Muted, Margin = Padding.Empty };
        }

        private FlowLayoutPanel SetupCard(string title, Label details)
        {
            var panel = new FlowLayoutPanel { Dock = DockStyle.Fill, Padding = new Padding(10, 7, 10, 0),
                BackColor = PanelColor, Margin = new Padding(0, 0, 0, 7) };
            var heading = SetupLabel(23);
            heading.Text = title;
            heading.ForeColor = Accent;
            panel.Controls.Add(heading);
            panel.SetFlowBreak(heading, true);
            panel.Controls.Add(details);
            panel.SetFlowBreak(details, true);
            return panel;
        }

        private void OpenLimiterFolder(IWin32Window owner, bool source)
        {
            string folder = source ? Path.Combine(Application.StartupPath, "Limiter_Addon") : LimiterFolder();
            if (folder != null && Directory.Exists(folder))
                OpenLink(folder, owner);
            else if (!source && Directory.Exists(apoDirectory))
                OpenLink(apoDirectory, owner);
            else
                MessageBox.Show(owner, source ? "Extract the full portable ZIP to use the Limiter_Addon folder." :
                    "Install Equalizer APO, then click Recheck.", "Audio setup", MessageBoxButtons.OK, MessageBoxIcon.Information);
        }

        private void OpenDeviceSelector(IWin32Window owner)
        {
            string path = string.IsNullOrEmpty(apoDirectory) ? null : Path.Combine(apoDirectory, "DeviceSelector.exe");
            if (!File.Exists(path))
            {
                MessageBox.Show(owner, "Open Equalizer APO Device Selector from the Windows Start menu, or install Equalizer APO first.",
                    "Audio setup", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }
            OpenLink(path, owner);
        }

        private static void OpenLink(string target, IWin32Window owner)
        {
            try { System.Diagnostics.Process.Start(target); }
            catch (Exception error)
            {
                MessageBox.Show(owner, error.Message, "Audio setup", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
        }

        private void SignalCheck(IWin32Window owner)
        {
            var target = devices.SelectedItem as Endpoint;
            if (target == null || !target.Available || config == null || config.Settings == null) return;
            if ((dirty || config.Settings.Device != target.Id) && !Save()) return;
            EqSettings before = CurrentSettings();
            EqSettings test = CurrentSettings();
            test.SignalCheck = 1;
            try { config = config.Write(configPath, test); }
            catch (Exception error) { ShowProblem(error); return; }
            UpdateLimiterMeter();

            try
            {
                using (var dialog = NewDialog("Signal check", 480, 160))
                {
                    var layout = new FlowLayoutPanel { Dock = DockStyle.Fill, Padding = new Padding(12) };
                    var instructions = new Label
                    {
                        Text = "Keep music playing through the selected output. Switch between flat and −12 dB to confirm the change.",
                        Width = 440, Height = 48, ForeColor = Ink
                    };
                    var level = new Label { Text = "Reduced  −12 dB", AutoSize = true, ForeColor = Accent, Margin = new Padding(8, 12, 0, 0) };
                    layout.Controls.Add(instructions);
                    layout.SetFlowBreak(instructions, true);
                    layout.Controls.Add(ActionButton("Switch level", () =>
                    {
                        int previous = test.SignalCheck;
                        test.SignalCheck = previous == 1 ? 2 : 1;
                        try
                        {
                            config = config.Write(configPath, test);
                            level.Text = test.SignalCheck == 1 ? "Reduced  −12 dB" : "Flat  0 dB";
                        }
                        catch (Exception error)
                        {
                            test.SignalCheck = previous;
                            MessageBox.Show(dialog, error.Message, "Signal check", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                        }
                    }));
                    var done = ActionButton("Restore EQ", dialog.Close);
                    dialog.CancelButton = done;
                    layout.Controls.Add(done);
                    layout.Controls.Add(level);
                    dialog.Controls.Add(layout);
                    dialog.ShowDialog(owner);
                }
            }
            finally
            {
                try
                {
                    config = config.Write(configPath, before);
                    UpdateLimiterMeter();
                    status.Text = "Signal check ended. Previous EQ and bypass restored.";
                }
                catch (Exception error)
                {
                    dirty = true;
                    ShowProblem(error);
                }
            }
        }

        private void ReloadProfiles(string preferred)
        {
            try { customPresets = profiles.Read().ToArray(); }
            catch (Exception error) { status.Text = "Custom profiles could not be loaded. " + error.Message; }

            if (preferred != null)
                presetCategories.SelectedIndex = (int)PresetCategory.Custom;
            ShowPresets(preferred);
        }

        private void ShowPresets(string preferred)
        {
            var category = (PresetCategory)presetCategories.SelectedIndex;
            TuningPreset[] available = TuningPreset.BuiltIns.Concat(customPresets)
                .Where(preset => category == PresetCategory.All || preset.Category == category).ToArray();
            presetChoices.BeginUpdate();
            try
            {
                presetChoices.Items.Clear();
                presetChoices.Items.AddRange(available);
                presetChoices.SelectedItem = available.FirstOrDefault(preset => preset.Custom && Profiles.SameName(preset.Name, preferred))
                    ?? available.FirstOrDefault();
            }
            finally { presetChoices.EndUpdate(); }
            SyncControls();
        }

        private void ApplyPreset()
        {
            ApplyPreset(presetChoices.SelectedItem as TuningPreset);
        }

        private bool ApplyPreset(TuningPreset preset)
        {
            if (preset == null || (dirty && !Save())) return false;
            LoadTuning(preset.Settings, true);
            if (!Save()) return false;
            status.Text = "Applied " + preset + ".";
            return true;
        }

        private void SaveProfile()
        {
            using (var dialog = NewDialog("Save profile", 390, 110))
            {
                var layout = new FlowLayoutPanel { Dock = DockStyle.Fill, Padding = new Padding(10) };
                var selected = presetChoices.SelectedItem as TuningPreset;
                var input = new TextBox
                {
                    Width = 350, MaxLength = 40, AccessibleName = "Profile name", BackColor = PanelColor, ForeColor = Ink,
                    Text = selected != null && selected.Custom ? selected.Name : string.Empty
                };
                layout.Controls.Add(input);
                layout.SetFlowBreak(input, true);
                var save = ActionButton("Save", () =>
                {
                    string name = input.Text.Trim();
                    try
                    {
                        Profiles.ValidateName(name);
                        if (profiles.Read().Any(preset => Profiles.SameName(preset.Name, name)) &&
                            MessageBox.Show(dialog, "Replace the profile “" + name + "”?", "Save profile", MessageBoxButtons.YesNo,
                                MessageBoxIcon.Question, MessageBoxDefaultButton.Button2) != DialogResult.Yes) return;
                        profiles.Save(name, CurrentSettings());
                        ReloadProfiles(name);
                        status.Text = "Saved profile “" + name + "”.";
                        dialog.Close();
                    }
                    catch (Exception error)
                    {
                        MessageBox.Show(dialog, error.Message, "Save profile", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    }
                });
                var cancel = ActionButton("Cancel", dialog.Close);
                dialog.AcceptButton = save;
                dialog.CancelButton = cancel;
                layout.Controls.Add(save);
                layout.Controls.Add(cancel);
                dialog.Controls.Add(layout);
                input.SelectAll();
                dialog.ShowDialog(this);
            }
        }

        private void DeleteProfile()
        {
            var preset = presetChoices.SelectedItem as TuningPreset;
            if (preset == null || !preset.Custom) return;
            if (MessageBox.Show(this, "Delete the profile “" + preset.Name + "”?", "Custom profiles", MessageBoxButtons.YesNo,
                MessageBoxIcon.Question, MessageBoxDefaultButton.Button2) != DialogResult.Yes) return;
            try
            {
                profiles.Delete(preset.Name);
                ReloadProfiles(null);
                status.Text = "Deleted profile “" + preset.Name + "”.";
            }
            catch (Exception error) { status.Text = error.Message; }
        }

        private Form NewDialog(string title, int width, int height)
        {
            return new Form
            {
                Text = title, Font = Font, BackColor = BackColor, ForeColor = Ink, AutoScaleMode = AutoScaleMode.Font,
                ClientSize = new Size(width, height), StartPosition = FormStartPosition.CenterParent,
                FormBorderStyle = FormBorderStyle.FixedDialog, MaximizeBox = false, MinimizeBox = false, ShowInTaskbar = false
            };
        }

        private void SaveScreenshot()
        {
            try
            {
                using (var snapshot = new Bitmap(ClientSize.Width, ClientSize.Height, PixelFormat.Format24bppRgb))
                {
                    bool captured;
                    using (Graphics canvas = Graphics.FromImage(snapshot))
                    {
                        IntPtr deviceContext = canvas.GetHdc();
                        try { captured = PrintWindow(Handle, deviceContext, PrintClientOnly | PrintFullContent); }
                        finally { canvas.ReleaseHdc(deviceContext); }
                    }
                    if (!captured)
                        DrawToBitmap(snapshot, ClientRectangle);

                    using (var dialog = new SaveFileDialog
                    {
                        Title = "Save SB Audio Buff screenshot",
                        Filter = "PNG image (*.png)|*.png",
                        DefaultExt = "png",
                        AddExtension = true,
                        InitialDirectory = Environment.GetFolderPath(Environment.SpecialFolder.MyPictures),
                        FileName = "SBAB_1.0.0_" + DateTime.Now.ToString("yyyyMMdd_HHmmss", System.Globalization.CultureInfo.InvariantCulture) + ".png"
                    })
                    {
                        if (dialog.ShowDialog(this) != DialogResult.OK)
                            return;

                        snapshot.Save(dialog.FileName, ImageFormat.Png);
                        status.Text = "Screenshot saved to " + dialog.FileName;
                    }
                }
            }
            catch (Exception ex)
            {
                status.Text = "Screenshot could not be saved. " + ex.Message;
            }
        }

        private void ShowProblem(Exception error)
        {
            status.Text = error is UnauthorizedAccessException
                ? "Windows denied access to the APO config. Close SBAB and reopen it with Run as administrator."
                : error.Message;
        }
    }
}
