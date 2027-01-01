using System;
using System.Drawing;
using System.Windows.Forms;

namespace SBAB
{
    internal sealed class TuningSlider : TrackBar
    {
        private const int LeftDown = 0x0201;
        private const int LeftUp = 0x0202;
        private const int LeftDoubleClick = 0x0203;
        private const int WmMouseMove = 0x0200;
        private const int CaptureChanged = 0x0215;
        private bool pressed;
        private bool moved;
        private bool priorClick;
        private bool suppressRelease;
        private int pressTime;
        private Point pressPoint;

        internal event Action<bool> EditStarted;
        internal event Action EditEnded;

        protected override void WndProc(ref Message message)
        {
            if (message.Msg == LeftDown || message.Msg == LeftDoubleClick)
            {
                int now = Environment.TickCount;
                Point point = MousePosition;
                bool doubleClick = priorClick && !MovedFromPress(point) &&
                    unchecked((uint)(now - pressTime)) <= (uint)SystemInformation.DoubleClickTime;
                var started = EditStarted;
                if (started != null) started(doubleClick);
                priorClick = false;
                if (doubleClick)
                {
                    suppressRelease = true;
                    Focus();
                    Value = 0;
                    EndEdit();
                    return;
                }

                pressed = true;
                moved = false;
                pressTime = now;
                pressPoint = point;
            }
            else if (message.Msg == WmMouseMove && pressed)
                moved |= MovedFromPress(MousePosition);
            else if (message.Msg == LeftUp)
            {
                if (suppressRelease)
                {
                    suppressRelease = false;
                    return;
                }
                if (pressed)
                {
                    // Clear pressed before forwarding. The native control may report loss of capture.
                    pressed = false;
                    priorClick = !moved && !MovedFromPress(MousePosition);
                    base.WndProc(ref message);
                    EndEdit();
                    return;
                }
            }
            else if (message.Msg == CaptureChanged && pressed)
            {
                pressed = false;
                priorClick = false;
                EndEdit();
            }

            base.WndProc(ref message);
        }

        private bool MovedFromPress(Point point)
        {
            Size tolerance = SystemInformation.DoubleClickSize;
            return Math.Abs(point.X - pressPoint.X) > tolerance.Width / 2 ||
                Math.Abs(point.Y - pressPoint.Y) > tolerance.Height / 2;
        }

        private void EndEdit()
        {
            var ended = EditEnded;
            if (ended != null) ended();
        }
    }
}
