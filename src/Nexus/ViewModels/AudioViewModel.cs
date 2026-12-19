using System.Collections.ObjectModel;
using NexusDesktop.Models;

namespace NexusDesktop.ViewModels;

public class AudioViewModel : ViewModelBase
{
    public AudioViewModel()
    {
        SwitchAB = new RelayCommand(() => App.Audio?.SwitchAB());
        Refresh = new RelayCommand(() => App.Audio?.RefreshDevices());
    }

    public string Heading => "Аудио";
    public string Subheading => "Наушники, динамики и громкость";
    public string MicNote =>
        "Переключение затрагивает только устройства воспроизведения. " +
        "Микрофон и устройства записи не изменяются.";

    public ObservableCollection<AudioDeviceModel> Devices { get; } = new();

    public AudioDeviceModel? SelectedDevice { get; set; }

    public string DefaultDeviceName =>
        App.Audio?.DefaultDevice?.Name ?? "Устройство не найдено";

    public string DeviceAName => App.Audio?.DeviceA?.Name ?? "Не назначено";
    public string DeviceBName => App.Audio?.DeviceB?.Name ?? "Не назначено";
    public string DeviceAId => App.Audio?.DeviceAId ?? "";
    public string DeviceBId => App.Audio?.DeviceBId ?? "";

    public double Volume
    {
        get => (App.Audio?.Volume ?? 1f) * 100;
        set => App.Audio?.SetVolume((float)(value / 100.0));
    }

    public bool IsMuted => App.Audio?.IsMuted ?? false;

    public bool TrayIconEnabled
    {
        get => App.Settings.Current.Audio.ShowTrayIcon;
        set
        {
            App.Settings.Current.Audio.ShowTrayIcon = value;
            App.Settings.Save();
            App.Tray?.SyncAudioIcon();
            OnPropertyChanged();
        }
    }

    public bool SwitchToastEnabled
    {
        get => App.Settings.Current.Audio.SwitchToast;
        set
        {
            App.Settings.Current.Audio.SwitchToast = value;
            App.Settings.Save();
            OnPropertyChanged();
        }
    }

    public RelayCommand SwitchAB { get; }
    public RelayCommand Refresh { get; }

    public void AssignA(AudioDeviceModel device)
    {
        App.Audio?.AssignDeviceA(device);
        NotifyAll();
    }

    public void AssignB(AudioDeviceModel device)
    {
        App.Audio?.AssignDeviceB(device);
        NotifyAll();
    }

    public void SwitchTo(AudioDeviceModel device) =>
        App.Audio?.SwitchToDevice(device.Id);

    public void Attach()
    {
        if (App.Audio is not null)
        {
            App.Audio.DevicesChanged += OnChanged;
            App.Audio.DefaultDeviceChanged += OnDefault;
            App.Audio.VolumeChanged += OnChanged;
        }

        OnChanged();
    }

    public void Detach()
    {
        if (App.Audio is null) return;
        App.Audio.DevicesChanged -= OnChanged;
        App.Audio.DefaultDeviceChanged -= OnDefault;
        App.Audio.VolumeChanged -= OnChanged;
    }

    private void OnChanged()
    {
        Devices.Clear();
        if (App.Audio is not null)
            foreach (var device in App.Audio.Devices)
                Devices.Add(device);

        NotifyAll();
    }

    private void OnDefault(AudioDeviceModel? _) => NotifyAll();

    private void NotifyAll()
    {
        OnPropertyChanged(nameof(Devices));
        OnPropertyChanged(nameof(DefaultDeviceName));
        OnPropertyChanged(nameof(DeviceAName));
        OnPropertyChanged(nameof(DeviceBName));
        OnPropertyChanged(nameof(Volume));
        OnPropertyChanged(nameof(IsMuted));
    }
}
