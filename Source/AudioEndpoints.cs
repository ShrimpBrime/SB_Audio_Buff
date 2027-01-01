using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Threading;

namespace SBAB
{
    internal sealed class Endpoint
    {
        public Guid Id;
        public string EndpointId;
        public string Name;
        public bool Available = true;
        public override string ToString() { return Name; }
    }

    public static class AudioEndpoints
    {
        [StructLayout(LayoutKind.Sequential)]
        public struct PropertyKey
        {
            public Guid Format;
            public uint Id;

            public PropertyKey(string format, uint id)
            {
                Format = new Guid(format);
                Id = id;
            }
        }

        [StructLayout(LayoutKind.Explicit, Size = 24)]
        internal struct PropertyValue
        {
            [FieldOffset(0)] public ushort Type;
            [FieldOffset(8)] public IntPtr StringPointer;
        }

        [ComImport, Guid("BCDE0395-E52F-467C-8E3D-C4579291692E")]
        private class Enumerator { }

        [ComImport, InterfaceType(ComInterfaceType.InterfaceIsIUnknown), Guid("A95664D2-9614-4F35-A746-DE8DB63617E6")]
        private interface IDeviceEnumerator
        {
            [PreserveSig] int EnumAudioEndpoints(int flow, int states, out IDeviceCollection collection);
            [PreserveSig] int GetDefaultAudioEndpoint(int flow, int role, out IDevice device);
            [PreserveSig] int GetDevice([MarshalAs(UnmanagedType.LPWStr)] string endpointId, out IDevice device);
            [PreserveSig] int RegisterEndpointNotificationCallback([MarshalAs(UnmanagedType.Interface)] INotificationClient client);
            [PreserveSig] int UnregisterEndpointNotificationCallback([MarshalAs(UnmanagedType.Interface)] INotificationClient client);
        }

        [ComImport, ComVisible(true), InterfaceType(ComInterfaceType.InterfaceIsIUnknown), Guid("7991EEC9-7E89-4D85-8390-6C703CEC60C0")]
        public interface INotificationClient
        {
            [PreserveSig] int OnDeviceStateChanged([MarshalAs(UnmanagedType.LPWStr)] string id, uint state);
            [PreserveSig] int OnDeviceAdded([MarshalAs(UnmanagedType.LPWStr)] string id);
            [PreserveSig] int OnDeviceRemoved([MarshalAs(UnmanagedType.LPWStr)] string id);
            [PreserveSig] int OnDefaultDeviceChanged(int flow, int role, [MarshalAs(UnmanagedType.LPWStr)] string id);
            [PreserveSig] int OnPropertyValueChanged([MarshalAs(UnmanagedType.LPWStr)] string id, PropertyKey key);
        }

        [ComVisible(true), ClassInterface(ClassInterfaceType.None)]
        public sealed class Notifications : INotificationClient
        {
            private const int MaxPending = 128;
            private readonly object gate = new object();
            private readonly Queue<Change> pending = new Queue<Change>(MaxPending);
            private int changed;

            private struct Change
            {
                internal string Id;
                internal bool Inactive;
            }

            private void Record(string id, bool inactive)
            {
                // Windows can emit many notifications while a modal dialog is
                // open. Bound memory and drain work; always re-read actual topology.
                lock (gate)
                {
                    if (pending.Count < MaxPending) pending.Enqueue(new Change { Id = id, Inactive = inactive });
                    Interlocked.Exchange(ref changed, 1);
                }
            }

            internal bool TakeChanges() { return Interlocked.Exchange(ref changed, 0) != 0; }
            internal int PendingCount { get { lock (gate) return pending.Count; } }

            internal bool DrainDeparted(string previousDefault)
            {
                bool departed = false;
                lock (gate)
                {
                    // Do not infer a departure from discarded overflow alone.
                    while (pending.Count != 0)
                    {
                        Change entry = pending.Dequeue();
                        bool same = string.Equals(entry.Id, previousDefault, StringComparison.OrdinalIgnoreCase);
                        departed |= entry.Inactive ? same : !same;
                    }
                }
                return departed;
            }

            public int OnDeviceStateChanged(string id, uint state)
            {
                if (state != 1) Record(id, true);
                else Interlocked.Exchange(ref changed, 1);
                return 0;
            }

            public int OnDeviceAdded(string id)
            {
                Interlocked.Exchange(ref changed, 1);
                return 0;
            }

            public int OnDeviceRemoved(string id) { return OnDeviceStateChanged(id, 0); }

            public int OnDefaultDeviceChanged(int flow, int role, string id)
            {
                if (flow == 0 && role == 1)
                {
                    Record(id ?? string.Empty, false);
                }
                return 0;
            }

            public int OnPropertyValueChanged(string id, PropertyKey key) { return 0; }
        }

        internal sealed class Watcher : IDisposable
        {
            private readonly IDeviceEnumerator enumerator = (IDeviceEnumerator)new Enumerator();
            internal readonly Notifications Events = new Notifications();
            internal readonly bool Registered;
            private bool disposed;

            internal Watcher()
            {
                try { Registered = enumerator.RegisterEndpointNotificationCallback(Events) >= 0; }
                catch
                {
                    Marshal.ReleaseComObject(enumerator);
                    throw;
                }
            }

            internal string GetDefaultId()
            {
                if (disposed) throw new ObjectDisposedException("Audio endpoint watcher");
                return ReadDefaultId(enumerator);
            }

            public void Dispose()
            {
                if (disposed) return;
                disposed = true;
                try { if (Registered) enumerator.UnregisterEndpointNotificationCallback(Events); }
                finally { Marshal.ReleaseComObject(enumerator); }
            }
        }

        [ComImport, InterfaceType(ComInterfaceType.InterfaceIsIUnknown), Guid("0BD7A1BE-7A1A-44DB-8397-CC5392387B5E")]
        private interface IDeviceCollection
        {
            [PreserveSig] int GetCount(out uint count);
            [PreserveSig] int Item(uint index, out IDevice device);
        }

        [ComImport, InterfaceType(ComInterfaceType.InterfaceIsIUnknown), Guid("D666063F-1587-4E43-81F1-B948E807363F")]
        internal interface IDevice
        {
            [PreserveSig] int Activate(ref Guid iid, uint context, IntPtr activationParams, out IntPtr result);
            [PreserveSig] int OpenPropertyStore(int access, out IPropertyStore store);
            [PreserveSig] int GetId([MarshalAs(UnmanagedType.LPWStr)] out string endpointId);
        }

        [ComImport, InterfaceType(ComInterfaceType.InterfaceIsIUnknown), Guid("886D8EEB-8CF2-4446-8D02-CDBA1DBDCF99")]
        internal interface IPropertyStore
        {
            [PreserveSig] int GetCount(out uint count);
            [PreserveSig] int GetAt(uint index, out PropertyKey key);
            [PreserveSig] int GetValue(ref PropertyKey key, out PropertyValue value);
        }

        [DllImport("ole32.dll")]
        private static extern int PropVariantClear(ref PropertyValue value);

        private static string ReadString(IPropertyStore store, PropertyKey key)
        {
            PropertyValue value;
            Marshal.ThrowExceptionForHR(store.GetValue(ref key, out value));
            try { return value.Type == 31 ? Marshal.PtrToStringUni(value.StringPointer) : null; }
            finally { PropVariantClear(ref value); }
        }

        // Read the multimedia default without subscribing to notifications.
        // Used by the mixer worker; no changes to Windows routing.
        internal static string DefaultPlaybackId()
        {
            var enumerator = (IDeviceEnumerator)new Enumerator();
            try { return ReadDefaultId(enumerator); }
            finally { Marshal.ReleaseComObject(enumerator); }
        }

        private static string ReadDefaultId(IDeviceEnumerator enumerator)
        {
            IDevice found;
            int result = enumerator.GetDefaultAudioEndpoint(0, 1, out found);
            try
            {
                if (result == unchecked((int)0x80070490)) return null;
                Marshal.ThrowExceptionForHR(result);
                if (found == null) return null;
                string id;
                Marshal.ThrowExceptionForHR(found.GetId(out id));
                return id;
            }
            finally { if (found != null) Marshal.ReleaseComObject(found); }
        }

        internal static IDevice Open(string endpointId)
        {
            var enumerator = (IDeviceEnumerator)new Enumerator();
            try
            {
                IDevice device;
                int result = enumerator.GetDevice(endpointId, out device);
                if (result < 0)
                {
                    if (device != null) Marshal.ReleaseComObject(device);
                    Marshal.ThrowExceptionForHR(result);
                }
                if (device == null) throw new InvalidOperationException("Windows returned no playback device.");
                return device;
            }
            finally { Marshal.ReleaseComObject(enumerator); }
        }

        internal static List<Endpoint> List()
        {
            var outputs = new List<Endpoint>();
            var enumerator = (IDeviceEnumerator)new Enumerator();
            try
            {
                IDeviceCollection collection;
                int result = enumerator.EnumAudioEndpoints(0, 1, out collection);
                try
                {
                    Marshal.ThrowExceptionForHR(result);
                    if (collection == null) return outputs;
                    uint count;
                    Marshal.ThrowExceptionForHR(collection.GetCount(out count));
                    for (uint index = 0; index < count; index++)
                    {
                        IDevice device;
                        int itemResult = collection.Item(index, out device);
                        try
                        {
                            if (itemResult < 0 || device == null) continue;
                            IPropertyStore store;
                            int storeResult = device.OpenPropertyStore(0, out store);
                            try
                            {
                                if (storeResult < 0 || store == null) continue;
                                Guid id;
                                var guidKey = new PropertyKey("1DA5D803-D492-4EDD-8C23-E0C0FFEE7F0E", 4);
                                if (!Guid.TryParse(ReadString(store, guidKey), out id)) continue;
                                var nameKey = new PropertyKey("A45C254E-DF1C-4EFD-8020-67D146A850E0", 14);
                                string name = ReadString(store, nameKey);
                                string endpointId;
                                Marshal.ThrowExceptionForHR(device.GetId(out endpointId));
                                outputs.Add(new Endpoint { Id = id, EndpointId = endpointId, Name = name ?? id.ToString("B") });
                            }
                            catch (COMException) { System.Diagnostics.Debug.WriteLine("An audio endpoint changed during enumeration."); }
                            finally { if (store != null) Marshal.ReleaseComObject(store); }
                        }
                        finally { if (device != null) Marshal.ReleaseComObject(device); }
                    }
                }
                finally { if (collection != null) Marshal.ReleaseComObject(collection); }
            }
            finally { Marshal.ReleaseComObject(enumerator); }
            return outputs;
        }
    }
}
