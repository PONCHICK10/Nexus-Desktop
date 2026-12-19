using System;
using System.Runtime.InteropServices;

namespace NexusDesktop.Interop;

internal enum EDataFlow
{
    Render = 0,
    Capture = 1,
    All = 2
}

internal enum ERole
{
    Console = 0,
    Multimedia = 1,
    Communications = 2
}

internal enum EDeviceState : uint
{
    Active = 0x00000001,
    Disabled = 0x00000002,
    NotPresent = 0x00000004,
    Unplugged = 0x00000008,
    All = 0x0000000F
}

/// <summary>Core Audio: device enumeration, default endpoint and volume.</summary>
internal static class CoreAudio
{
    [StructLayout(LayoutKind.Sequential)]
    internal struct PROPERTYKEY
    {
        public Guid fmtid;
        public uint pid;
    }

    // PKEY_Device_FriendlyName
    internal static PROPERTYKEY KeyFriendlyName = new()
    {
        fmtid = new Guid("A45C254E-DF1C-4EFD-8020-67D146A850E0"),
        pid = 14
    };

    [StructLayout(LayoutKind.Explicit)]
    internal struct PROPVARIANT
    {
        [FieldOffset(0)] public ushort vt;
        [FieldOffset(8)] public IntPtr pwszVal;
    }

    [DllImport("ole32.dll")]
    internal static extern int PropVariantClear(ref PROPVARIANT variant);

    [ComImport]
    [Guid("A95664D2-9614-4F35-A746-DE8DB63617E6")]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    internal interface IMMDeviceEnumerator
    {
        [PreserveSig]
        int EnumAudioEndpoints(EDataFlow flow, uint stateMask,
            out IMMDeviceCollection devices);

        [PreserveSig]
        int GetDefaultAudioEndpoint(EDataFlow flow, ERole role,
            out IMMDevice device);

        [PreserveSig]
        int GetDevice([MarshalAs(UnmanagedType.LPWStr)] string id,
            out IMMDevice device);

        [PreserveSig]
        int RegisterEndpointNotificationCallback(
            [MarshalAs(UnmanagedType.Interface)] IMMNotificationClient client);

        [PreserveSig]
        int UnregisterEndpointNotificationCallback(
            [MarshalAs(UnmanagedType.Interface)] IMMNotificationClient client);
    }

    [ComImport]
    [Guid("0BD7A1BE-7A1A-44DB-8397-CC5392387B5E")]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    internal interface IMMDeviceCollection
    {
        [PreserveSig]
        int GetCount(out uint count);

        [PreserveSig]
        int Item(uint index, out IMMDevice device);
    }

    [ComImport]
    [Guid("D666063F-1587-4E43-81F1-B948E807363F")]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    internal interface IMMDevice
    {
        [PreserveSig]
        int Activate(ref Guid iid, uint clsCtx, IntPtr activationParams,
            [MarshalAs(UnmanagedType.IUnknown)] out object instance);

        [PreserveSig]
        int OpenPropertyStore(uint stgmAccess, out IPropertyStore store);

        [PreserveSig]
        int GetId([MarshalAs(UnmanagedType.LPWStr)] out string id);

        [PreserveSig]
        int GetState(out uint state);
    }

    [ComImport]
    [Guid("886D8EEB-8CF2-4446-8D02-CDBA1DBDCF99")]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    internal interface IPropertyStore
    {
        [PreserveSig]
        int GetCount(out uint count);

        [PreserveSig]
        int GetAt(uint index, out PROPERTYKEY key);

        [PreserveSig]
        int GetValue(ref PROPERTYKEY key, out PROPVARIANT value);

        [PreserveSig]
        int SetValue(ref PROPERTYKEY key, ref PROPVARIANT value);

        [PreserveSig]
        int Commit();
    }

    [ComImport]
    [Guid("7991EEC9-7E89-4D84-8391-1657EF0CA756")]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    internal interface IMMNotificationClient
    {
        [PreserveSig]
        int OnDeviceStateChanged(
            [MarshalAs(UnmanagedType.LPWStr)] string deviceId,
            uint newState);

        [PreserveSig]
        int OnDeviceAdded(
            [MarshalAs(UnmanagedType.LPWStr)] string deviceId);

        [PreserveSig]
        int OnDeviceRemoved(
            [MarshalAs(UnmanagedType.LPWStr)] string deviceId);

        [PreserveSig]
        int OnDefaultDeviceChanged(EDataFlow flow, ERole role,
            [MarshalAs(UnmanagedType.LPWStr)] string defaultDeviceId);

        [PreserveSig]
        int OnPropertyValueChanged(
            [MarshalAs(UnmanagedType.LPWStr)] string deviceId,
            IntPtr key);
    }

    internal static readonly Guid IidAudioEndpointVolume =
        new("5CDF2C82-841E-4546-9722-0CF74078229A");

    [ComImport]
    [Guid("5CDF2C82-841E-4546-9722-0CF74078229A")]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    internal interface IAudioEndpointVolume
    {
        [PreserveSig]
        int RegisterControlChangeNotify(
            [MarshalAs(UnmanagedType.Interface)] IAudioEndpointVolumeCallback callback);

        [PreserveSig]
        int UnregisterControlChangeNotify(
            [MarshalAs(UnmanagedType.Interface)] IAudioEndpointVolumeCallback callback);

        [PreserveSig]
        int GetChannelCount(out uint count);

        [PreserveSig]
        int SetMasterVolumeLevel(float level, IntPtr eventCtx);

        [PreserveSig]
        int SetMasterVolumeLevelScalar(float level, IntPtr eventCtx);

        [PreserveSig]
        int GetMasterVolumeLevel(out float level);

        [PreserveSig]
        int GetMasterVolumeLevelScalar(out float level);

        [PreserveSig]
        int SetChannelVolumeLevel(uint channel, float level, IntPtr eventCtx);

        [PreserveSig]
        int SetChannelVolumeLevelScalar(uint channel, float level, IntPtr eventCtx);

        [PreserveSig]
        int GetChannelVolumeLevel(uint channel, out float level);

        [PreserveSig]
        int GetChannelVolumeLevelScalar(uint channel, out float level);

        [PreserveSig]
        int SetMute([MarshalAs(UnmanagedType.Bool)] bool mute, IntPtr eventCtx);

        [PreserveSig]
        int GetMute([MarshalAs(UnmanagedType.Bool)] out bool mute);

        [PreserveSig]
        int GetVolumeStepInfo(out uint step, out uint stepCount);

        [PreserveSig]
        int VolumeStepUp(IntPtr eventCtx);

        [PreserveSig]
        int VolumeStepDown(IntPtr eventCtx);

        [PreserveSig]
        int QueryHardwareSupport(uint mask, out uint support);

        [PreserveSig]
        int GetVolumeRange(out float min, out float max, out float step);
    }

    [ComImport]
    [Guid("657804FA-D6AD-4496-8A60-352752AF4F89")]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    internal interface IAudioEndpointVolumeCallback
    {
        [PreserveSig]
        int OnNotify(IntPtr notifyData);
    }

    public const uint StgmRead = 0x00000000;
    public const uint ClsCtxInprocServer = 0x1;
    public const int DeviceStateActive = 0x00000001;

    // CLSID_MMDeviceEnumerator
    public static readonly Guid ClsidMMDeviceEnumerator =
        new("BCDE0395-E52F-467C-8E3D-C4579291692E");

    public static IMMDeviceEnumerator CreateEnumerator()
    {
        var type = Type.GetTypeFromCLSID(ClsidMMDeviceEnumerator,
            throwOnError: true)!;
        return (IMMDeviceEnumerator)Activator.CreateInstance(type)!;
    }
}

/// <summary>
/// Undocumented IPolicyConfig used to set the default playback device.
/// Isolated here so failures on future Windows builds are contained.
/// </summary>
internal static class PolicyConfig
{
    // CLSID_CPolicyConfigClient
    public static readonly Guid Clsid =
        new("870AF99C-171D-4F9E-AF0D-E63DF40C2BC9");

    [ComImport]
    [Guid("F8679F50-850A-41CF-9C72-430F290290C8")]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IPolicyConfig
    {
        [PreserveSig]
        int GetMixFormat(string deviceId, IntPtr format);

        [PreserveSig]
        int GetDeviceFormat(string deviceId, bool defaultFormat,
            IntPtr format);

        [PreserveSig]
        int ResetDeviceFormat(string deviceId);

        [PreserveSig]
        int SetDeviceFormat(string deviceId, IntPtr endpointFormat,
            IntPtr mixFormat);

        [PreserveSig]
        int GetProcessingPeriod(string deviceId, bool defaultPeriod,
            IntPtr defaultPeriodValue, IntPtr minimumPeriodValue);

        [PreserveSig]
        int SetProcessingPeriod(string deviceId, IntPtr period);

        [PreserveSig]
        int GetShareMode(string deviceId, IntPtr mode);

        [PreserveSig]
        int SetShareMode(string deviceId, IntPtr mode);

        [PreserveSig]
        int GetPropertyValue(string deviceId, ref CoreAudio.PROPERTYKEY key,
            IntPtr value);

        [PreserveSig]
        int SetPropertyValue(string deviceId, ref CoreAudio.PROPERTYKEY key,
            IntPtr value);

        [PreserveSig]
        int SetDefaultEndpoint(
            [MarshalAs(UnmanagedType.LPWStr)] string deviceId,
            ERole role);

        [PreserveSig]
        int SetEndpointVisibility(string deviceId, bool visible);
    }

    /// <summary>
    /// Sets the default render device for console, multimedia and
    /// communications roles. Recording devices are never touched.
    /// </summary>
    public static int SetDefaultDevice(string deviceId)
    {
        var type = Type.GetTypeFromCLSID(Clsid, throwOnError: true)!;
        var instance = (IPolicyConfig)Activator.CreateInstance(type)!;
        try
        {
            int hr = instance.SetDefaultEndpoint(deviceId, ERole.Console);
            if (hr != 0) return hr;

            hr = instance.SetDefaultEndpoint(deviceId, ERole.Multimedia);
            if (hr != 0) return hr;

            return instance.SetDefaultEndpoint(deviceId, ERole.Communications);
        }
        finally
        {
            Marshal.ReleaseComObject(instance);
        }
    }
}
