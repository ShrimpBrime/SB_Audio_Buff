using System;
using System.Collections.Generic;
using System.Linq;

namespace SBAB
{
    // Plain data only. No COM objects cross from the mixer worker to WinForms.
    internal sealed class MixerSession
    {
        internal string InstanceId;
        internal string GroupKey;
        internal string Name;
        internal int Volume;
        internal bool Muted;
        internal bool Active;
    }

    internal sealed class MixerGroup
    {
        internal readonly string Key, Name;
        internal readonly string[] Instances; // null means endpoint master
        internal readonly int Volume, MinVolume, MaxVolume;
        internal readonly bool AllMuted, AnyMuted, Active;
        internal readonly int Count;

        internal MixerGroup(int volume, bool muted)
        {
            Key = "master"; Name = "Master volume"; Instances = null;
            Volume = MinVolume = MaxVolume = volume;
            AllMuted = AnyMuted = muted; Active = true; Count = 1;
        }

        internal MixerGroup(IEnumerable<MixerSession> sessions)
        {
            MixerSession[] members = sessions.ToArray();
            Key = members[0].GroupKey;
            Name = members[0].Name;
            Instances = members.Select(s => s.InstanceId).Distinct(StringComparer.Ordinal).ToArray();
            Count = Instances.Length;
            Volume = (int)Math.Round(members.Average(s => s.Volume), MidpointRounding.AwayFromZero);
            MinVolume = members.Min(s => s.Volume);
            MaxVolume = members.Max(s => s.Volume);
            AllMuted = members.All(s => s.Muted);
            AnyMuted = members.Any(s => s.Muted);
            Active = members.Any(s => s.Active);
        }

        internal static MixerGroup[] Group(IEnumerable<MixerSession> sessions)
        {
            return sessions.GroupBy(s => s.GroupKey, StringComparer.OrdinalIgnoreCase)
                .Select(g => new MixerGroup(g))
                .OrderBy(g => g.Key == "system" ? 1 : 0)
                .ThenBy(g => g.Name, StringComparer.CurrentCultureIgnoreCase)
                .ThenBy(g => g.Key, StringComparer.OrdinalIgnoreCase).ToArray();
        }

        internal string VolumeText
        {
            get { return MinVolume == MaxVolume ? Volume + "%" : MinVolume + "–" + MaxVolume + "%"; }
        }

        internal string Detail
        {
            get
            {
                string detail = Active ? "Active" : "Idle";
                if (Count > 1) detail += " · " + Count + " sessions";
                if (AnyMuted && !AllMuted) detail += " · Mixed mute";
                return detail;
            }
        }
    }

    internal sealed class MixerSnapshot
    {
        internal readonly string EndpointId, EndpointName, Message;
        internal readonly MixerGroup Master;
        internal readonly MixerGroup[] Apps;
        internal readonly long Through;

        internal MixerSnapshot(string endpointId, string endpointName, MixerGroup master,
            MixerGroup[] apps, long through, string message)
        {
            EndpointId = endpointId; EndpointName = endpointName; Master = master;
            Apps = apps ?? new MixerGroup[0]; Through = through; Message = message;
        }
    }

    internal sealed class MixerCommand
    {
        internal readonly string EndpointId, GroupKey;
        internal readonly string[] Instances;
        internal readonly int? Volume;
        internal readonly bool? Mute;
        internal readonly long Number;
        internal int Applied;
        internal bool Failed;

        internal MixerCommand(string endpoint, MixerGroup group, int? volume, bool? mute, long number)
        {
            EndpointId = endpoint; GroupKey = group.Key;
            Instances = group.Instances == null ? null : (string[])group.Instances.Clone();
            Volume = volume; Mute = mute; Number = number;
        }

        internal string QueueKey
        {
            get { return EndpointId + "\n" + GroupKey + "\n" + (Volume.HasValue ? "volume" : "mute"); }
        }

        internal bool AppliesTo(string endpoint, string instance)
        {
            if (!string.Equals(EndpointId, endpoint, StringComparison.Ordinal)) return false;
            if (Instances == null) return instance == null;
            return instance != null && Instances.Contains(instance, StringComparer.Ordinal);
        }

        internal bool Complete { get { return !Failed && Applied == (Instances == null ? 1 : Instances.Length); } }
    }

    internal static class MixerNumbers
    {
        internal static int Percent(float scalar)
        {
            if (float.IsNaN(scalar) || scalar <= 0f) return 0;
            if (scalar >= 1f) return 100;
            return (int)Math.Round(scalar * 100.0, MidpointRounding.AwayFromZero);
        }

        internal static float Scalar(int percent) { return Math.Max(0, Math.Min(100, percent)) / 100f; }
    }
}
