using System;
using System.Drawing;
using System.Windows.Forms;

namespace SBAB
{
    internal sealed partial class MainForm
    {
        private void OpenAbout()
        {
            using (var dialog = new AboutWindow(skin, Icon,
                owner => OpenLink("https://sourceforge.net/projects/equalizerapo/", owner)))
            {
                dialog.ShowDialog(this);
            }
        }
    }

    internal sealed class AboutWindow : Form
    {
        internal AboutWindow(Skin skin, Icon icon, Action<IWin32Window> openProject)
        {
            Text = "About SB Audio Buff";
            Icon = icon;
            Font = new Font("Segoe UI", 11F);
            AutoScaleMode = AutoScaleMode.Font;
            BackColor = skin.Window;
            ForeColor = skin.Text;
            FormBorderStyle = FormBorderStyle.FixedDialog;
            StartPosition = FormStartPosition.CenterParent;
            ShowInTaskbar = false;
            MaximizeBox = false;
            MinimizeBox = false;
            ClientSize = new Size(560, 390);
            MinimumSize = SizeFromClientSize(new Size(400, 300));
            Padding = new Padding(18, 12, 18, 12);
            SuspendLayout();

            var heading = new Label { Text = "SB Audio Buff", Font = new Font("Segoe UI Semibold", 23F),
                ForeColor = skin.Accent, Dock = DockStyle.Top, Height = 46, Margin = Padding.Empty,
                TextAlign = ContentAlignment.MiddleLeft };
            var version = typeof(Program).Assembly.GetName().Version;
            var versionLabel = new Label { Text = "Version " + version.ToString(3),
                Dock = DockStyle.Top, Height = 32, ForeColor = skin.Text, Margin = Padding.Empty,
                TextAlign = ContentAlignment.MiddleLeft };
            var details = new TextBox { Multiline = true, ReadOnly = true, ScrollBars = ScrollBars.Vertical,
                BorderStyle = BorderStyle.FixedSingle, Dock = DockStyle.Fill, BackColor = skin.Plot,
                ForeColor = skin.Text, Margin = Padding.Empty, WordWrap = true,
                AccessibleName = "About and license details", TabIndex = 0,
                Text = "Created by ShrimpBrime (SB).\r\nNano Audio carries over the R-Team OC Nano panel idea.\r\n\r\n" +
                    "Acknowledgments: Equalizer APO (separate installation) and Windows Core Audio.\r\n\r\n" +
                    "SB Audio Buff is licensed under GPL-2.0-or-later. Included add-ons and managed adaptations retain their GPL notices.\r\n\r\n" +
                    "Provided as is, to the extent permitted by law. Phone streaming is trusted-LAN only and unencrypted; uninterrupted playback or exact sync is not guaranteed.\r\n\r\n" +
                    "See offline Help (F1): License and notices, Third-party notices, Privacy policy, Warranty and safe use, and GNU GPL v2 text.\r\n\r\n" +
                    "Public privacy policy and support:\r\nhttps://sb-ssd-temps.proboards.com/thread/12/sb-audio-buff-privacy-policy" };

            // Reserve a separate bottom strip, independent of the scrollable text.
            // Fixed-height, non-autosizing buttons avoid nested table preferred-size
            // calculations moving their captions outside the visible dialog.
            var actions = new FlowLayoutPanel { Dock = DockStyle.Bottom, Height = 54,
                FlowDirection = FlowDirection.RightToLeft, WrapContents = false, AutoSize = false,
                Margin = Padding.Empty, Padding = new Padding(0, 10, 0, 0), TabIndex = 1 };
            var close = new ReadableButton { Text = "Close", AutoSize = false,
                Size = new Size(104, 38), Margin = Padding.Empty, TabIndex = 1 };
            UiStyle.ApplyButton(close, skin, true);
            close.Click += delegate { Close(); };
            var site = new ReadableButton { Text = "Equalizer APO project", AutoSize = false,
                Size = new Size(208, 38), Margin = new Padding(0, 0, 10, 0), TabIndex = 0 };
            UiStyle.ApplyButton(site, skin, false);
            site.Click += delegate { openProject(this); };
            actions.Controls.Add(close);
            actions.Controls.Add(site);

            // Dock layout processes controls in reverse z-order: reserve the
            // heading, version and footer before assigning the remaining text area.
            Controls.Add(details);
            Controls.Add(actions);
            Controls.Add(versionLabel);
            Controls.Add(heading);
            AcceptButton = close;
            CancelButton = close;
            ActiveControl = close;
            ResumeLayout(true);
            Shown += delegate { UiStyle.FitToWorkingArea(this); };
        }
    }
}
