using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;

namespace SBAB
{
    // Native Windows Core Audio interfaces. Slots are in native vtable order.
    // All activation, enumerating, reads, writes and releases happen on one MTA worker.
    internal sealed class MixerNative
    {
        [ComImport, Guid("77AA99A0-1BD6-484F-8BC7-2C654C9A9B6F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface ISessionManager2
        {
            [PreserveSig] int GetAudioSessionControl(IntPtr sessionGuid, uint flags, out IntPtr control);
            [PreserveSig] int GetSimpleAudioVolume(IntPtr sessionGuid, uint flags, out IntPtr volume);
            [PreserveSig] int GetSessionEnumerator(out IntPtr enumerator);
        }

        [ComImport, Guid("E2F5BB11-0570-40CA-ACDD-3AA01277DEE8"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface ISessionEnumerator
        {
            [PreserveSig] int GetCount(out int count);
            [PreserveSig] int GetSession(int index, out IntPtr control);
        }

        [ComImport, Guid("BFB7FF88-7239-4FC9-8FA2-07C950BE9C6D"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface ISessionControl2
        {
            [PreserveSig] int GetState(out int state);
            [PreserveSig] int GetDisplayName(out IntPtr name);
            [PreserveSig] int SetDisplayName([MarshalAs(UnmanagedType.LPWStr)] string name, ref Guid context);
            [PreserveSig] int GetIconPath(out IntPtr path);
            [PreserveSig] int SetIconPath([MarshalAs(UnmanagedType.LPWStr)] string path, ref Guid context);
            [PreserveSig] int GetGroupingParam(out Guid grouping);
            [PreserveSig] int SetGroupingParam(ref Guid grouping, ref Guid context);
            [PreserveSig] int RegisterAudioSessionNotification(IntPtr notification);
            [PreserveSig] int UnregisterAudioSessionNotification(IntPtr notification);
            [PreserveSig] int GetSessionIdentifier(out IntPtr identifier);
            [PreserveSig] int GetSessionInstanceIdentifier(out IntPtr identifier);
            [PreserveSig] int GetProcessId(out uint pid);
            [PreserveSig] int IsSystemSoundsSession();
            [PreserveSig] int SetDuckingPreference([MarshalAs(UnmanagedType.Bool)] bool optOut);
        }

        [ComImport, Guid("87CE5498-68D6-44E5-9215-6DA47EF883D8"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface ISimpleAudioVolume
        {
            [PreserveSig] int SetMasterVolume(float volume, ref Guid context);
            [PreserveSig] int GetMasterVolume(out float volume);
            [PreserveSig] int SetMute([MarshalAs(UnmanagedType.Bool)] bool muted, ref Guid context);
            [PreserveSig] int GetMute([MarshalAs(UnmanagedType.Bool)] out bool muted);
        }

        [ComImport, Guid("5CDF2C82-841E-4546-9722-0CF74078229A"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IEndpointVolume
        {
            [PreserveSig] int RegisterControlChangeNotify(IntPtr notification);
            [PreserveSig] int UnregisterControlChangeNotify(IntPtr notification);
            [PreserveSig] int GetChannelCount(out uint count);
            [PreserveSig] int SetMasterVolumeLevel(float level, ref Guid context);
            [PreserveSig] int SetMasterVolumeLevelScalar(float level, ref Guid context);
            [PreserveSig] int GetMasterVolumeLevel(out float level);
            [PreserveSig] int GetMasterVolumeLevelScalar(out float level);
            [PreserveSig] int SetChannelVolumeLevel(uint channel, float level, ref Guid context);
            [PreserveSig] int SetChannelVolumeLevelScalar(uint channel, float level, ref Guid context);
            [PreserveSig] int GetChannelVolumeLevel(uint channel, out float level);
            [PreserveSig] int GetChannelVolumeLevelScalar(uint channel, out float level);
            [PreserveSig] int SetMute([MarshalAs(UnmanagedType.Bool)] bool muted, ref Guid context);
            [PreserveSig] int GetMute([MarshalAs(UnmanagedType.Bool)] out bool muted);
        }

        private sealed class Identity
        {
            internal readonly string Key, Name;
            internal Identity(string key, string name) { Key = key; Name = name; }
        }

        private readonly Dictionary<string, Identity> identities = new Dictionary<string, Identity>(StringComparer.Ordinal);
        private string lastEndpointId, lastEndpointName;
        private Guid context = Guid.NewGuid(); // only used to identify SBAB writes; not a routing change

        private static void Check(int hr) { Marshal.ThrowExceptionForHR(hr); }

        private static T Take<T>(IntPtr pointer) where T : class
        {
            if (pointer == IntPtr.Zero) throw new InvalidOperationException("Windows returned an empty audio interface.");
            try { return (T)Marshal.GetObjectForIUnknown(pointer); }
            finally { Marshal.Release(pointer); }
        }

        private static T Activate<T>(AudioEndpoints.IDevice device) where T : class
        {
            Guid iid = typeof(T).GUID;
            IntPtr pointer;
            int hr = device.Activate(ref iid, 23, IntPtr.Zero, out pointer); // CLSCTX_ALL
            if (hr < 0) { if (pointer != IntPtr.Zero) Marshal.Release(pointer); Check(hr); }
            return Take<T>(pointer);
        }

        // One-shot master action requested by a registered global hotkey.
        // Resolve the current multimedia default each time; never change routing.
        internal static string AdjustDefaultMaster(int delta, bool toggleMute)
        {
            string endpoint = AudioEndpoints.DefaultPlaybackId();
            if (string.IsNullOrEmpty(endpoint)) throw new InvalidOperationException("No default Windows playback device.");
            var device = AudioEndpoints.Open(endpoint);
            try
            {
                var volume = Activate<IEndpointVolume>(device);
                try
                {
                    Guid context = Guid.NewGuid();
                    if (toggleMute)
                    {
                        bool muted;
                        Check(volume.GetMute(out muted));
                        Check(volume.SetMute(!muted, ref context));
                        return muted ? "Default Windows output unmuted." : "Default Windows output muted.";
                    }
                    float level;
                    Check(volume.GetMasterVolumeLevelScalar(out level));
                    Check(volume.SetMasterVolumeLevelScalar(MixerNumbers.Scalar(MixerNumbers.Percent(level) + delta), ref context));
                    Check(volume.GetMasterVolumeLevelScalar(out level));
                    return "Default Windows master volume: " + MixerNumbers.Percent(level) + "%.";
                }
                finally { Marshal.ReleaseComObject(volume); }
            }
            finally { Marshal.ReleaseComObject(device); }
        }

        private static string ReadInstance(ISessionControl2 control)
        {
            IntPtr pointer = IntPtr.Zero;
            try
            {
                Check(control.GetSessionInstanceIdentifier(out pointer));
                return pointer == IntPtr.Zero ? null : Marshal.PtrToStringUni(pointer);
            }
            finally { if (pointer != IntPtr.Zero) Marshal.FreeCoTaskMem(pointer); }
        }

        private static string ReadDisplay(ISessionControl2 control)
        {
            IntPtr pointer = IntPtr.Zero;
            try
            {
                if (control.GetDisplayName(out pointer) < 0 || pointer == IntPtr.Zero) return null;
                string name = Marshal.PtrToStringUni(pointer);
                // Resource IDs are not human-readable names.
                if (string.IsNullOrWhiteSpace(name) || name[0] == '@') return null;
                Guid unused;
                return Guid.TryParse(name, out unused) ? null : name.Trim();
            }
            finally { if (pointer != IntPtr.Zero) Marshal.FreeCoTaskMem(pointer); }
        }

        private static string Friendly(string processName)
        {
            switch (processName.ToLowerInvariant())
            {
                case "chrome": return "Google Chrome";
                case "msedge": return "Microsoft Edge";
                case "firefox": return "Mozilla Firefox";
                case "discord": return "Discord";
                case "spotify": return "Spotify";
                case "vlc": return "VLC media player";
                case "steam": return "Steam";
                case "explorer": return "Windows Explorer";
                default: return processName;
            }
        }

        private static bool IsHost(string name)
        {
            switch (name.ToLowerInvariant())
            {
                case "svchost": case "audiodg": case "applicationframehost":
                case "runtimebroker": case "dllhost": case "rundll32":
                    return true;
                default: return false;
            }
        }

        private Identity Identify(ISessionControl2 control, string instance)
        {
            Identity found;
            if (identities.TryGetValue(instance, out found)) return found;

            int system = control.IsSystemSoundsSession();
            Check(system);
            if (system == 0) found = new Identity("system", "System sounds");
            else
            {
                uint pid;
                int result = control.GetProcessId(out pid);
                Check(result);
                string display = ReadDisplay(control);
                // A cross-process session belongs to more than a single process. Do not
                // infer ownership or merge it with unrelated process rows.
                if (result != 0 || pid == 0 || pid > int.MaxValue)
                    found = new Identity("session:" + instance, display ?? "Shared audio session");
                else
                {
                    string processName = null, path = null;
                    try
                    {
                        using (Process process = Process.GetProcessById((int)pid))
                        {
                            processName = process.ProcessName;
                            try { path = process.MainModule.FileName; }
                            catch (System.ComponentModel.Win32Exception) { }
                            catch (InvalidOperationException) { }
                            catch (NotSupportedException) { }
                            catch (System.Security.SecurityException) { }
                            catch (UnauthorizedAccessException) { }
                        }
                    }
                    catch (ArgumentException) { } // application just closed
                    catch (InvalidOperationException) { }
                    catch (System.ComponentModel.Win32Exception) { }
                    catch (NotSupportedException) { }
                    catch (System.Security.SecurityException) { }
                    catch (UnauthorizedAccessException) { }

                    if (string.IsNullOrEmpty(processName))
                        found = new Identity("session:" + instance, display ?? "Process " + pid);
                    else if (IsHost(processName))
                        found = new Identity("session:" + instance, display ?? Friendly(processName));
                    else
                    {
                        // Same full executable path -> same app row. If path access is
                        // restricted, group only that exact process, not all lookalike names.
                        string key = string.IsNullOrEmpty(path) ? "pid:" + pid + ":" + processName : "exe:" + path;
                        found = new Identity(key, Friendly(processName));
                    }
                }
            }
            identities[instance] = found;
            return found;
        }

        private string EndpointName(string id)
        {
            if (string.Equals(lastEndpointId, id, StringComparison.Ordinal) && lastEndpointName != null)
                return lastEndpointName;
            identities.Clear();
            lastEndpointId = id;
            try
            {
                Endpoint endpoint = AudioEndpoints.List().FirstOrDefault(e => e.EndpointId == id);
                lastEndpointName = endpoint == null ? "Default playback device" : endpoint.Name;
            }
            catch (COMException) { lastEndpointName = "Default playback device"; }
            return lastEndpointName;
        }

        private void ApplyMaster(IEndpointVolume volume, string endpoint, MixerCommand[] commands, Func<bool> running)
        {
            foreach (MixerCommand command in commands)
            {
                if (!running() || !command.AppliesTo(endpoint, null)) continue;
                int hr = command.Volume.HasValue
                    ? volume.SetMasterVolumeLevelScalar(MixerNumbers.Scalar(command.Volume.Value), ref context)
                    : volume.SetMute(command.Mute.Value, ref context);
                if (hr >= 0) command.Applied++;
                else command.Failed = true;
            }
        }

        private void ApplySession(ISimpleAudioVolume volume, string endpoint, string instance,
            MixerCommand[] commands, Func<bool> running)
        {
            foreach (MixerCommand command in commands)
            {
                if (!running() || !command.AppliesTo(endpoint, instance)) continue;
                int hr = command.Volume.HasValue
                    ? volume.SetMasterVolume(MixerNumbers.Scalar(command.Volume.Value), ref context)
                    : volume.SetMute(command.Mute.Value, ref context);
                if (hr >= 0) command.Applied++;
                else command.Failed = true;
            }
        }

        // Nano Audio uses just the endpoint master. No session enumeration or
        // per-process identity lookup, and the existing mixer queue guards stale endpoints.
        internal MixerSnapshot ReadMaster(MixerCommand[] commands, long through, Func<bool> running)
        {
            string id = AudioEndpoints.DefaultPlaybackId();
            if (string.IsNullOrEmpty(id))
            {
                lastEndpointId = lastEndpointName = null;
                return new MixerSnapshot(null, null, null, null, through, "No default Windows playback device.");
            }
            string name = EndpointName(id);
            MixerGroup master = null;
            string error = null;
            var device = AudioEndpoints.Open(id);
            try
            {
                var volume = Activate<IEndpointVolume>(device);
                try
                {
                    if (commands.Length != 0 && !string.Equals(id, AudioEndpoints.DefaultPlaybackId(), StringComparison.Ordinal))
                        return new MixerSnapshot(null, null, null, null, through, "Windows output changed; volume change skipped.");
                    ApplyMaster(volume, id, commands, running);
                    float level;
                    bool muted;
                    Check(volume.GetMasterVolumeLevelScalar(out level));
                    Check(volume.GetMute(out muted));
                    master = new MixerGroup(MixerNumbers.Percent(level), muted);
                }
                finally { Marshal.ReleaseComObject(volume); }
            }
            catch (COMException) { error = "Master volume unavailable. Retrying…"; }
            finally { Marshal.ReleaseComObject(device); }
            if (!string.Equals(id, AudioEndpoints.DefaultPlaybackId(), StringComparison.Ordinal))
                return new MixerSnapshot(null, null, null, null, through, "Windows output changed. Refreshing…");
            if (commands.Any(c => !c.Complete)) error = "Volume change not applied; the output may have changed.";
            return new MixerSnapshot(id, name, master, null, through, error);
        }

        internal MixerSnapshot Read(MixerCommand[] commands, long through, Func<bool> running)
        {
            string id = AudioEndpoints.DefaultPlaybackId();
            if (string.IsNullOrEmpty(id))
            {
                identities.Clear(); lastEndpointId = lastEndpointName = null;
                return new MixerSnapshot(null, null, null, null, through, "No default Windows playback device.");
            }

            string name = EndpointName(id);
            var sessions = new List<MixerSession>();
            var seen = new HashSet<string>(StringComparer.Ordinal);
            MixerGroup master = null;
            int unavailable = 0;
            string error = null;
            AudioEndpoints.IDevice device = AudioEndpoints.Open(id);
            try
            {
                IEndpointVolume endpointVolume = null;
                try
                {
                    endpointVolume = Activate<IEndpointVolume>(device);
                    ApplyMaster(endpointVolume, id, commands, running);
                    float level;
                    bool mute;
                    Check(endpointVolume.GetMasterVolumeLevelScalar(out level));
                    Check(endpointVolume.GetMute(out mute));
                    master = new MixerGroup(MixerNumbers.Percent(level), mute);
                }
                catch (COMException) { error = "Master volume is unavailable on this device."; }
                finally { if (endpointVolume != null) Marshal.ReleaseComObject(endpointVolume); }

                ISessionManager2 manager = null;
                ISessionEnumerator enumerator = null;
                try
                {
                    manager = Activate<ISessionManager2>(device);
                    IntPtr pointer;
                    // Fresh enumeration on every pass, rather than a stale cached snapshot.
                    int enumeratorResult = manager.GetSessionEnumerator(out pointer);
                    if (enumeratorResult < 0)
                    { if (pointer != IntPtr.Zero) Marshal.Release(pointer); Check(enumeratorResult); }
                    enumerator = Take<ISessionEnumerator>(pointer);
                    int count;
                    Check(enumerator.GetCount(out count));
                    for (int i = 0; i < count && running(); i++)
                    {
                        IntPtr sessionPointer;
                        if (enumerator.GetSession(i, out sessionPointer) < 0 || sessionPointer == IntPtr.Zero)
                        {
                            if (sessionPointer != IntPtr.Zero) Marshal.Release(sessionPointer);
                            unavailable++; continue;
                        }
                        object session = null;
                        try
                        {
                            session = Take<object>(sessionPointer);
                            var control = (ISessionControl2)session;
                            int state;
                            Check(control.GetState(out state));
                            if (state == 2) continue; // expired
                            string instance = ReadInstance(control);
                            if (string.IsNullOrEmpty(instance) || !seen.Add(instance)) continue;

                            var volume = (ISimpleAudioVolume)session;
                            ApplySession(volume, id, instance, commands, running);
                            float level;
                            bool muted;
                            Check(volume.GetMasterVolume(out level));
                            Check(volume.GetMute(out muted));
                            Identity identity = Identify(control, instance);
                            sessions.Add(new MixerSession { InstanceId = instance, GroupKey = identity.Key,
                                Name = identity.Name, Volume = MixerNumbers.Percent(level), Muted = muted, Active = state == 1 });
                        }
                        catch (COMException) { unavailable++; }
                        catch (InvalidCastException) { unavailable++; }
                        finally { if (session != null) Marshal.ReleaseComObject(session); }
                    }
                }
                catch (COMException) { error = "Audio sessions are unavailable. Retrying…"; }
                finally
                {
                    if (enumerator != null) Marshal.ReleaseComObject(enumerator);
                    if (manager != null) Marshal.ReleaseComObject(manager);
                }
            }
            finally { Marshal.ReleaseComObject(device); }

            // The endpoint can be replaced between enumeration and publication.
            // Don't display a snapshot for the wrong default device.
            if (!string.Equals(id, AudioEndpoints.DefaultPlaybackId(), StringComparison.Ordinal))
                return new MixerSnapshot(null, null, null, null, through, "Windows output changed. Refreshing…");

            foreach (string expired in identities.Keys.Where(k => !seen.Contains(k)).ToArray()) identities.Remove(expired);
            if (commands.Any(c => !c.Complete)) error = "Some changes could not be applied (the output or app may have changed).";
            else if (error == null && unavailable > 0) error = "Some sessions became unavailable; refreshing automatically.";
            return new MixerSnapshot(id, name, master, MixerGroup.Group(sessions), through, error);
        }
    }
}
