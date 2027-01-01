using System;
using System.Drawing;
using System.Collections.Generic;
using System.Diagnostics;
using System.Threading;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Linq;
using System.Windows.Forms;

namespace SBAB
{
    internal static class UiSmokeTest
    {
        [STAThread]
        private static int Main()
        {
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);

            try
            {
                VerifySkinPreferences();
                using (var host = new Form { Text = "SBAB limiter row smoke test", Font = new Font("Segoe UI", 10F),
                    ClientSize = new Size(952, 46), AutoScaleMode = AutoScaleMode.Font })
                using (var row = new FlowLayoutPanel { Dock = DockStyle.Fill, Margin = Padding.Empty, WrapContents = false })
                using (var button = new ReadableButton())
                using (var meter = new ReductionBar())
                using (var readout = new Label())
                {
                    // Use the same neighboring controls, sizing and flow-layout helper as MainForm.
                    row.Controls.Add(new CheckBox { Text = "Bypass EQ", AutoSize = true, Margin = new Padding(0, 9, 10, 0) });
                    row.Controls.Add(new CheckBox { Text = "Live spectrum", AutoSize = true, Margin = new Padding(0, 9, 8, 0), Checked = true });
                    var source = new ComboBox { Width = 118, DropDownStyle = ComboBoxStyle.DropDownList, Margin = new Padding(0, 7, 8, 0) };
                    source.Items.Add("Auto source");
                    source.SelectedIndex = 0;
                    row.Controls.Add(source);
                    UiStyle.AppendLimiterControls(row, button, meter, readout, Skin.Choices[0]);
                    host.Controls.Add(row);
                    host.Show();
                    int clicks = 0;
                    button.Click += delegate { clicks++; };

                    foreach (Skin skin in Skin.Choices)
                    {
                        row.BackColor = skin.Panel;
                        readout.BackColor = skin.Panel;
                        readout.ForeColor = skin.Muted;
                        meter.BackColor = skin.Border;
                        meter.ForeColor = skin.Accent;
                        foreach (bool enabled in new[] { true, false })
                        foreach (string caption in new[] { "Apply limiter", "Disable limiter" })
                        {
                            button.Enabled = enabled;
                            button.Text = caption;
                            readout.Text = caption == "Apply limiter" ? "Limiter off" : "Limiter connected · waiting for samples";
                            UiStyle.ApplyButton(button, skin, true);
                            row.PerformLayout();
                            host.Refresh();
                            Application.DoEvents();
                            foreach (Control child in new Control[] {button, meter, readout})
                            {
                                if (!row.ClientRectangle.Contains(child.Bounds))
                                    throw new InvalidOperationException("Limiter control is clipped: " + child.Text + " " + child.Bounds);
                            }
                            VerifyCaption(button, skin.Name);
                            VerifyCaption(readout, skin.Name);
                        }
                    }
                    button.Enabled = true;
                    button.PerformClick();
                    if (clicks != 1) throw new InvalidOperationException("Button click was not retained.");
                    host.Close();
                }

                using (var guide = new HelpWindow(Skin.Choices[0], SystemIcons.Application))
                {
                    guide.Show();
                    Application.DoEvents();
                    var grid = guide.Controls.OfType<TableLayoutPanel>().Single();
                    var topics = grid.Controls.OfType<ListBox>().Single();
                    var article = grid.Controls.OfType<RichTextBox>().Single();
                    if (topics.Items.Count != 19 || !article.ReadOnly)
                        throw new InvalidOperationException("Help topics or read-only setting missing.");
                    for (int index = 0; index < topics.Items.Count; index++)
                    {
                        topics.SelectedIndex = index;
                        if (article.Text.Length < 100)
                            throw new InvalidOperationException("Missing article: " + topics.Items[index]);
                    }
                    foreach (var topic in new[]
                    {
                        new[] { "Phone devices and reconnect", "Connected devices", "Disconnect selected", "47851", "Network Good/Fair/Poor" },
                        new[] { "Phone sync and remote", "Synchronized · 600 ms", "Sync delay adjustment", "Allow phone remote control" },
                        new[] { "Phone auto-start", "Start saved server with SBAB", "Private network", "Start with Windows" }
                    })
                    {
                        topics.SelectedItem = topic[0];
                        if (topics.SelectedItem == null || topic.Skip(1).Any(term => !article.Text.Contains(term)))
                            throw new InvalidOperationException("Phone help topic is incomplete: " + topic[0]);
                    }
                    foreach (var topic in new[]
                    {
                        new[] { "License and notices", "APPLICATION LICENSE — GPL-2.0-or-later", "DISCLAIMER.txt" },
                        new[] { "Third-party notices", "Javier Serrano Polo", "PhonePeakLimiter.cs" },
                        new[] { "Privacy policy", "unencrypted HTTP", "phone-autostart.txt", "browser site storage", "developer analytics" },
                        new[] { "Warranty and safe use", "as is", "Wi-Fi", "critical system", "applicable law" },
                        new[] { "GNU GPL v2 text", "GNU GENERAL PUBLIC LICENSE", "NO WARRANTY" }
                    })
                    {
                        topics.SelectedItem = topic[0];
                        if (topics.SelectedItem == null || topic.Skip(1).Any(term => article.Text.IndexOf(term, StringComparison.OrdinalIgnoreCase) < 0))
                            throw new InvalidOperationException("Legal help topic is incomplete: " + topic[0]);
                    }
                    foreach (Skin skin in Skin.Choices)
                    {
                        guide.ApplySkin(skin);
                        if (article.ForeColor != skin.Text || article.BackColor != skin.Plot)
                            throw new InvalidOperationException("Guide skin did not update.");
                    }
                    guide.Close();
                }
                VerifyAbout();
                VerifyPhoneCardLayout();
                VerifyBackgroundPhone();
                VerifySignalDiagnostics();
                VerifyNano();
                Console.WriteLine("PASS: limiter flow row, Help, About, phone card dock layout and background phone, all skins, Nano controls with fake mixer, and diagnostic signal controls with simulated phone PCM.");
                return 0;
            }
            catch (Exception error)
            {
                Console.Error.WriteLine(error);
                return 1;
            }
        }
        private static IEnumerable<Control> Descendants(Control parent)
        {
            foreach (Control child in parent.Controls)
            {
                yield return child;
                foreach (Control nested in Descendants(child)) yield return nested;
            }
        }

        private static void WaitFor(Func<bool> condition, string error)
        {
            var clock = Stopwatch.StartNew();
            while (!condition() && clock.ElapsedMilliseconds < 2000)
            {
                Thread.Sleep(20);
                Application.DoEvents();
            }
            if (!condition()) throw new InvalidOperationException(error);
        }

        // A fake session supplies PCM to the real UI. No playback or loopback
        // is started by this smoke test; endpoint discovery is read-only.
        private static void VerifyNano()
        {
            var custom = new[] { TuningPreset.CustomProfile("Test EQ", new EqSettings()) };
            bool connected = true, bypassed = false;
            int applied = 0, toggles = 0, showMain = 0, muteCommands = 0;
            string endpoint = "fake-default";
            using (var nano = new NanoAudioWindow(Skin.Choices[0],
                window => window.SetTuning(custom, "Fake EQ target", connected, bypassed),
                preset => { applied++; return "Applied " + preset.Name; },
                () => { toggles++; bypassed = !bypassed; return "Toggled"; },
                () => showMain++,
                () => new MixerEngine((commands, through, running) =>
                {
                    foreach (var command in commands)
                        if (command.AppliesTo(endpoint, null) && command.Mute.HasValue)
                        {
                            Interlocked.Increment(ref muteCommands);
                            command.Applied = 1;
                        }
                    return new MixerSnapshot(endpoint, "Fake speakers", new MixerGroup(47, false), null, through, null);
                })))
            {
                nano.Show();
                nano.PerformLayout();
                Application.DoEvents();
                var controls = Descendants(nano).ToArray();
                var preset = controls.OfType<ComboBox>().Single(c => c.AccessibleName == "Nano Audio preset");
                var apply = controls.OfType<Button>().Single(c => c.Text == "Apply");
                var toggle = controls.OfType<Button>().Single(c => c.Text == "Bypass EQ");
                var full = controls.OfType<Button>().Single(c => c.Text == "Open full app");
                var pin = controls.OfType<CheckBox>().Single(c => c.Text == "Pin");
                var mute = controls.OfType<Button>().Single(c => c.Text == "Mute");
                var slider = controls.OfType<TrackBar>().Single();
                foreach (var control in controls.Where(c => c is Button || c is ComboBox || c is TrackBar || c is CheckBox))
                    if (!control.Parent.ClientRectangle.Contains(control.Bounds))
                        throw new InvalidOperationException("Nano control clipped: " + control.Text);
                WaitFor(() => mute.Enabled && slider.Value == 47, "Nano master snapshot missing.");
                mute.PerformClick();
                WaitFor(() => Interlocked.CompareExchange(ref muteCommands, 0, 0) == 1, "Nano mute command missing.");
                preset.SelectedItem = custom[0];
                apply.PerformClick(); toggle.PerformClick(); full.PerformClick();
                if (applied != 1 || toggles != 1 || showMain != 1 || toggle.Text != "Enable EQ")
                    throw new InvalidOperationException("Nano tuning controls did not run.");
                pin.Checked = true;
                if (!nano.TopMost) throw new InvalidOperationException("Nano pin failed.");
                connected = false;
                WaitFor(() => !apply.Enabled && !toggle.Enabled, "Nano EQ buttons left enabled on disconnect.");
                nano.Close();
            }
        }

        private static void VerifyAbout()
        {
            foreach (Skin skin in Skin.Choices)
            {
                int opened = 0;
                IWin32Window owner = null;
                using (var about = new AboutWindow(skin, SystemIcons.Application,
                    window => { opened++; owner = window; }))
                {
                    about.Show();
                    Application.DoEvents();
                    var descendants = Descendants(about).ToArray();
                    var site = descendants.OfType<Button>().Single(c => c.Text == "Equalizer APO project");
                    var close = descendants.OfType<Button>().Single(c => c.Text == "Close");
                    var details = descendants.OfType<TextBox>().Single();
                    if (!details.Text.Contains("https://sb-ssd-temps.proboards.com/thread/12/sb-audio-buff-privacy-policy") ||
                        !descendants.OfType<Label>().Any(c => c.Text == "Version 1.0.0"))
                        throw new InvalidOperationException("Release version or privacy URL is missing from About.");
                    var footer = (FlowLayoutPanel)close.Parent;
                    if (!details.ReadOnly || details.ForeColor != skin.Text ||
                        details.BackColor != skin.Plot || site.ForeColor != skin.Text ||
                        close.ForeColor != skin.Window || close.BackColor != skin.Accent ||
                        about.CancelButton != close || about.AcceptButton != close)
                        throw new InvalidOperationException("About style or keyboard actions missing.");
                    foreach (Size size in new[] { about.Size, about.MinimumSize })
                    {
                        about.Size = size;
                        about.PerformLayout();
                        footer.PerformLayout();
                        about.Refresh();
                        Application.DoEvents();
                        if (!about.ClientRectangle.Contains(footer.Bounds) ||
                            details.Bounds.IntersectsWith(footer.Bounds) || details.Height < 60 ||
                            !footer.ClientRectangle.Contains(site.Bounds) ||
                            !footer.ClientRectangle.Contains(close.Bounds) ||
                            site.Bounds.IntersectsWith(close.Bounds))
                            throw new InvalidOperationException("About controls clipped or overlapping: " + skin.Name);
                        foreach (Button button in new[] { site, close })
                        {
                            if (!button.Visible || !button.Enabled ||
                                TextRenderer.MeasureText(button.Text, button.Font).Width > button.Width - 10 ||
                                button.Font.Height > button.Height - 4)
                                throw new InvalidOperationException("About button caption does not fit: " + button.Text);
                            VerifyCaption(button, skin.Name);
                        }
                    }
                    site.PerformClick();
                    if (opened != 1 || owner != about)
                        throw new InvalidOperationException("About project action missing.");
                    close.PerformClick();
                    if (about.Visible)
                        throw new InvalidOperationException("About Close action missing.");
                }
            }
        }

        // Bind only localhost in this test. The real LAN peer policy rejects
        // loopback requests, so no audio capture or receiver is started.
        private static PhoneSpeakerDialog CreateTestPhone(Func<PhoneTuning> tuning, Skin skin = null)
        {
            var endpoint = new Endpoint { Id = Guid.NewGuid(), EndpointId = "fake-output", Name = "Fake output" };
            var network = new PhoneNetwork { Address = IPAddress.Loopback,
                Mask = IPAddress.Parse("255.0.0.0"), Name = "Local test only" };
            return new PhoneSpeakerDialog(skin ?? Skin.Choices[0], endpoint.EndpointId, tuning,
                new[] { endpoint }, new[] { network }, state => { state.PcReady = true; },
                command => PhoneRemoteReply.Ok("Fake action"));
        }

        // Check the real shown window, not just each control's local rectangle:
        // a header can fit its own parent yet be obscured by the adjacent body.
        private static void VerifyPhoneCardGeometry(PhoneSpeakerDialog phone, Skin skin)
        {
            phone.PerformLayout();
            Application.DoEvents();
            var header = phone.Controls.Find("PhoneHeader", false).Single();
            var body = phone.Controls.Find("PhoneBody", false).Single();
            var footer = phone.Controls.Find("PhoneFooter", false).Single();
            var title = header.Controls.OfType<Label>().Single(c => c.Text == "Phone speaker");
            var manage = header.Controls.OfType<Button>().Single(c => c.Text == "Connected devices");
            if (!phone.ClientRectangle.Contains(header.Bounds) || !phone.ClientRectangle.Contains(body.Bounds) ||
                !phone.ClientRectangle.Contains(footer.Bounds) ||
                header.Bottom > body.Top || body.Bottom > footer.Top ||
                !header.ClientRectangle.Contains(title.Bounds) || !header.ClientRectangle.Contains(manage.Bounds) ||
                title.Bounds.IntersectsWith(manage.Bounds) || title.Bottom > header.ClientSize.Height - header.Padding.Bottom ||
                manage.Bottom > header.ClientSize.Height - header.Padding.Bottom)
                throw new InvalidOperationException("Phone header/body/footer clip or overlap: " + skin.Name);

            foreach (Control c in new Control[] { title, manage })
            {
                if (!c.Visible || TextRenderer.MeasureText(c.Text, c.Font).Width > c.Width - 10 ||
                    c.Font.Height > c.Height - 4)
                    throw new InvalidOperationException("Phone header caption does not fit: " + c.Text);
                VerifyCaption(c, skin.Name);
            }

            var controls = Descendants(phone).ToArray();
            foreach (var button in controls.OfType<Button>())
            {
                if (!button.Parent.ClientRectangle.Contains(button.Bounds) ||
                    TextRenderer.MeasureText(button.Text, button.Font).Width > button.Width - 10 ||
                    button.Font.Height > button.Height - 4)
                    throw new InvalidOperationException("Phone button clipped: " + button.Text);
                VerifyCaption(button, skin.Name);
            }
            foreach (Control c in controls.Where(c => c is CheckBox || c is ComboBox || c is PictureBox))
                if (!c.Parent.ClientRectangle.Contains(c.Bounds))
                    throw new InvalidOperationException("Phone card control clipped: " + c.Text + " " + c.Bounds);
        }

        private static void VerifyPhoneCardLayout()
        {
            foreach (Skin skin in Skin.Choices)
            using (var owner = new Form())
            using (var phone = CreateTestPhone(() => PhoneTuning.Raw, skin))
            {
                owner.Show();
                phone.ShowForOwner(owner);
                Application.DoEvents();
                Size initial = phone.Size;
                foreach (Size size in new[] { initial, phone.MinimumSize,
                    new Size(initial.Width, initial.Height + 80) })
                {
                    phone.Size = size;
                    VerifyPhoneCardGeometry(phone, skin);
                }
                phone.Close();
                owner.Close();
            }
        }

        private static bool CanConnectToListener(int port)
        {
            using (var client = new TcpClient())
            {
                try { client.Connect(IPAddress.Loopback, port); return true; }
                catch (SocketException) { return false; }
            }
        }

        private static void VerifyBackgroundPhone()
        {
            int tuningReads = 0, stateChanges = 0;
            using (var owner = new Form())
            using (var phone = CreateTestPhone(() => { tuningReads++; return PhoneTuning.Raw; }))
            {
                owner.Show();
                phone.ServerStateChanged += delegate { stateChanges++; };
                phone.ShowForOwner(owner);
                Application.DoEvents();
                var controls = Descendants(phone).ToArray();
                var url = controls.OfType<TextBox>().Single(c => c.AccessibleName == "Phone connection address");
                var qr = controls.OfType<PictureBox>().Single();
                var sleep = controls.OfType<ComboBox>().Single(c => c.AccessibleName == "Phone speaker sleep timer");
                var start = controls.OfType<Button>().Single(c => c.Text == "Start server");
                var stop = controls.OfType<Button>().Single(c => c.Text == "Stop server");
                var permission = controls.OfType<CheckBox>().Single(c => c.Text == "Allow phone remote control");
                if (permission.Checked || permission.Enabled || phone.RemoteAllowed)
                    throw new InvalidOperationException("Remote was enabled before server start.");
                sleep.SelectedIndex = 2; // 15 min; do not reset this when reopening.
                start.PerformClick();
                if (!permission.Enabled || permission.Checked || phone.RemoteAllowed)
                    throw new InvalidOperationException("Remote opt-in was not off at server start.");
                permission.Checked = true;
                if (!phone.RemoteAllowed) throw new InvalidOperationException("Remote permission failed to enable.");
                phone.DisableRemote();
                if (phone.RemoteAllowed || permission.Checked)
                    throw new InvalidOperationException("Tray remote revocation failed.");
                permission.Checked = true;
                if (!phone.ServerRunning || !stop.Enabled || string.IsNullOrEmpty(url.Text) || qr.Image == null)
                    throw new InvalidOperationException("Test listener did not start.");
                VerifyPhoneCardGeometry(phone, Skin.Choices[0]);
                var autoStart = controls.OfType<CheckBox>().Single(c => c.Text == "Start saved server with SBAB");
                if (autoStart.Checked || autoStart.Enabled) throw new InvalidOperationException("Test dialog should never save startup settings.");
                controls.OfType<Button>().Single(c => c.Text == "Connected devices").PerformClick();
                Application.DoEvents();
                var manager = Application.OpenForms.OfType<PhoneDeviceManager>().Single();
                var rows = Descendants(manager).OfType<ListView>().Single();
                if (rows.Items.Count != 0 || Descendants(manager).OfType<Button>().Single(c => c.Text == "Disconnect selected").Enabled)
                    throw new InvalidOperationException("Empty device manager state invalid.");
                manager.Close();
                Application.DoEvents();
                if (!phone.ServerRunning) throw new InvalidOperationException("Closing manager stopped listener.");
                string address = url.Text;
                Image image = qr.Image;
                int port = new Uri(address).Port;
                if (!CanConnectToListener(port) || stateChanges != 1)
                    throw new InvalidOperationException("Test listener/state notification missing.");
                phone.Close();
                Application.DoEvents();
                if (phone.IsDisposed || phone.Visible || !phone.ServerRunning || !phone.RemoteAllowed ||
                    url.Text != address || qr.Image != image || !CanConnectToListener(port))
                    throw new InvalidOperationException("Closing Phone speaker stopped or replaced the listener.");
                int previousReads = tuningReads;
                WaitFor(() => tuningReads > previousReads, "Hidden phone stopped refreshing committed tuning.");
                var countdown = controls.OfType<Label>().Single(c => c.Text.StartsWith("Remaining ", StringComparison.Ordinal));
                WaitFor(() => countdown.Text != "Remaining 00:15:00", "Hidden sleep countdown stopped.");
                phone.ShowForOwner(owner);
                Application.DoEvents();
                if (!phone.Visible || !phone.ServerRunning || !phone.RemoteAllowed || url.Text != address || qr.Image != image ||
                    countdown.Text == "Remaining 00:15:00" || stateChanges != 1)
                    throw new InvalidOperationException("Reopening replaced or reset the phone session.");
                phone.Close();
                phone.StopSharing(); // same action as the tray menu
                Application.DoEvents();
                if (!phone.IsDisposed || phone.ServerRunning || phone.RemoteAllowed || stateChanges != 2 || CanConnectToListener(port))
                    throw new InvalidOperationException("Background stop did not release the card/listener.");
                owner.Close();
            }

            // Closing the owning main window must stop a hidden live listener.
            using (var owner = new Form())
            using (var phone = CreateTestPhone(() => PhoneTuning.Raw))
            {
                owner.Show();
                phone.ShowForOwner(owner);
                Descendants(phone).OfType<Button>().Single(c => c.Text == "Start server").PerformClick();
                if (!phone.ServerRunning) throw new InvalidOperationException("Owner-close test listener did not start.");
                int port = new Uri(Descendants(phone).OfType<TextBox>().
                    Single(c => c.AccessibleName == "Phone connection address").Text).Port;
                phone.Close();
                owner.Close();
                Application.DoEvents();
                if (!phone.IsDisposed || phone.ServerRunning || CanConnectToListener(port))
                    throw new InvalidOperationException("Owner close left the phone listener running.");
            }
            using (var owner = new Form())
            using (var phone = CreateTestPhone(() => PhoneTuning.Raw))
            {
                owner.Show();
                phone.ShowForOwner(owner);
                phone.Close();
                Application.DoEvents();
                if (!phone.IsDisposed) throw new InvalidOperationException("Idle phone dialog did not close.");
                owner.Close();
            }

            string tooltip = TrayAudioState.Tooltip(new string('A', 100), new EqSettings(), true);
            if (tooltip.Length > 63 || !tooltip.EndsWith(" · Phone on", StringComparison.Ordinal) ||
                !TrayAudioState.Tooltip(null, null, true).Contains("Phone on") ||
                TrayAudioState.Tooltip(null, null, false).Contains("Phone on"))
                throw new InvalidOperationException("Phone server tray indicator missing or too long.");
        }

        private static void VerifySignalDiagnostics()
        {
            var tap = new PhoneDiagnosticsTap("test-endpoint");
            var session = tap;
            using (var diagnostics = new AudioDiagnosticsWindow(Skin.Choices[0], null, () => null, () => session))
            {
                diagnostics.Show();
                diagnostics.Size = diagnostics.MinimumSize;
                diagnostics.PerformLayout();
                Application.DoEvents();
                var children = Descendants(diagnostics).ToArray();
                var export = children.OfType<Button>().Single(c => c.Text == "Export report");
                if (!export.Enabled || !export.Parent.ClientRectangle.Contains(export.Bounds))
                    throw new InvalidOperationException("Diagnostics export button clipped or disabled.");
                foreach (var panel in children.OfType<FlowLayoutPanel>())
                    foreach (Control child in panel.Controls)
                        if (!panel.ClientRectangle.Contains(child.Bounds))
                            throw new InvalidOperationException("Diagnostic control clipped: " + child.Text);
                var source = children.OfType<ComboBox>().Single(c => c.AccessibleName == "Signal monitor and test tone source");
                var frequency = children.OfType<NumericUpDown>().Single(c => c.AccessibleName == "Test tone frequency in Hz");
                var clip = children.OfType<Label>().Single(c => c.AccessibleName == "Full-scale sample count");
                var peak = children.OfType<Label>().Single(c => c.AccessibleName == "Peak and held peak readout");
                var start = children.OfType<Button>().Single(c => c.Text == "Start monitor");
                var stop = children.OfType<Button>().Single(c => c.Text == "Stop monitor");
                var reset = children.OfType<Button>().Single(c => c.Text == "Reset hold");
                if (frequency.Minimum != 20 || frequency.Maximum != 20000 || frequency.Value != 550)
                    throw new InvalidOperationException("Tone range/default invalid.");
                source.SelectedIndex = 1;
                start.PerformClick();
                if (!tap.Meter.Enabled || !stop.Enabled || source.Enabled)
                    throw new InvalidOperationException("Phone monitor did not enable.");
                tap.Meter.ObservePhone(new byte[] { 255, 127, 0, 128 });
                WaitFor(() => clip.Text.Contains("2 samples"), "Actual diagnostic label did not show clipped PCM.");
                if (!peak.Text.Contains("Hold"))
                    throw new InvalidOperationException("Hold readout missing.");
                reset.PerformClick();
                if (!clip.Text.EndsWith(": 0")) throw new InvalidOperationException("Reset did not clear clip label.");
                stop.PerformClick();
                if (tap.Meter.Enabled || !source.Enabled)
                    throw new InvalidOperationException("Stop did not detach phone meter.");
                start.PerformClick();
                session = null;
                WaitFor(() => !tap.Meter.Enabled && source.Enabled, "Disconnect did not stop monitoring.");
                diagnostics.Close();
            }
        }

        private static void VerifySkinPreferences()
        {
            if (Skin.Choices.Length != 8 || Skin.Choices[0].Name != "Graphite")
                throw new InvalidOperationException("Unexpected appearance options or default.");
            string path = Path.Combine(Path.GetTempPath(), "SBAB_SkinTest_" + Guid.NewGuid().ToString("N") + ".txt");
            try
            {
                foreach (Skin skin in Skin.Choices)
                {
                    File.WriteAllText(path, skin.Name);
                    if (Skin.Load(path) != skin || Skin.Find(skin.Name.ToUpperInvariant()) != skin)
                        throw new InvalidOperationException("Skin preference did not round-trip: " + skin.Name);
                }
                File.WriteAllText(path, "Unknown palette");
                if (Skin.Load(path) != Skin.Choices[0])
                    throw new InvalidOperationException("Unknown palette must use Graphite.");
            }
            finally { File.Delete(path); }
        }

        private static void VerifyCaption(Control control, string skin)
        {
            using (var image = new Bitmap(control.Width, control.Height))
            {
                control.DrawToBitmap(image, control.ClientRectangle);
                int ink = 0;
                int inset = control is Button ? 5 : 1;
                Color text = control.ForeColor;
                for (int y = inset; y < image.Height - inset; y++)
                for (int x = inset; x < image.Width - inset; x++)
                {
                    Color pixel = image.GetPixel(x, y);
                    if (Math.Abs(pixel.R - text.R) + Math.Abs(pixel.G - text.G)
                        + Math.Abs(pixel.B - text.B) < 70) ink++;
                }
                if (ink < 20)
                    throw new InvalidOperationException("Missing caption: " + skin + " / " + control.Text +
                        " / enabled=" + control.Enabled + " / bounds=" + control.Bounds);
            }
        }
    }
}
