using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace SBAB
{
    internal sealed class ResponseGraph : Control
    {
        private int[] gains = new int[EqSettings.Frequencies.Length];
        private bool bypass = true;
        private bool available;
        private readonly float[] spectrum = new float[SpectrumAnalyzer.Points];
        private float peak = SpectrumAnalyzer.PeakFloor;
        private string monitorStatus = "Select an output";
        private string monitorSource;
        private bool showSpectrum;
        private Skin skin = Skin.Choices[0];

        internal ResponseGraph()
        {
            DoubleBuffered = true;
            ApplySkin(skin);
            AccessibleName = "Effective equalizer curve, playback spectrum and loopback peak";
            ClearSpectrum();
        }

        internal void ApplySkin(Skin selected)
        {
            skin = selected;
            BackColor = skin.Plot;
            ForeColor = skin.Muted;
            Invalidate();
        }

        internal void SetCurve(int[] values, bool isBypassed, bool isAvailable)
        {
            gains = values;
            bypass = isBypassed;
            available = isAvailable;
            Invalidate();
        }

        internal void SetPlayback(PlaybackFrame frame, string fallback, string source, bool reset)
        {
            if (reset || monitorSource != source)
            {
                ClearSpectrum();
                monitorStatus = null;
                monitorSource = source;
            }
            string nextStatus = frame == null ? fallback : frame.Status;
            if (frame == null || frame.Spectrum == null)
            {
                if (!showSpectrum && monitorStatus == nextStatus) return;
                ClearSpectrum();
                monitorStatus = nextStatus;
                Invalidate();
                return;
            }

            for (int index = 0; index < spectrum.Length; index++)
                spectrum[index] = Math.Max(frame.Spectrum[index], spectrum[index] - 4f);
            peak = Math.Max(frame.Peak, peak - 4f);
            monitorStatus = nextStatus;
            showSpectrum = true;
            Invalidate();
        }

        private void ClearSpectrum()
        {
            for (int index = 0; index < spectrum.Length; index++)
                spectrum[index] = SpectrumAnalyzer.SpectrumFloor;
            peak = SpectrumAnalyzer.PeakFloor;
            showSpectrum = false;
        }

        protected override void OnPaint(PaintEventArgs args)
        {
            base.OnPaint(args);
            Graphics canvas = args.Graphics;
            canvas.SmoothingMode = SmoothingMode.AntiAlias;
            float scale = canvas.DpiX / 96f;
            float left = 45 * scale;
            float top = 44 * scale;
            float right = Width - 20 * scale;
            float bottom = Height - 10 * scale;
            if (right <= left || bottom <= top) return;
            float center = (top + bottom) / 2;

            using (var text = new SolidBrush(ForeColor))
            using (var grid = new Pen(Color.FromArgb(128, skin.Border)))
            using (var zero = new Pen(skin.Border))
            using (var curve = new Pen(available && !bypass ? skin.Accent : skin.Muted, 2 * scale))
            {
                string label = !available ? "EQ curve  ·  Disconnected" : bypass ? "EQ curve  ·  Bypassed" : "EQ curve  ·  Before preamp";
                canvas.DrawString(label, Font, text, left, 4 * scale);
                DrawMonitor(canvas, scale, left, right, text);
                for (int db = -18; db <= 18; db += 9)
                {
                    float y = center - db * (bottom - top) / 36;
                    canvas.DrawLine(db == 0 ? zero : grid, left, y, right, y);
                    if (db % 18 == 0)
                        canvas.DrawString(db.ToString("+0;-0;0"), Font, text, 5 * scale, y - 8 * scale);
                }

                var points = new PointF[gains.Length];
                double low = Math.Log(EqSettings.Frequencies[0]);
                double span = Math.Log(EqSettings.Frequencies[gains.Length - 1]) - low;
                for (int band = 0; band < gains.Length; band++)
                {
                    float x = left + (right - left) * (float)((Math.Log(EqSettings.Frequencies[band]) - low) / span);
                    canvas.DrawLine(grid, x, top, x, bottom);
                    float y = available && !bypass ? center - gains[band] * (bottom - top) / 36 : center;
                    points[band] = new PointF(x, y);
                }
                if (showSpectrum)
                    DrawSpectrum(canvas, left, right, top, bottom);
                canvas.DrawLines(curve, points);
            }
        }

        private void DrawMonitor(Graphics canvas, float scale, float left, float right, Brush text)
        {
            // The spectrum source gets its own line, so it stays visible in the narrower EQ card.
            float labelY = 22 * scale;
            string source = monitorSource ?? "Playback";
            string legend = !showSpectrum
                ? (string.IsNullOrEmpty(monitorSource) ? (monitorStatus ?? "Live spectrum off") : source + " · " + (monitorStatus ?? "Waiting"))
                : source + (monitorStatus == "Silent" ? " · Silent" : " spectrum");
            using (var sourceBrush = new SolidBrush(showSpectrum ? skin.Spectrum : skin.Muted))
            using (var format = new StringFormat { Trimming = StringTrimming.EllipsisCharacter,
                FormatFlags = StringFormatFlags.NoWrap })
            {
                canvas.DrawString(legend, Font, sourceBrush,
                    new RectangleF(left, labelY, Math.Max(0, right - left), 21 * scale), format);
            }
            if (!showSpectrum) return;

            float meterWidth = 76 * scale;
            float x = right - meterWidth;
            float y = 10 * scale;
            float fraction = Math.Max(0, Math.Min(1, (peak + 60) / 60));
            string level = peak <= SpectrumAnalyzer.PeakFloor ? "— dBFS" : peak.ToString("0") + " dBFS";
            string readout = (monitorSource == "Phone stream" ? "Phone peak  " : "Loopback peak  ") + level;
            float readoutX = x - canvas.MeasureString(readout, Font).Width - 8 * scale;
            using (var track = new SolidBrush(Color.FromArgb(128, skin.Border)))
            using (var meter = new SolidBrush(peak >= -1 ? Skin.Warning : skin.Accent))
            {
                // Keep the EQ legend and peak readout from colliding on small windows.
                if (readoutX >= left + 218 * scale)
                {
                    canvas.DrawString(readout, Font, text, readoutX, 4 * scale);
                    canvas.FillRectangle(track, x, y, meterWidth, 8 * scale);
                    canvas.FillRectangle(meter, x, y, meterWidth * fraction, 8 * scale);
                }
                else
                {
                    float width = canvas.MeasureString(readout, Font).Width;
                    if (right - width >= left + 218 * scale)
                        canvas.DrawString(readout, Font, text, right - width, 4 * scale);
                }
            }
        }

        private void DrawSpectrum(Graphics canvas, float left, float right, float top, float bottom)
        {
            var points = new PointF[spectrum.Length + 2];
            points[0] = new PointF(left, bottom);
            for (int index = 0; index < spectrum.Length; index++)
            {
                float scaled = Math.Max(0, Math.Min(1, (spectrum[index] - SpectrumAnalyzer.SpectrumFloor) /
                    -SpectrumAnalyzer.SpectrumFloor));
                float x = left + (right - left) * index / (spectrum.Length - 1);
                points[index + 1] = new PointF(x, bottom - scaled * (bottom - top));
            }
            points[points.Length - 1] = new PointF(right, bottom);
            using (var fill = new LinearGradientBrush(new RectangleF(left, top, right - left, bottom - top),
                Color.FromArgb(115, skin.Spectrum), Color.FromArgb(18, skin.Spectrum), LinearGradientMode.Vertical))
            using (var outline = new Pen(Color.FromArgb(180, skin.Spectrum)))
            {
                canvas.FillPolygon(fill, points);
                canvas.DrawLines(outline, points);
            }
        }
    }

    internal sealed class ReductionBar : Control
    {
        private int reduction;

        internal ReductionBar()
        {
            DoubleBuffered = true;
            AccessibleRole = AccessibleRole.Indicator;
        }

        internal int Value
        {
            get { return reduction; }
            set
            {
                if (reduction == value) return;
                reduction = value;
                Invalidate();
            }
        }

        protected override void OnPaint(PaintEventArgs args)
        {
            base.OnPaint(args);
            using (var fill = new SolidBrush(ForeColor))
                args.Graphics.FillRectangle(fill, 0, 0, Width * reduction / LimiterTelemetry.MeterMaximum, Height);
        }
    }
}
