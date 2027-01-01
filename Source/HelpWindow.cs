using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Windows.Forms;

namespace SBAB
{
    internal sealed partial class MainForm
    {
        private HelpWindow helpWindow;

        private void OpenHelp()
        {
            if (helpWindow != null && !helpWindow.IsDisposed)
            {
                if (helpWindow.WindowState == FormWindowState.Minimized)
                    helpWindow.WindowState = FormWindowState.Normal;
                helpWindow.Activate();
                return;
            }

            try
            {
                var window = new HelpWindow(skin, Icon);
                helpWindow = window;
                window.FormClosed += delegate { if (helpWindow == window) helpWindow = null; };
                window.Show(this);
            }
            catch (Exception error)
            {
                if (helpWindow != null) helpWindow.Dispose();
                helpWindow = null;
                MessageBox.Show(this, "The built-in guide could not open. See START_HERE.md in the source package.\n\n" +
                    error.Message, "SB Audio Buff Help", MessageBoxButtons.OK, MessageBoxIcon.Information);
            }
        }
    }

    internal sealed class HelpWindow : Form
    {
        private readonly ListBox topics = new ListBox();
        private readonly RichTextBox article = new RichTextBox();
        private readonly Label heading = new Label();
        private readonly Button close = new ReadableButton();
        private readonly List<string> articles = new List<string>();

        internal HelpWindow(Skin skin, Icon icon)
        {
            Text = "SB Audio Buff | User guide · " + typeof(Program).Assembly.GetName().Version.ToString(3);
            Icon = icon;
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.CenterParent;
            AutoScaleMode = AutoScaleMode.Font;
            Font = new Font("Segoe UI", 10F);
            ClientSize = new Size(850, 580);
            MinimumSize = new Size(680, 440);

            // Read all documentation from the assembly, not the network or a neighboring file.
            LoadTopics();

            var layout = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 3,
                Padding = new Padding(16), Margin = Padding.Empty };
            layout.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 206));
            layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 42));
            layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 46));

            topics.Dock = DockStyle.Fill;
            topics.IntegralHeight = false;
            topics.BorderStyle = BorderStyle.FixedSingle;
            topics.Margin = new Padding(0, 0, 12, 0);
            topics.AccessibleName = "Help topics";
            layout.Controls.Add(topics, 0, 1);

            var guideTitle = new Label { Text = "User guide", Dock = DockStyle.Fill, Margin = Padding.Empty,
                TextAlign = ContentAlignment.MiddleLeft, Font = new Font("Segoe UI Semibold", 17F) };
            layout.Controls.Add(guideTitle, 0, 0);

            heading.Dock = DockStyle.Fill;
            heading.Margin = new Padding(0, 0, 0, 4);
            heading.Font = new Font("Segoe UI Semibold", 15F);
            heading.TextAlign = ContentAlignment.MiddleLeft;
            heading.AutoEllipsis = true;
            layout.Controls.Add(heading, 1, 0);

            article.Dock = DockStyle.Fill;
            article.ReadOnly = true;
            article.DetectUrls = false;
            article.WordWrap = true;
            article.ScrollBars = RichTextBoxScrollBars.Vertical;
            article.BorderStyle = BorderStyle.FixedSingle;
            article.Margin = Padding.Empty;
            article.AccessibleName = "Help article";
            layout.Controls.Add(article, 1, 1);

            var footer = new Label { Text = "SB Audio Buff · Offline help · F1", Dock = DockStyle.Fill,
                TextAlign = ContentAlignment.MiddleLeft, Margin = Padding.Empty, Font = new Font("Segoe UI", 9F) };
            layout.Controls.Add(footer, 0, 2);

            close.Text = "Close";
            close.Size = new Size(100, 32);
            close.Anchor = AnchorStyles.Right;
            close.Margin = new Padding(0, 8, 0, 0);
            close.Click += delegate { Close(); };
            layout.Controls.Add(close, 1, 2);
            CancelButton = close;
            Controls.Add(layout);

            topics.SelectedIndexChanged += delegate { ShowTopic(); };
            ApplySkin(skin);
            topics.SelectedIndex = 0;
            ActiveControl = topics;
            Shown += delegate { UiStyle.FitToWorkingArea(this); };
        }

        private void LoadTopics()
        {
            using (Stream stream = typeof(HelpWindow).Assembly.GetManifestResourceStream("SBAB.UserGuide.txt"))
            {
                if (stream == null) throw new InvalidDataException("The embedded user guide is missing.");
                using (var reader = new StreamReader(stream))
                {
                    string line;
                    var body = new System.Text.StringBuilder();
                    while ((line = reader.ReadLine()) != null)
                    {
                        if (line.StartsWith("## ", StringComparison.Ordinal))
                        {
                            if (topics.Items.Count > 0)
                            {
                                articles.Add(body.ToString().Trim());
                                body.Length = 0;
                            }
                            topics.Items.Add(line.Substring(3).Trim());
                        }
                        else if (topics.Items.Count > 0) body.AppendLine(line);
                    }
                    if (topics.Items.Count > 0) articles.Add(body.ToString().Trim());
                }
            }
            if (articles.Count == 0) throw new InvalidDataException("The embedded user guide is empty.");

            // Exactly the same text as the files shipped beside the executable.
            // No network lookup, first-run tracking or separate terms dialog.
            AddResourceTopic("License and notices", "SBAB.LicenseNotice.txt");
            AddResourceTopic("Third-party notices", "SBAB.ThirdPartyNotices.txt");
            AddResourceTopic("Privacy policy", "SBAB.Privacy.txt");
            AddResourceTopic("Warranty and safe use", "SBAB.Disclaimer.txt");
            AddResourceTopic("GNU GPL v2 text", "SBAB.GPL2.txt");
        }

        private void AddResourceTopic(string title, string resource)
        {
            using (Stream stream = typeof(HelpWindow).Assembly.GetManifestResourceStream(resource))
            {
                if (stream == null) throw new InvalidDataException("The embedded legal notice is missing: " + title);
                using (var reader = new StreamReader(stream))
                    articles.Add(reader.ReadToEnd().Trim());
                topics.Items.Add(title);
            }
        }

        private void ShowTopic()
        {
            int index = topics.SelectedIndex;
            if (index < 0 || index >= articles.Count) return;
            heading.Text = topics.Items[index].ToString();
            article.Text = articles[index];
            article.SelectionStart = 0;
            article.SelectionLength = 0;
            article.ScrollToCaret();
        }

        internal void ApplySkin(Skin skin)
        {
            BackColor = skin.Window;
            ForeColor = skin.Text;
            topics.BackColor = skin.Panel;
            topics.ForeColor = skin.Text;
            article.BackColor = skin.Plot;
            article.ForeColor = skin.Text;
            heading.ForeColor = skin.Accent;
            UiStyle.ApplyButton(close, skin, false);
            Invalidate(true);
        }
    }
}
