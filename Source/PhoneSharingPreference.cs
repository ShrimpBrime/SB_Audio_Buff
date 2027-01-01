using System;
using System.IO;
using System.Linq;
using System.Net;
using System.Runtime.InteropServices;
using System.Text;

namespace SBAB
{
    // Windows Network List Manager: query only, no elevation or firewall changes.
    // A failed or ambiguous lookup is NOT permission to start sharing.
    internal static class PhoneNetworkTrust
    {
        // Dual COM interfaces, using native HRESULT/out signatures rather than
        // Automation's VARIANT conversion of GUIDs. Slot order follows netlistmgr.h.
        [ComImport, Guid("DCB00000-570F-4A9B-8D69-199FDBA5723B"), InterfaceType(ComInterfaceType.InterfaceIsDual)]
        private interface IManager
        {
            [PreserveSig] int GetNetworks(int flags, out IntPtr networks);
            [PreserveSig] int GetNetwork(Guid id, out INetwork network);
            [PreserveSig] int GetNetworkConnections(out IConnections connections);
        }

        [ComImport, Guid("DCB00006-570F-4A9B-8D69-199FDBA5723B"), InterfaceType(ComInterfaceType.InterfaceIsDual)]
        private interface IConnections
        {
            [PreserveSig] int GetNewEnum(out IntPtr enumerator);
            [PreserveSig] int Next(uint count, out IConnection connection, out uint fetched);
        }

        [ComImport, Guid("DCB00005-570F-4A9B-8D69-199FDBA5723B"), InterfaceType(ComInterfaceType.InterfaceIsDual)]
        private interface IConnection
        {
            [PreserveSig] int GetNetwork(out INetwork network);
            [PreserveSig] int GetIsConnectedToInternet(out short connected);
            [PreserveSig] int GetIsConnected(out short connected);
            [PreserveSig] int GetConnectivity(out int connectivity);
            [PreserveSig] int GetConnectionId(out Guid id);
            [PreserveSig] int GetAdapterId(out Guid id);
        }

        [ComImport, Guid("DCB00002-570F-4A9B-8D69-199FDBA5723B"), InterfaceType(ComInterfaceType.InterfaceIsDual)]
        private interface INetwork
        {
            [PreserveSig] int GetName(out IntPtr name);
            [PreserveSig] int SetName(IntPtr name);
            [PreserveSig] int GetDescription(out IntPtr description);
            [PreserveSig] int SetDescription(IntPtr description);
            [PreserveSig] int GetNetworkId(out Guid id);
            [PreserveSig] int GetDomainType(out int domain);
            [PreserveSig] int GetNetworkConnections(out IConnections connections);
            [PreserveSig] int GetTimeCreatedAndConnected(out uint createdLow, out uint createdHigh, out uint connectedLow, out uint connectedHigh);
            [PreserveSig] int GetIsConnectedToInternet(out short connected);
            [PreserveSig] int GetIsConnected(out short connected);
            [PreserveSig] int GetConnectivity(out int connectivity);
            [PreserveSig] int GetCategory(out int category);
        }

        private static void Release(object value)
        {
            try { if (value != null && Marshal.IsComObject(value)) Marshal.ReleaseComObject(value); }
            catch (Exception) { }
        }

        internal static Guid PrivateProfile(PhoneNetwork adapter)
        {
            Guid adapterId;
            if (adapter == null || !Guid.TryParse(adapter.AdapterId, out adapterId)) return Guid.Empty;
            object manager = null;
            IConnections connections = null;
            try
            {
                manager = Activator.CreateInstance(Type.GetTypeFromCLSID(new Guid("DCB00C01-570F-4A9B-8D69-199FDBA5723B")));
                if (((IManager)manager).GetNetworkConnections(out connections) != 0 || connections == null) return Guid.Empty;
                Guid selected = Guid.Empty;
                for (int i = 0; i < 128; i++)
                {
                    IConnection connection = null;
                    INetwork network = null;
                    try
                    {
                        uint fetched;
                        int result = connections.Next(1, out connection, out fetched);
                        if (result == 1 && fetched == 0) return selected; // S_FALSE: end of enumeration
                        if (result != 0 || fetched != 1 || connection == null) return Guid.Empty;
                        Guid id;
                        short connected;
                        if (connection.GetAdapterId(out id) != 0) return Guid.Empty;
                        if (id != adapterId) continue;
                        if (connection.GetIsConnected(out connected) != 0) return Guid.Empty;
                        if (connected == 0) continue;
                        int category;
                        Guid profile;
                        if (connection.GetNetwork(out network) != 0 || network == null ||
                            network.GetCategory(out category) != 0 || category != 1 ||
                            network.GetNetworkId(out profile) != 0 || profile == Guid.Empty)
                            return Guid.Empty;
                        if (selected != Guid.Empty && selected != profile) return Guid.Empty;
                        selected = profile;
                    }
                    finally { Release(network); Release(connection); }
                }
                return Guid.Empty; // Unexpectedly large or incomplete enumeration.
            }
            catch (Exception) { return Guid.Empty; }
            finally { Release(connections); Release(manager); }
        }
    }

    internal sealed class PhoneSharingPreference
    {
        private static readonly string PathName = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "SB Audio Buff", "phone-autostart.txt");
        internal readonly string EndpointId, AdapterId, Address, Mask;
        internal readonly Guid Profile;

        internal PhoneSharingPreference(string endpointId, PhoneNetwork network, Guid profile)
        {
            EndpointId = endpointId; AdapterId = network.AdapterId;
            Address = network.Address.ToString(); Mask = network.Mask.ToString(); Profile = profile;
        }

        internal bool Matches(PhoneNetwork network)
        {
            return network != null && !string.IsNullOrEmpty(AdapterId) &&
                string.Equals(AdapterId, network.AdapterId, StringComparison.OrdinalIgnoreCase) &&
                network.Address.ToString() == Address && network.Mask.ToString() == Mask;
        }

        internal bool Trusted(PhoneNetwork network, Guid currentProfile)
        { return Matches(network) && Profile != Guid.Empty && Profile == currentProfile; }

        internal bool StillTrusted()
        {
            try
            {
                var network = PhoneNetwork.List().FirstOrDefault(Matches);
                return network != null && Trusted(network, PhoneNetworkTrust.PrivateProfile(network));
            }
            catch (Exception) { return false; }
        }

        internal static PhoneSharingPreference Parse(string[] rows)
        {
            Guid adapter, profile;
            IPAddress address, mask;
            if (rows == null || rows.Length != 6 || rows[0] != "SBAB PHONE AUTOSTART 1" ||
                rows[1].Length == 0 || rows[1].Length > 1024 ||
                !Guid.TryParse(rows[2], out adapter) || adapter == Guid.Empty ||
                !IPAddress.TryParse(rows[3], out address) || address.GetAddressBytes().Length != 4 ||
                !IPAddress.TryParse(rows[4], out mask) || mask.GetAddressBytes().Length != 4 ||
                !Guid.TryParse(rows[5], out profile) || profile == Guid.Empty) return null;
            return new PhoneSharingPreference(rows[1], new PhoneNetwork { AdapterId = rows[2], Address = address, Mask = mask }, profile);
        }

        internal static PhoneSharingPreference Load()
        {
            try
            {
                if (!File.Exists(PathName) || new FileInfo(PathName).Length > 8192) return null;
                return Parse(File.ReadAllLines(PathName, Encoding.UTF8));
            }
            catch (Exception) { return null; }
        }

        internal static void Save(PhoneSharingPreference preference)
        {
            if (preference == null) { if (File.Exists(PathName)) File.Delete(PathName); return; }
            Profiles.WriteFile(PathName, new[] { "SBAB PHONE AUTOSTART 1", preference.EndpointId,
                preference.AdapterId, preference.Address, preference.Mask, preference.Profile.ToString("D") });
        }
    }
}
