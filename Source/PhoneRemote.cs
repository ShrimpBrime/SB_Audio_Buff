using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Globalization;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows.Forms;

namespace SBAB
{
    // Only predefined transport keys, never arbitrary remote keyboard input.
    internal static class PhoneMediaKeys
    {
#pragma warning disable 0649 // native ABI layout fields; only the keyboard arm is used
        [StructLayout(LayoutKind.Sequential)]
        private struct MouseInput
        { internal int X, Y; internal uint Data, Flags, Time; internal UIntPtr Extra; }
        [StructLayout(LayoutKind.Sequential)]
        private struct KeyboardInput
        { internal ushort Key, Scan; internal uint Flags, Time; internal UIntPtr Extra; }
        [StructLayout(LayoutKind.Sequential)]
        private struct HardwareInput
        { internal uint Message; internal ushort Low, High; }
        [StructLayout(LayoutKind.Explicit)]
        private struct InputUnion
        {
            [FieldOffset(0)] internal MouseInput Mouse;
            [FieldOffset(0)] internal KeyboardInput Keyboard;
            [FieldOffset(0)] internal HardwareInput Hardware;
        }
        [StructLayout(LayoutKind.Sequential)]
        private struct Input
        { internal uint Type; internal InputUnion Data; }
#pragma warning restore 0649
        [DllImport("user32.dll", SetLastError = true)]
        private static extern uint SendInput(uint count, [In] Input[] values, int size);

        internal static int NativeInputSize { get { return Marshal.SizeOf(typeof(Input)); } }

        internal static bool Send(string action)
        {
            ushort key;
            switch (action)
            {
                case "playpause": key = 0xB3; break;
                case "previous": key = 0xB1; break;
                case "next": key = 0xB0; break;
                default: return false;
            }
            var down = new Input { Type = 1, Data = new InputUnion { Keyboard = new KeyboardInput { Key = key, Flags = 1 } } };
            var up = down;
            up.Data.Keyboard.Flags = 3;
            uint sent = SendInput(2, new[] { down, up }, NativeInputSize);
            if (sent == 1) SendInput(1, new[] { up }, NativeInputSize);
            return sent == 2;
        }
    }

    internal sealed class PhoneRemotePreset
    {
        internal readonly string Key;
        internal readonly TuningPreset Preset;
        internal PhoneRemotePreset(string key, TuningPreset preset) { Key = key; Preset = preset; }

        internal static PhoneRemotePreset[] List(TuningPreset[] custom)
        {
            return TuningPreset.BuiltIns.Select((p, i) => new PhoneRemotePreset("b" + i.ToString(CultureInfo.InvariantCulture), p))
                .Concat(custom.Take(256).Select(p => new PhoneRemotePreset("c" + Convert.ToBase64String(Encoding.UTF8.GetBytes(p.Name)), p)))
                .ToArray();
        }
    }

    // Small JSON response without another runtime dependency. Names are escaped,
    // and the browser uses textContent, never HTML insertion.
    internal sealed class PhoneRemoteState
    {
        internal bool PcReady, EqAvailable, Bypass, DirectEq, Receiver, Limiter;
        internal int EffectMode, EffectAmount, EffectMask, SleepMinutes, SleepRemaining, MorePresets;
        internal double Reduction;
        internal string EqTarget = "", ActivePreset = "";
        internal PhoneRemotePreset[] Presets = new PhoneRemotePreset[0];
        internal MixerSnapshot Master;

        private static string Q(string value)
        {
            var b = new StringBuilder("\"");
            foreach (char ch in value ?? "")
            {
                if (ch == '"' || ch == '\\') b.Append('\\').Append(ch);
                else if (ch < 32 || char.IsSurrogate(ch)) b.Append("\\u").Append(((int)ch).ToString("x4", CultureInfo.InvariantCulture));
                else b.Append(ch);
            }
            return b.Append('"').ToString();
        }
        private static string B(bool value) { return value ? "true" : "false"; }
        private static string N(int value) { return value.ToString(CultureInfo.InvariantCulture); }

        internal PhoneRemoteReply Reply()
        {
            var master = Master == null ? null : Master.Master;
            string json = "{\"pcReady\":" + B(PcReady) + ",\"eqAvailable\":" + B(EqAvailable) +
                ",\"eqTarget\":" + Q(EqTarget) + ",\"activePreset\":" + Q(ActivePreset) +
                ",\"bypass\":" + B(Bypass) + ",\"directEq\":" + B(DirectEq) +
                ",\"effectMode\":" + N(EffectMode) + ",\"effectAmount\":" + N(EffectAmount) +
                ",\"effectMask\":" + N(EffectMask) + ",\"sleepMinutes\":" + N(SleepMinutes) +
                ",\"sleepRemaining\":" + N(SleepRemaining) + ",\"receiver\":" + B(Receiver) +
                ",\"limiter\":" + B(Limiter) + ",\"reduction\":" + Reduction.ToString("0.0", CultureInfo.InvariantCulture) +
                ",\"masterVolume\":" + (master == null ? "null" : N(master.Volume)) +
                ",\"muted\":" + (master == null ? "null" : B(master.AllMuted)) +
                ",\"masterOutput\":" + Q(Master == null ? "" : Master.EndpointName) +
                ",\"masterError\":" + Q(Master == null ? "" : Master.Message) +
                ",\"morePresets\":" + N(MorePresets) +
                ",\"presets\":[" + string.Join(",", Presets.Select(p =>
                    "{\"key\":" + Q(p.Key) + ",\"name\":" + Q(p.Preset.ToString()) + "}").ToArray()) + "]}";
            return new PhoneRemoteReply("200 OK", json, "application/json; charset=utf-8");
        }
    }

    internal sealed partial class MainForm
    {
        private bool PhoneRemotePcReady()
        {
            return IsWindowEnabled(Handle) && !devices.DroppedDown && !presetChoices.DroppedDown &&
                !effectChoices.DroppedDown && (settingsMenu == null || !settingsMenu.Visible) &&
                (trayMenu == null || !trayMenu.Visible) &&
                (config == null || config.Settings == null || config.Settings.SignalCheck == 0);
        }

        private void ReadPhoneRemoteTuning(PhoneRemoteState state)
        {
            state.PcReady = PhoneRemotePcReady();
            state.EqAvailable = state.PcReady && TrayCanControl();
            var target = devices.SelectedItem as Endpoint;
            state.EqTarget = target == null ? "" : target.Name;
            var current = config == null ? null : config.Settings;
            if (current != null)
            {
                state.Bypass = current.Bypass;
                state.EffectMode = (int)current.Space;
                state.EffectAmount = current.SpaceAmount;
                state.ActivePreset = ActiveTuningName(current, null);
            }
            for (int i = 0; i < SpaceEffects.Names.Length; i++)
                if (SpaceModeAvailable((SpaceMode)i)) state.EffectMask |= 1 << i;
            state.Presets = PhoneRemotePreset.List(customPresets);
            state.MorePresets = Math.Max(0, customPresets.Length - 256);
        }

        private PhoneRemoteReply ApplyPhoneRemoteTuning(PhoneRemoteCommand command)
        {
            if (!PhoneRemotePcReady()) return PhoneRemoteReply.Unavailable("PC is busy with a menu or audio check.");
            if (command.Kind == "playpause" || command.Kind == "previous" || command.Kind == "next")
                return PhoneMediaKeys.Send(command.Kind) ? PhoneRemoteReply.Ok("Media key sent to Windows.")
                    : PhoneRemoteReply.Unavailable("Windows did not accept the media key.");
            EqSettings current = ActiveTuningForEdit();
            if (current == null) return PhoneRemoteReply.Unavailable("Connect an available EQ target and save tuning first.");
            var next = current.Copy();
            TuningPreset preset = null;
            string message;
            switch (command.Kind)
            {
                case "preset":
                    var match = PhoneRemotePreset.List(customPresets).FirstOrDefault(p => p.Key == command.Key);
                    if (match == null) return PhoneRemoteReply.Unavailable("Preset no longer available. Refresh.");
                    preset = match.Preset;
                    next.Bands = (int[])preset.Settings.Bands.Clone();
                    next.Tones = (int[])preset.Settings.Tones.Clone();
                    next.Trim = preset.Settings.Trim;
                    next.Bypass = false;
                    message = "Applied " + preset.Name + ".";
                    break;
                case "bypass":
                    next.Bypass = command.Value != 0;
                    message = next.Bypass ? "EQ bypassed." : "EQ enabled.";
                    break;
                case "effect":
                    var mode = (SpaceMode)command.Value;
                    if (!SpaceModeAvailable(mode))
                        return PhoneRemoteReply.Unavailable("Install the effect add-on on the PC first.");
                    next.Space = mode;
                    next.SpaceAmount = command.Amount;
                    message = "Sound effect saved.";
                    break;
                default: return PhoneRemoteReply.Unavailable("Unsupported audio command.");
            }
            // Commit the real settings before updating either UI or phone DSP.
            // This also shares the existing Undo stack and keeps other controls intact.
            CommitSnapshot(current, next, message);
            if (config == null || config.Settings == current)
                return PhoneRemoteReply.Unavailable("Tuning not saved. Check SBAB on the PC.");
            if (preset != null)
            {
                if (!presetChoices.Items.Contains(preset)) presetCategories.SelectedIndex = (int)preset.Category;
                presetChoices.SelectedItem = preset;
            }
            return PhoneRemoteReply.Ok(message);
        }
    }

    internal sealed partial class PhoneSpeakerDialog
    {
        private readonly CheckBox remoteAllowed = new CheckBox();
        private readonly Action<PhoneRemoteState> readRemote;
        private readonly Func<PhoneRemoteCommand, PhoneRemoteReply> applyRemote;
        private MixerEngine remoteMaster;
        private PhoneReceiverSession remoteMasterOwner;
        private long lastRemoteRequest, nextMasterAttempt;
        private double remoteReduction;

        internal bool RemoteAllowed { get { return server != null && server.Remote.Enabled; } }
        internal void DisableRemote() { remoteAllowed.Checked = false; }

        private void AddRemoteOptions(TableLayoutPanel panel, Skin skin)
        {
            remoteAllowed.Text = "Allow phone remote control";
            remoteAllowed.Dock = DockStyle.Fill;
            remoteAllowed.Margin = Padding.Empty;
            remoteAllowed.Checked = false;
            remoteAllowed.Enabled = false;
            remoteAllowed.AccessibleDescription = "Off by default for each server. Only the first active receiver controls PC audio while enabled.";
            remoteAllowed.CheckedChanged += delegate
            {
                if (server != null) server.Remote.SetEnabled(remoteAllowed.Checked);
                remoteReduction = 0;
                if (!remoteAllowed.Checked) ReleaseRemoteMaster();
            };
            panel.Controls.Add(remoteAllowed, 0, 3);
            panel.Controls.Add(new Label { Dock = DockStyle.Fill, Margin = Padding.Empty, ForeColor = skin.Muted,
                Text = "First receiver controls PC audio. Trusted LAN only.",
                Font = new Font("Segoe UI", 9F) }, 0, 4);
        }

        private void ReleaseRemoteMaster()
        {
            if (remoteMaster != null) { remoteMaster.Dispose(); remoteMaster = null; }
            remoteMasterOwner = null;
            remoteReduction = 0;
            nextMasterAttempt = 0;
        }

        private void ResetRemoteOptions()
        {
            remoteAllowed.Checked = false;
            remoteAllowed.Enabled = false;
            ReleaseRemoteMaster();
        }

        private void ProcessRemoteRequests()
        {
            var session = server;
            if (session == null || !session.Remote.Enabled)
            {
                if (remoteMaster != null) ReleaseRemoteMaster();
                return;
            }
            if (remoteMaster != null && (remoteMasterOwner == null || !remoteMasterOwner.CanControl)) ReleaseRemoteMaster();
            var ticket = session.Remote.Take();
            long now = Stopwatch.GetTimestamp();
            if (ticket == null)
            {
                // Only poll the master if a remote panel is actually using it.
                if (remoteMaster != null && now - lastRemoteRequest > 15 * Stopwatch.Frequency) ReleaseRemoteMaster();
                return;
            }
            PhoneRemoteReply reply;
            try
            {
                if (session.IsStopped || ticket.Owner == null || !session.Remote.IsCurrent(ticket))
                    reply = PhoneRemoteReply.Forbidden();
                else
                {
                    lastRemoteRequest = now;
                    reply = ExecuteRemoteRequest(session, ticket.Command, now, ticket.Owner);
                }
            }
            catch (Exception) { reply = PhoneRemoteReply.Unavailable("PC audio action unavailable. Check SBAB."); }
            session.Remote.Complete(ticket, reply);
        }

        private PhoneRemoteReply ExecuteRemoteRequest(PhoneAudioServer session, PhoneRemoteCommand command, long now, PhoneReceiverSession owner)
        {
            if (!owner.CanControl) return PhoneRemoteReply.Forbidden();
            if (remoteMaster != null && remoteMasterOwner != owner) ReleaseRemoteMaster();
            if (command.Kind == "stop")
                return new PhoneRemoteReply("200 OK", "Stopping phone server.", stop: true);
            var state = new PhoneRemoteState();
            readRemote(state);
            if (command.Kind == "state")
            {
                if (remoteMaster == null && now >= nextMasterAttempt)
                {
                    nextMasterAttempt = now + 3 * Stopwatch.Frequency;
                    try
                    {
                        remoteMaster = MixerEngine.CreateRemoteMasterOnly(() => !session.IsStopped && session.Remote.Enabled && owner.CanControl);
                        remoteMasterOwner = owner;
                    }
                    catch (InvalidOperationException) { }
                }
                state.Master = remoteMaster == null ? null : remoteMaster.Latest;
                state.DirectEq = directEq.Checked;
                state.Receiver = session.HasReceiver;
                var tuning = directEq.Checked ? tuningSource() : PhoneTuning.Raw;
                state.Limiter = tuning.Active && tuning.Limiter;
                state.Reduction = state.Receiver && state.Limiter ? remoteReduction : 0;
                remoteReduction = 0;
                state.SleepMinutes = SleepMinutes[Math.Max(0, sleepChoice.SelectedIndex)];
                state.SleepRemaining = session.SleepRemainingSeconds;
                return state.Reply();
            }
            if (command.Kind == "sleep")
            {
                int index = Array.IndexOf(SleepMinutes, command.Value);
                if (index < 0) return PhoneRemoteReply.Unavailable("Invalid sleep time.");
                if (sleepChoice.SelectedIndex == index) ApplySleepSetting(); // explicitly re-arm
                else sleepChoice.SelectedIndex = index;
                return PhoneRemoteReply.Ok(command.Value == 0 ? "Sleep timer off." : "Sleep timer armed.");
            }
            if (!state.PcReady) return PhoneRemoteReply.Unavailable("PC busy with an audio check or menu.");
            if (command.Kind == "volume" || command.Kind == "mute")
            {
                var master = remoteMaster == null ? null : remoteMaster.Latest;
                if (master == null || master.Master == null || master.EndpointId == null)
                    return PhoneRemoteReply.Unavailable("Windows master unavailable. Refresh and retry.");
                long number = remoteMaster.Set(master.EndpointId, master.Master,
                    command.Kind == "volume" ? (int?)command.Value : null,
                    command.Kind == "mute" ? (bool?)(command.Value != 0) : null);
                return number != 0 ? PhoneRemoteReply.Ok("Windows volume change requested; reading back.")
                    : PhoneRemoteReply.Unavailable("Windows output changed. Refresh and retry.");
            }
            return applyRemote(command);
        }
    }
}
