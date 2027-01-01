using System;
using System.Windows.Forms;

namespace SBAB
{
    // Two temporary EQ curves. Both are bound to the same endpoint, and never
    // contain routing, effects, mute, balance, limiter or bypass preferences.
    internal sealed class TuningComparison
    {
        private Guid device;
        private EqSettings a, b;

        internal void Capture(bool slotB, EqSettings current)
        {
            if (current == null || current.Device == Guid.Empty || current.SignalCheck != 0)
                throw new ArgumentException("An active EQ target is required.");
            if (device != current.Device) { a = b = null; device = current.Device; }
            var copy = new EqSettings { Device = current.Device, Trim = current.Trim,
                Bands = (int[])current.Bands.Clone(), Tones = (int[])current.Tones.Clone() };
            if (slotB) b = copy; else a = copy;
        }

        internal bool Has(bool slotB, EqSettings current)
        {
            return current != null && current.Device == device && current.SignalCheck == 0 && (slotB ? b : a) != null;
        }

        internal bool Matches(bool slotB, EqSettings current)
        {
            return Has(slotB, current) && OutputTuning.SameCurve(current, slotB ? b : a);
        }

        internal EqSettings Apply(bool slotB, EqSettings current)
        {
            if (!Has(slotB, current)) return null;
            var curve = slotB ? b : a;
            return new EqSettings
            {
                Device = current.Device, Bypass = current.Bypass, Trim = curve.Trim,
                Bands = (int[])curve.Bands.Clone(), Tones = (int[])curve.Tones.Clone(),
                Limiter = current.Limiter, LimiterRevision = current.LimiterRevision,
                Space = current.Space, SpaceAmount = current.SpaceAmount,
                Balance = current.Balance, Mono = current.Mono
            };
        }

        internal static EqSettings Defaults(EqSettings current)
        {
            if (current == null || current.SignalCheck != 0 || current.Device == Guid.Empty)
                throw new ArgumentException("An active EQ target is required.");
            // Neutral, bypassed SBAB state; leave the target attached and never
            // modify Windows volume, device recall, stored profiles or APO config outside SBAB.
            return new EqSettings { Device = current.Device, LimiterRevision = current.LimiterRevision };
        }
    }

    internal sealed partial class MainForm
    {
        private readonly TuningComparison comparison = new TuningComparison();

        private ToolStripMenuItem BuildComparisonMenu()
        {
            var menu = new ToolStripMenuItem("A/B comparison") { ForeColor = Ink };
            EqSettings current = config == null ? null : config.Settings;
            bool enabled = TrayCanControl();
            menu.DropDownItems.Add(new ToolStripMenuItem("Capture current as A", null, delegate { CaptureComparison(false); })
                { Enabled = enabled, ForeColor = Ink });
            menu.DropDownItems.Add(new ToolStripMenuItem("Capture current as B", null, delegate { CaptureComparison(true); })
                { Enabled = enabled, ForeColor = Ink });
            menu.DropDownItems.Add(new ToolStripSeparator());
            menu.DropDownItems.Add(new ToolStripMenuItem("Apply A", null, delegate { ApplyComparison(false); })
                { Enabled = enabled && comparison.Has(false, current), Checked = comparison.Matches(false, current), ForeColor = Ink });
            menu.DropDownItems.Add(new ToolStripMenuItem("Apply B", null, delegate { ApplyComparison(true); })
                { Enabled = enabled && comparison.Has(true, current), Checked = comparison.Matches(true, current), ForeColor = Ink });
            menu.DropDownItems.Add(new ToolStripMenuItem("Switch A/B", null, delegate { SwitchComparison(); })
                { Enabled = enabled && comparison.Has(false, current) && comparison.Has(true, current), ForeColor = Ink });
            return menu;
        }

        private EqSettings ActiveTuningForEdit()
        {
            if (!TrayCanControl()) { status.Text = "Connect an available EQ target first."; return null; }
            if (dirty && !Save()) return null;
            return config.Settings;
        }

        private void CaptureComparison(bool slotB)
        {
            var current = ActiveTuningForEdit();
            if (current == null) return;
            comparison.Capture(slotB, current);
            status.Text = "Captured EQ curve " + (slotB ? "B" : "A") + " for this output.";
        }

        private void ApplyComparison(bool slotB)
        {
            var current = ActiveTuningForEdit();
            if (current == null) return;
            ApplyComparison(slotB, current);
        }

        private void ApplyComparison(bool slotB, EqSettings current)
        {
            var next = comparison.Apply(slotB, current);
            if (next == null) { status.Text = "Capture this A/B slot for the selected output first."; return; }
            CommitSnapshot(current, next, "Applied EQ curve " + (slotB ? "B" : "A") +
                (next.Bypass ? " · EQ is bypassed." : "."));
        }

        private void SwitchComparison()
        {
            var current = ActiveTuningForEdit();
            if (current == null) return;
            if (!comparison.Has(false, current) || !comparison.Has(true, current)) return;
            ApplyComparison(comparison.Matches(false, current), current);
        }

        private void RestoreDefaults()
        {
            var current = ActiveTuningForEdit();
            if (current == null) return;
            if (MessageBox.Show(this, "Restore neutral tuning for the current EQ target?\n\n" +
                "Bands, tone, trim, balance and mono reset. Effects and limiter turn off; SBAB EQ becomes bypassed.\n\n" +
                "Saved profiles, remembered outputs, appearance and Windows volume will not change. You can use Undo.",
                "Restore defaults", MessageBoxButtons.YesNo, MessageBoxIcon.Question,
                MessageBoxDefaultButton.Button2) != DialogResult.Yes) return;
            // Modal dialog blocks recall; revalidate when it closes.
            Guid confirmedDevice = current.Device;
            current = ActiveTuningForEdit();
            if (current == null || current.Device != confirmedDevice) return;
            CommitSnapshot(current, TuningComparison.Defaults(current), "Neutral tuning restored · EQ bypassed.");
        }

        private void CommitSnapshot(EqSettings previous, EqSettings next, string message)
        {
            if (!TrayCanControl() || config.Settings != previous || previous.Device != next.Device) return;
            try
            {
                // Commit before updating UI (as Undo does). A failed disk write
                // does not publish a new EQ curve into the phone DSP.
                config = config.Write(configPath, next);
                history.Record(previous, next, 0);
                lastSlider = null; sliderGesture = 0;
                LoadTuning(next);
                SyncControls();
                status.Text = message;
            }
            catch (Exception error) { ShowProblem(error); }
        }
    }
}
