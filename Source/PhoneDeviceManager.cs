using System;
using System.Drawing;
using System.Windows.Forms;

namespace SBAB
{
    internal sealed class PhoneDeviceManager : Form
    {
        private readonly ListView list = new ListView();
        private readonly Label summary = new Label();
        private readonly Button disconnect = new Button();
        private readonly Func<PhoneReceiverSession[]> snapshot;
        private readonly Func<Guid, bool> kick;

        internal PhoneDeviceManager(Skin skin, Func<PhoneReceiverSession[]> snapshot, Func<Guid, bool> kick)
        {
            this.snapshot = snapshot; this.kick = kick;
            Text = "SB Audio Buff | Connected devices";
            StartPosition = FormStartPosition.CenterParent;
            ClientSize = new Size(825, 315); MinimumSize = new Size(730, 300);
            BackColor = skin.Window; ForeColor = skin.Text;
            Font = new Font("Segoe UI", 10F); AutoScaleMode = AutoScaleMode.Font;
            var root = new TableLayoutPanel { Dock = DockStyle.Fill, RowCount = 3, ColumnCount = 1, Padding = new Padding(12) };
            root.RowStyles.Add(new RowStyle(SizeType.Absolute, 39));
            root.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            root.RowStyles.Add(new RowStyle(SizeType.Absolute, 40));
            Controls.Add(root);
            summary.Dock = DockStyle.Fill; summary.TextAlign = ContentAlignment.MiddleLeft;
            summary.ForeColor = skin.Accent; root.Controls.Add(summary, 0, 0);
            list.Dock = DockStyle.Fill; list.View = View.Details; list.FullRowSelect = true; list.MultiSelect = false;
            list.HideSelection = false; list.BackColor = skin.Plot; list.ForeColor = skin.Text;
            list.AccessibleName = "Connected receiver sessions";
            foreach (var title in new[] { "Receiver IP", "Role", "Connected", "Queue", "Drops", "Slow writes", "Last RTT" })
                list.Columns.Add(title);
            foreach (ColumnHeader column in list.Columns) column.Width = column.Index == 0 ? 150 : 100;
            root.Controls.Add(list, 0, 1);
            var actions = new FlowLayoutPanel { Dock = DockStyle.Fill, FlowDirection = FlowDirection.RightToLeft, WrapContents = false };
            var close = new Button { Text = "Close", Width = 90, Height = 32 };
            disconnect.Text = "Disconnect selected"; disconnect.Width = 165; disconnect.Height = 32;
            disconnect.Enabled = false; UiStyle.ApplyButton(close, skin, false); UiStyle.ApplyButton(disconnect, skin, false);
            disconnect.EnabledChanged += delegate { UiStyle.ApplyButton(disconnect, skin, false); };
            list.SelectedIndexChanged += delegate { disconnect.Enabled = list.SelectedItems.Count == 1; };
            disconnect.Click += delegate
            {
                if (list.SelectedItems.Count != 1) return;
                Guid id = (Guid)list.SelectedItems[0].Tag;
                if (kick(id)) RefreshRows();
            };
            close.Click += delegate { Close(); }; actions.Controls.Add(close); actions.Controls.Add(disconnect);
            root.Controls.Add(actions, 0, 2); CancelButton = close;
            Shown += delegate { UiStyle.FitToWorkingArea(this); RefreshRows(); };
        }

        internal void RefreshRows()
        {
            if (IsDisposed) return;
            var rows = snapshot();
            Guid selected = list.SelectedItems.Count == 1 ? (Guid)list.SelectedItems[0].Tag : Guid.Empty;
            summary.Text = rows.Length + "/6 receivers · Select a row to disconnect that listening session.";
            list.BeginUpdate();
            try
            {
                list.Items.Clear();
                foreach (var receiver in rows)
                {
                    var latest = receiver.Latency.Latest;
                    var item = new ListViewItem(new[] {
                        receiver.Peer.ToString(), !receiver.Ready ? "Connecting" : receiver.Controller ? "Controller" : "Listener",
                        TimeSpan.FromSeconds(Math.Max(0, receiver.ConnectedSeconds)).ToString(@"d\.hh\:mm\:ss"),
                        (receiver.Depth * 20) + " ms", receiver.Dropped.ToString(), receiver.WriteStalls.ToString(),
                        latest == null ? "—" : latest.MedianRttMs + " ms"
                    }) { Tag = receiver.Id };
                    list.Items.Add(item);
                    if (receiver.Id == selected) item.Selected = true;
                }
                disconnect.Enabled = list.SelectedItems.Count == 1;
            }
            finally { list.EndUpdate(); }
        }
    }
}
