using System.Drawing;
using System.Windows.Forms;

namespace SBAB
{
    // Shared native WinForms styling; no custom rendering library or background work.
    internal static class UiStyle
    {
        // At 125% scaling, the preferred starting size can exceed a 1080p work area.
        // Clamp only where the minimum layout size still fits; don't shrink below usable dimensions.
        internal static void FitToWorkingArea(Form window)
        {
            Rectangle area = Screen.FromControl(window).WorkingArea;
            int width = System.Math.Max(window.MinimumSize.Width, System.Math.Min(window.Width, area.Width));
            int height = System.Math.Max(window.MinimumSize.Height, System.Math.Min(window.Height, area.Height));
            if (width != window.Width || height != window.Height) window.Size = new Size(width, height);
            int left = System.Math.Max(area.Left, System.Math.Min(window.Left, area.Right - window.Width));
            int top = System.Math.Max(area.Top, System.Math.Min(window.Top, area.Bottom - window.Height));
            if (left != window.Left || top != window.Top) window.Location = new Point(left, top);
        }

        // Shared by MainForm and the native layout smoke test. Preferred-size
        // captions match the working 0.9.15 row; the meter is a thin indicator.
        internal static void AppendLimiterControls(FlowLayoutPanel row, Button toggle,
            ReductionBar meter, Label readout, Skin skin)
        {
            toggle.Dock = DockStyle.None;
            toggle.AutoSize = true;
            toggle.AutoSizeMode = AutoSizeMode.GrowAndShrink;
            toggle.MinimumSize = new Size(128, 34);
            toggle.Margin = new Padding(8, 2, 5, 2);
            row.Controls.Add(toggle);

            meter.Dock = DockStyle.None;
            meter.Width = 100;
            meter.Height = 10;
            meter.BackColor = skin.Border;
            meter.ForeColor = skin.Accent;
            meter.Margin = new Padding(6, 14, 8, 0);
            meter.AccessibleName = "Limiter gain reduction, 0 to " + LimiterTelemetry.MeterRangeDb + " decibels";
            row.Controls.Add(meter);

            readout.Dock = DockStyle.None;
            readout.AutoSize = true;
            readout.AutoEllipsis = false;
            readout.UseCompatibleTextRendering = false;
            readout.ForeColor = skin.Muted;
            readout.BackColor = skin.Panel;
            readout.Margin = new Padding(2, 10, 0, 0);
            readout.AccessibleName = "Local limiter gain reduction status";
            row.Controls.Add(readout);
        }

        internal static void ApplyButton(Button button, Skin skin, bool primary)
        {
            bool accent = primary && button.Enabled;
            button.FlatStyle = FlatStyle.Flat;
            button.UseVisualStyleBackColor = false;
            button.UseCompatibleTextRendering = true;
            button.BackColor = accent ? skin.Accent : skin.Plot;
            button.ForeColor = accent ? skin.Window : button.Enabled ? skin.Text : skin.Muted;
            button.FlatAppearance.BorderSize = 1;
            button.FlatAppearance.BorderColor = accent ? skin.Accent : skin.Border;
            button.FlatAppearance.MouseOverBackColor = ControlPaint.Light(button.BackColor, .12f);
            button.FlatAppearance.MouseDownBackColor = ControlPaint.Dark(button.BackColor, .12f);
        }
    }

    // Keep Button's keyboard, mouse, focus and accessibility behaviour, but explicitly
    // paint captions instead of the native flat adapter's disabled/changed-text colours.
    internal sealed class ReadableButton : Button
    {
        private bool hovered;
        private bool keyPressed;

        internal ReadableButton()
        {
            FlatStyle = FlatStyle.Flat;
            SetStyle(ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer |
                ControlStyles.AllPaintingInWmPaint | ControlStyles.ResizeRedraw, true);
        }

        protected override void OnPaint(PaintEventArgs args)
        {
            Rectangle bounds = ClientRectangle;
            if (bounds.Width < 2 || bounds.Height < 2) return;
            bool pressed = Enabled && (keyPressed || (hovered && Capture &&
                (Control.MouseButtons & MouseButtons.Left) != 0));
            Color background = pressed ? FlatAppearance.MouseDownBackColor :
                Enabled && hovered ? FlatAppearance.MouseOverBackColor : BackColor;
            if (background.IsEmpty) background = BackColor;
            using (var brush = new SolidBrush(background))
                args.Graphics.FillRectangle(brush, bounds);
            using (var pen = new Pen(FlatAppearance.BorderColor))
                args.Graphics.DrawRectangle(pen, 0, 0, bounds.Width - 1, bounds.Height - 1);
            Rectangle caption = Rectangle.Inflate(bounds, -5, -2);
            if (caption.Width > 0 && caption.Height > 0)
            {
                using (var brush = new SolidBrush(ForeColor))
                using (var format = new StringFormat(StringFormatFlags.NoWrap))
                {
                    format.Alignment = StringAlignment.Center;
                    format.LineAlignment = StringAlignment.Center;
                    format.Trimming = StringTrimming.EllipsisCharacter;
                    args.Graphics.DrawString(Text, Font, brush, caption, format);
                }
            }
            if (Enabled && Focused && ShowFocusCues)
                ControlPaint.DrawFocusRectangle(args.Graphics, Rectangle.Inflate(bounds, -3, -3), ForeColor, background);
        }

        protected override void OnMouseEnter(System.EventArgs e) { base.OnMouseEnter(e); hovered = true; Invalidate(); }
        protected override void OnMouseLeave(System.EventArgs e) { base.OnMouseLeave(e); hovered = false; Invalidate(); }
        protected override void OnMouseDown(MouseEventArgs e) { base.OnMouseDown(e); Invalidate(); }
        protected override void OnMouseUp(MouseEventArgs e) { base.OnMouseUp(e); Invalidate(); }
        protected override void OnMouseCaptureChanged(System.EventArgs e) { base.OnMouseCaptureChanged(e); Invalidate(); }
        protected override void OnKeyDown(KeyEventArgs e)
        {
            base.OnKeyDown(e);
            if (e.KeyCode == Keys.Space) { keyPressed = true; Invalidate(); }
        }
        protected override void OnKeyUp(KeyEventArgs e)
        {
            base.OnKeyUp(e);
            keyPressed = false;
            Invalidate();
        }
        protected override void OnGotFocus(System.EventArgs e) { base.OnGotFocus(e); Invalidate(); }
        protected override void OnLostFocus(System.EventArgs e) { base.OnLostFocus(e); keyPressed = false; Invalidate(); }
        protected override void OnTextChanged(System.EventArgs e) { base.OnTextChanged(e); Invalidate(); }
        protected override void OnEnabledChanged(System.EventArgs e) { base.OnEnabledChanged(e); keyPressed = false; Invalidate(); }
    }

    internal sealed class SkinMenuRenderer : ToolStripProfessionalRenderer
    {
        internal SkinMenuRenderer(Skin skin) : base(new Palette(skin)) { RoundedEdges = false; }

        private sealed class Palette : ProfessionalColorTable
        {
            private readonly Skin skin;
            internal Palette(Skin skin) { this.skin = skin; UseSystemColors = false; }
            public override Color ToolStripDropDownBackground { get { return skin.Panel; } }
            public override Color ImageMarginGradientBegin { get { return skin.Panel; } }
            public override Color ImageMarginGradientMiddle { get { return skin.Panel; } }
            public override Color ImageMarginGradientEnd { get { return skin.Panel; } }
            public override Color MenuBorder { get { return skin.Border; } }
            public override Color MenuItemBorder { get { return skin.Border; } }
            public override Color MenuItemSelected { get { return skin.Plot; } }
            public override Color MenuItemSelectedGradientBegin { get { return skin.Plot; } }
            public override Color MenuItemSelectedGradientEnd { get { return skin.Plot; } }
            public override Color SeparatorDark { get { return skin.Border; } }
            public override Color SeparatorLight { get { return skin.Panel; } }
            public override Color CheckBackground { get { return skin.Accent; } }
            public override Color CheckSelectedBackground { get { return skin.Accent; } }
            public override Color CheckPressedBackground { get { return skin.Accent; } }
        }
    }
}
