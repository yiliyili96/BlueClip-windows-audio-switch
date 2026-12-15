using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;

internal sealed class Output
{
    public string Id, Name;
    public uint State;
    public bool Bluetooth;
    public bool Active { get { return State == 1; } }
    public override string ToString() { return Name; }
}

internal sealed class Audio : IDisposable
{
    private readonly IDevices devices = (IDevices)new DeviceEnumerator();

    public void Dispose() { Release(devices); }
    private static void Release(object value)
    {
        if (value != null) Marshal.ReleaseComObject(value);
    }

    public List<Output> List(bool capture = false)
    {
        IDeviceCollection collection;
        devices.EnumAudioEndpoints(capture ? 1 : 0, capture ? 1u : 1u | 8u, out collection);
        try
        {
            var result = new List<Output>();
            uint count;
            collection.GetCount(out count);
            for (uint i = 0; i < count; i++)
            {
                IDevice device;
                collection.Item(i, out device);
                try
                {
                    var output = new Output();
                    device.GetId(out output.Id);
                    device.GetState(out output.State);
                    output.Name = Name(device);
                    output.Bluetooth = !capture && IsBluetooth(device);
                    result.Add(output);
                }
                finally { Release(device); }
            }
            return result;
        }
        finally { Release(collection); }
    }

    public bool IsActive(string id)
    {
        IDevice device;
        devices.GetDevice(id, out device);
        try
        {
            uint state;
            device.GetState(out state);
            return state == 1;
        }
        finally { Release(device); }
    }

    public void Connect(string id)
    {
        RequestBluetoothChange(id, 0);
    }

    public void Disconnect(string id)
    {
        RequestBluetoothChange(id, 1);
    }

    private void RequestBluetoothChange(string id, uint propertyId)
    {
        IDevice device;
        devices.GetDevice(id, out device);
        try
        {
            var control = OpenDriver(device);
            try { Marshal.ThrowExceptionForHR(Request(control, propertyId, 1, IntPtr.Zero, 0)); }
            finally { Release(control); }
        }
        finally { Release(device); }
    }

    public string DefaultId(int role, bool capture = false)
    {
        IDevice device;
        devices.GetDefaultAudioEndpoint(capture ? 1 : 0, role, out device);
        try
        {
            string id;
            device.GetId(out id);
            return id;
        }
        finally { Release(device); }
    }

    public void SetDefault(string id, bool capture = false)
    {
        var policy = (IAudioPolicy)new AudioPolicy();
        try
        {
            for (int role = 0; role < 3; role++)
            {
                string current;
                try { current = DefaultId(role, capture); }
                catch (COMException ex)
                {
                    if ((uint)ex.ErrorCode != 0x80070490) throw;
                    current = null;
                }
                if (current != id)
                    Marshal.ThrowExceptionForHR(policy.SetDefaultEndpoint(id, role));
            }
            for (int role = 0; role < 3; role++)
                if (DefaultId(role, capture) != id)
                    throw new InvalidOperationException(capture
                        ? "Windows 未确认默认麦克风已切换。" : "Windows 未确认默认播放设备已切换。");
        }
        finally { Release(policy); }
    }

    private static string Name(IDevice device)
    {
        IProperties store;
        device.OpenPropertyStore(0, out store);
        try
        {
            var key = new PropertyKey { Set = new Guid("A45C254E-DF1C-4EFD-8020-67D146A850E0"), Id = 14 };
            PropVariant value;
            store.GetValue(ref key, out value);
            try { return value.Type == 31 ? Marshal.PtrToStringUni(value.Pointer) : "未知播放设备"; }
            finally { PropVariantClear(ref value); }
        }
        finally { Release(store); }
    }

    private bool IsBluetooth(IDevice device)
    {
        IKsControl control = null;
        var buffer = Marshal.AllocHGlobal(64);
        try
        {
            string adapterId = GetAdapterId(device);
            if (adapterId.IndexOf("#BTHENUM#", StringComparison.OrdinalIgnoreCase) >= 0 ||
                adapterId.IndexOf("#BTHHFENUM#", StringComparison.OrdinalIgnoreCase) >= 0)
                return true;
            control = OpenDriver(adapterId);
            return Request(control, 0, 0x200, buffer, 64) >= 0;
        }
        catch (COMException) { return false; }
        catch (UnauthorizedAccessException) { return false; }
        catch (InvalidCastException) { return false; }
        finally
        {
            Release(control);
            Marshal.FreeHGlobal(buffer);
        }
    }

    private IKsControl OpenDriver(IDevice endpoint)
    {
        return OpenDriver(GetAdapterId(endpoint));
    }

    private IKsControl OpenDriver(string adapterId)
    {
        IDevice adapter;
        devices.GetDevice(adapterId, out adapter);
        try { return Activate<IKsControl>(adapter); }
        finally { Release(adapter); }
    }

    private static string GetAdapterId(IDevice endpoint)
    {
        var topology = Activate<ITopology>(endpoint);
        IConnector connector = null;
        try
        {
            topology.GetConnector(0, out connector);
            string adapterId;
            connector.GetDeviceIdConnectedTo(out adapterId);
            return adapterId;
        }
        finally
        {
            Release(connector);
            Release(topology);
        }
    }

    private static T Activate<T>(IDevice device)
    {
        var iid = typeof(T).GUID;
        object result;
        device.Activate(ref iid, 23, IntPtr.Zero, out result);
        return (T)result;
    }

    private static int Request(IKsControl control, uint propertyId, uint flags, IntPtr buffer, uint size)
    {
        var property = new KsProperty { Set = new Guid("7FA06C40-B8F6-4C7E-8556-E8C33A12E54D"), Id = propertyId, Flags = flags };
        uint written;
        return control.KsProperty(ref property, 24, buffer, size, out written);
    }

    [DllImport("ole32.dll")]
    private static extern int PropVariantClear(ref PropVariant value);

    [StructLayout(LayoutKind.Sequential)]
    private struct PropertyKey { public Guid Set; public uint Id; }
    [StructLayout(LayoutKind.Sequential)]
    private struct KsProperty { public Guid Set; public uint Id, Flags; }

    // PROPVARIANT's largest union member contains a count and a pointer.
    [StructLayout(LayoutKind.Sequential)]
    private struct CountedPointer { public uint Count; public IntPtr Pointer; }
    [StructLayout(LayoutKind.Explicit)]
    private struct PropVariant
    {
        [FieldOffset(0)] public ushort Type;
        [FieldOffset(8)] public IntPtr Pointer;
        [FieldOffset(8)] public CountedPointer Size;
    }

    [ComImport, Guid("BCDE0395-E52F-467C-8E3D-C4579291692E")]
    private class DeviceEnumerator { }

    [ComImport, Guid("A95664D2-9614-4F35-A746-DE8DB63617E6"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IDevices
    {
        void EnumAudioEndpoints(int flow, uint states, out IDeviceCollection collection);
        void GetDefaultAudioEndpoint(int flow, int role, out IDevice device);
        void GetDevice([MarshalAs(UnmanagedType.LPWStr)] string id, out IDevice device);
    }

    [ComImport, Guid("0BD7A1BE-7A1A-44DB-8397-CC5392387B5E"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IDeviceCollection
    {
        void GetCount(out uint count);
        void Item(uint index, out IDevice device);
    }

    [ComImport, Guid("D666063F-1587-4E43-81F1-B948E807363F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IDevice
    {
        void Activate(ref Guid iid, int context, IntPtr parameters, [MarshalAs(UnmanagedType.IUnknown)] out object service);
        void OpenPropertyStore(uint access, out IProperties store);
        void GetId([MarshalAs(UnmanagedType.LPWStr)] out string id);
        void GetState(out uint state);
    }

    [ComImport, Guid("886D8EEB-8CF2-4446-8D02-CDBA1DBDCF99"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IProperties
    {
        void GetCount(out uint count);
        void GetAt(uint index, out PropertyKey key);
        void GetValue(ref PropertyKey key, out PropVariant value);
    }

    [ComImport, Guid("2A07407E-6497-4A18-9787-32F79BD0D98F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface ITopology
    {
        void GetConnectorCount(out uint count);
        void GetConnector(uint index, out IConnector connector);
    }

    [ComImport, Guid("9C2C4058-23F5-41DE-877A-DF3AF236A09E"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IConnector
    {
        void GetConnectorType(out int type);
        void GetDataFlow(out int flow);
        void ConnectTo(IConnector other);
        void Disconnect();
        void IsConnected([MarshalAs(UnmanagedType.Bool)] out bool connected);
        void GetConnectedTo(out IConnector other);
        void GetConnectorIdConnectedTo([MarshalAs(UnmanagedType.LPWStr)] out string id);
        void GetDeviceIdConnectedTo([MarshalAs(UnmanagedType.LPWStr)] out string id);
    }

    [ComImport, Guid("28F54685-06FD-11D2-B27A-00A0C9223196"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IKsControl
    {
        [PreserveSig] int KsProperty(ref KsProperty property, uint length, IntPtr data, uint size, out uint written);
    }

    [ComImport, Guid("870AF99C-171D-4F9E-AF0D-E63DF40C2BC9")]
    private class AudioPolicy { }

    [ComImport, Guid("F8679F50-850A-41CF-9C72-430F290290C8"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IAudioPolicy
    {
        // These unused slots preserve the native vtable order.
        void GetMixFormat();
        void GetDeviceFormat();
        void ResetDeviceFormat();
        void SetDeviceFormat();
        void GetProcessingPeriod();
        void SetProcessingPeriod();
        void GetShareMode();
        void SetShareMode();
        void GetPropertyValue();
        void SetPropertyValue();
        [PreserveSig] int SetDefaultEndpoint([MarshalAs(UnmanagedType.LPWStr)] string id, int role);
    }
}

