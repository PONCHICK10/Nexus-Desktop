using System;
using System.Runtime.InteropServices;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using NexusDesktop.Interop;
using NexusDesktop.Models;

namespace NexusDesktop.Services;

/// <summary>
/// Playback device enumeration, default device switching (headphones /
/// speakers), volume and mute control. Recording devices are never touched.
/// </summary>
public sealed class AudioService : IDisposable
{
    private readonly object _gate = new();
    private CoreAudio.IMMDeviceEnumerator? _enumerator;
    private NotificationClient? _client;
    private CoreAudio.IMMDevice? _defaultDevice;
    private CoreAudio.IAudioEndpointVolume? _volume;
    private SynchronizationContext? _context;
    private AudioSettings _settings = new();
    private bool _disposed;

    public List<AudioDeviceModel> Devices { get; private set; } = new();
    public AudioDeviceModel? DefaultDevice { get; private set; }
    public float Volume { get; private set; } = 1f;
    public bool IsMuted { get; private set; }

    public event Action? DevicesChanged;
    public event Action<AudioDeviceModel?>? DefaultDeviceChanged;
    public event Action? VolumeChanged;

    public void Initialize(AudioSettings settings)
    {
        _settings = settings;
        _context = SynchronizationContext.Current;

        try
        {
            _enumerator = CoreAudio.CreateEnumerator();
            _client = new NotificationClient(this);
            _enumerator.RegisterEndpointNotificationCallback(_client);
        }
        catch
        {
            _enumerator = null;
        }

        RefreshDevices();
        EnsureABAssignment();
        AttachDefaultVolume();
    }

    // ------------------------------------------------------------------
    // Device list
    // ------------------------------------------------------------------

    public void RefreshDevices()
    {
        var list = new List<AudioDeviceModel>();

        try
        {
            if (_enumerator is not null &&
                _enumerator.EnumAudioEndpoints(EDataFlow.Render,
                    CoreAudio.DeviceStateActive, out var collection) == 0)
            {
                collection.GetCount(out uint count);

                string? defaultId = null;
                if (_enumerator.GetDefaultAudioEndpoint(
                        EDataFlow.Render, ERole.Console,
                        out var def) == 0)
                {
                    def.GetId(out defaultId);
                    MarshalRelease(def);
                }

                for (uint i = 0; i < count; i++)
                {
                    if (collection.Item(i, out var device) != 0) continue;

                    device.GetId(out string id);
                    string name = GetFriendlyName(device) ?? ShortId(id);

                    list.Add(new AudioDeviceModel
                    {
                        Id = id,
                        Name = name,
                        IsDefault = id == defaultId,
                        IsActive = true
                    });

                    MarshalRelease(device);
                }

                MarshalRelease(collection);
            }
        }
        catch { }

        if (list.Count == 0 && Devices.Count > 0)
        {
            // Keep the last known list when Windows briefly reports nothing
            // (for example during driver re-initialisation).
            Raise(DevicesChanged);
            return;
        }

        list.Sort((a, b) => string.Compare(a.Name, b.Name,
            StringComparison.CurrentCultureIgnoreCase));

        Devices = list;

        DefaultDevice = Devices.FirstOrDefault(d => d.IsDefault)
                        ?? DefaultDevice;

        EnsureABAssignment();
        Raise(DevicesChanged);
        Raise(DefaultDeviceChanged, DefaultDevice);
    }

    private static void MarshalRelease(object com)
    {
        try { System.Runtime.InteropServices.Marshal.ReleaseComObject(com); }
        catch { }
    }

    private static string ShortId(string id)
    {
        var tail = id.Split('.').LastOrDefault() ?? id;
        return tail.Length > 40 ? tail[..40] : tail;
    }

    private static string? GetFriendlyName(CoreAudio.IMMDevice device)
    {
        try
        {
            if (device.OpenPropertyStore(CoreAudio.StgmRead, out var store) != 0)
                return null;

            var key = CoreAudio.KeyFriendlyName;
            if (store.GetValue(ref key, out var value) != 0)
            {
                MarshalRelease(store);
                return null;
            }

            string? name = null;
            if (value.vt == 31 /*VT_LPWSTR*/ && value.pwszVal != IntPtr.Zero)
                name = System.Runtime.InteropServices.Marshal.PtrToStringUni(
                    value.pwszVal);

            CoreAudio.PropVariantClear(ref value);
            MarshalRelease(store);

            if (string.IsNullOrWhiteSpace(name)) return null;

            // "Realtek Speakers (High Definition Audio Device)" style is fine;
            // strip the app-prefixed form some drivers produce.
            int colon = name.IndexOf(':');
            if (colon > 0 && colon < 12)
                name = name[(colon + 1)..].Trim();

            return name;
        }
        catch
        {
            return null;
        }
    }

    // ------------------------------------------------------------------
    // A / B assignment (headphones / speakers)
    // ------------------------------------------------------------------

    public string? DeviceAId => _settings.DeviceAId;
    public string? DeviceBId => _settings.DeviceBId;

    public AudioDeviceModel? DeviceA =>
        Devices.FirstOrDefault(d => d.Id == _settings.DeviceAId);

    public AudioDeviceModel? DeviceB =>
        Devices.FirstOrDefault(d => d.Id == _settings.DeviceBId);

    /// <summary>
    /// Resolves saved device ids (or auto-detects headphones + speakers
    /// from the friendly names) when they are missing.
    /// </summary>
    private void EnsureABAssignment()
    {
        bool changed = false;

        if (!string.IsNullOrEmpty(_settings.DeviceAId) &&
            DeviceA is null)
        {
            var byName = FindByName(_settings.DeviceAName);
            if (byName is not null)
            {
                _settings.DeviceAId = byName.Id;
                changed = true;
            }
        }

        if (!string.IsNullOrEmpty(_settings.DeviceBId) &&
            DeviceB is null)
        {
            var byName = FindByName(_settings.DeviceBName);
            if (byName is not null)
            {
                _settings.DeviceBId = byName.Id;
                changed = true;
            }
        }

        if (string.IsNullOrEmpty(_settings.DeviceAId) ||
            string.IsNullOrEmpty(_settings.DeviceBId))
        {
            var headphones = Devices.FirstOrDefault(d =>
                d.Name.Contains("наушник", StringComparison.OrdinalIgnoreCase) ||
                d.Name.Contains("headphone", StringComparison.OrdinalIgnoreCase));

            var speakers = Devices.FirstOrDefault(d =>
                d.Name.Contains("динамик", StringComparison.OrdinalIgnoreCase) ||
                d.Name.Contains("speaker", StringComparison.OrdinalIgnoreCase));

            if (headphones is not null && string.IsNullOrEmpty(_settings.DeviceAId))
            {
                _settings.DeviceAId = headphones.Id;
                _settings.DeviceAName = headphones.Name;
                changed = true;
            }

            if (speakers is not null && string.IsNullOrEmpty(_settings.DeviceBId))
            {
                _settings.DeviceBId = speakers.Id;
                _settings.DeviceBName = speakers.Name;
                changed = true;
            }

            // Fall back to the first two active render devices.
            if ((string.IsNullOrEmpty(_settings.DeviceAId) ||
                 string.IsNullOrEmpty(_settings.DeviceBId)) && Devices.Count >= 2)
            {
                if (string.IsNullOrEmpty(_settings.DeviceAId))
                {
                    _settings.DeviceAId = Devices[0].Id;
                    _settings.DeviceAName = Devices[0].Name;
                    changed = true;
                }

                if (string.IsNullOrEmpty(_settings.DeviceBId) &&
                    Devices[1].Id != _settings.DeviceAId)
                {
                    _settings.DeviceBId = Devices[1].Id;
                    _settings.DeviceBName = Devices[1].Name;
                    changed = true;
                }
            }
        }

        if (changed)
            Raise(DevicesChanged);
    }

    private AudioDeviceModel? FindByName(string? name)
    {
        if (string.IsNullOrWhiteSpace(name)) return null;
        return Devices.FirstOrDefault(d =>
            d.Name.Contains(name, StringComparison.OrdinalIgnoreCase) ||
            name.Contains(d.Name, StringComparison.OrdinalIgnoreCase));
    }

    public void AssignDeviceA(AudioDeviceModel device)
    {
        _settings.DeviceAId = device.Id;
        _settings.DeviceAName = device.Name;
        Raise(DevicesChanged);
    }

    public void AssignDeviceB(AudioDeviceModel device)
    {
        _settings.DeviceBId = device.Id;
        _settings.DeviceBName = device.Name;
        Raise(DevicesChanged);
    }

    // ------------------------------------------------------------------
    // Switching
    // ------------------------------------------------------------------

    public bool SwitchToDevice(string deviceId)
    {
        if (_disposed || string.IsNullOrEmpty(deviceId)) return false;

        try
        {
            // Never touches eCapture: the microphone keeps its route.
            int hr = PolicyConfig.SetDefaultDevice(deviceId);
            if (hr != 0) return false;

            // Give MMDevice a moment, then refresh proactively.
            Task.Run(() =>
            {
                System.Threading.Thread.Sleep(120);
                RefreshDevices();
                AttachDefaultVolume();
            });

            return true;
        }
        catch
        {
            return false;
        }
    }

    /// <summary>One-click toggle between the two assigned devices.</summary>
    /// <summary>Switches to device A (true) or B (false).</summary>
    public void SwitchABTo(bool toDeviceA)
    {
        var target = toDeviceA ? _settings.DeviceAId : _settings.DeviceBId;
        if (!string.IsNullOrEmpty(target))
            SwitchToDevice(target!);
    }

    public bool SwitchAB()
    {
        if (string.IsNullOrEmpty(_settings.DeviceAId) ||
            string.IsNullOrEmpty(_settings.DeviceBId))
            return false;

        var current = DefaultDevice?.Id;
        var target = current == _settings.DeviceAId
            ? _settings.DeviceBId
            : _settings.DeviceAId;

        return SwitchToDevice(target!);
    }

    // ------------------------------------------------------------------
    // Volume
    // ------------------------------------------------------------------

    private void AttachDefaultVolume()
    {
        if (_enumerator is null) return;

        try
        {
            if (_enumerator.GetDefaultAudioEndpoint(
                    EDataFlow.Render, ERole.Multimedia,
                    out var device) != 0)
                return;

            var iid = CoreAudio.IidAudioEndpointVolume;
            if (device.Activate(ref iid, CoreAudio.ClsCtxInprocServer,
                    IntPtr.Zero, out object obj) != 0)
            {
                MarshalRelease(device);
                return;
            }

            var volume = (CoreAudio.IAudioEndpointVolume)obj;

            // Detach the previous endpoint.
            if (_volume is not null)
            {
                try { _volume.UnregisterControlChangeNotify(_callback!); }
                catch { }
                try { Marshal.ReleaseComObject(_volume); } catch { }
            }

            _volume = volume;
            _defaultDevice = device;

            _callback ??= new VolumeCallback(this);
            _volume.RegisterControlChangeNotify(_callback);

            _volume.GetMasterVolumeLevelScalar(out float level);
            _volume.GetMute(out bool mute);

            Volume = Math.Clamp(level, 0f, 1f);
            IsMuted = mute;
            Raise(VolumeChanged);
        }
        catch { }
    }

    private VolumeCallback? _callback;

    public void SetVolume(float level)
    {
        level = Math.Clamp(level, 0f, 1f);

        try
        {
            _volume?.SetMasterVolumeLevelScalar(level, IntPtr.Zero);
            Volume = level;
            if (IsMuted && level > 0) SetMute(false);
            Raise(VolumeChanged);
        }
        catch { }
    }

    public void SetMute(bool mute)
    {
        try
        {
            _volume?.SetMute(mute, IntPtr.Zero);
            IsMuted = mute;
            Raise(VolumeChanged);
        }
        catch { }
    }

    public void ToggleMute() => SetMute(!IsMuted);

    // ------------------------------------------------------------------
    // Callbacks (may arrive on native threads)
    // ------------------------------------------------------------------

    private void HandleDefaultChanged()
    {
        Task.Run(() =>
        {
            RefreshDevices();
            AttachDefaultVolume();
        });
    }

    private void HandleDevicesChanged()
    {
        Task.Run(RefreshDevices);
    }

    private void HandleVolumeChanged(float level, bool muted)
    {
        Volume = Math.Clamp(level, 0f, 1f);
        IsMuted = muted;
        Raise(VolumeChanged);
    }

    private sealed class NotificationClient : CoreAudio.IMMNotificationClient
    {
        private readonly AudioService _owner;

        public NotificationClient(AudioService owner) => _owner = owner;

        public int OnDeviceStateChanged(string deviceId, uint newState) => 0;

        public int OnDeviceAdded(string deviceId)
        {
            if (!_owner._disposed) _owner.HandleDevicesChanged();
            return 0;
        }

        public int OnDeviceRemoved(string deviceId)
        {
            if (!_owner._disposed) _owner.HandleDevicesChanged();
            return 0;
        }

        public int OnDefaultDeviceChanged(EDataFlow flow,
            ERole role, string defaultDeviceId)
        {
            if (!_owner._disposed && flow == EDataFlow.Render)
                _owner.HandleDefaultChanged();
            return 0;
        }

        public int OnPropertyValueChanged(string deviceId, IntPtr key) => 0;
    }

    private sealed class VolumeCallback : CoreAudio.IAudioEndpointVolumeCallback
    {
        private readonly AudioService _owner;

        public VolumeCallback(AudioService owner) => _owner = owner;

        public int OnNotify(IntPtr notifyData)
        {
            try
            {
                if (notifyData == IntPtr.Zero) return 0;

                // AUDIO_VOLUME_NOTIFICATION_DATA:
                // GUID(16) DWORD channel(4) float volume(4) DWORD flags(4)
                float volume = BitConverter.Int32BitsToSingle(
                    System.Runtime.InteropServices.Marshal.ReadInt32(
                        notifyData, 20));
                int flags = System.Runtime.InteropServices.Marshal
                    .ReadInt32(notifyData, 24);
                bool muted = (flags & 1) != 0;

                if (!_owner._disposed)
                    _owner.HandleVolumeChanged(volume, muted);
            }
            catch { }

            return 0;
        }
    }

    // ------------------------------------------------------------------

    private void Raise(Action? handler) => handler?.Invoke();

    private void Raise<T>(Action<T>? handler, T arg) =>
        Post(() => handler?.Invoke(arg));

    private void Post(Action action)
    {
        var context = _context;
        if (context is null) action();
        else context.Post(_ => action(), null);
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;

        try
        {
            if (_volume is not null)
            {
                if (_callback is not null)
                    _volume.UnregisterControlChangeNotify(_callback);
                System.Runtime.InteropServices.Marshal.ReleaseComObject(_volume);
            }
        }
        catch { }

        try
        {
            if (_enumerator is not null && _client is not null)
                _enumerator.UnregisterEndpointNotificationCallback(_client);
        }
        catch { }

        try
        {
            if (_enumerator is not null)
                System.Runtime.InteropServices.Marshal.ReleaseComObject(
                    _enumerator);
        }
        catch { }

        if (_defaultDevice is not null) MarshalRelease(_defaultDevice);
    }
}
