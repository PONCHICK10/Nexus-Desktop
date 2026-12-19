using System;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using NexusDesktop.Models;

namespace NexusDesktop.Services;

/// <summary>Состояние отдельного источника данных.</summary>
public enum MetricState
{
    Loading,
    Ok,
    /// <summary>Источник недоступен (нет прав, драйвер, ошибка).</summary>
    Unavailable,
    /// <summary>Пользователь отключил источник в диагностике.</summary>
    Disabled
}

/// <summary>
/// Неизменяемый снимок системных показателей. Публикуется в UI-потоке.
/// </summary>
public sealed record SystemStatsSnapshot(
    bool Loading,
    double CpuPercent,
    ulong TotalRam,
    ulong UsedRam,
    double? GpuPercent,
    MetricState GpuState,
    double? TemperatureC,
    MetricState TempState,
    double? DiskFreePercent,
    MetricState DiskState,
    double DownBps,
    double UpBps,
    MetricState NetState,
    DateTime UpdatedAt,
    string? LastProviderError)
{
    public double RamPercent =>
        TotalRam == 0 ? 0 : UsedRam * 100.0 / TotalRam;

    public static SystemStatsSnapshot LoadingSnapshot { get; } = new(
        true, 0, 0, 0, null, MetricState.Loading, null, MetricState.Loading,
        null, MetricState.Loading, 0, 0, MetricState.Loading,
        DateTime.MinValue, null);
}

/// <summary>
/// Независимые источники системных данных: CPU (GetSystemTimes),
/// RAM (GlobalMemoryStatusEx), GPU (PDH), температура (WMI ACPI,
/// необязательно), диск (GetDiskFreeSpaceEx), сеть (IP Helper).
/// Каждый провайдер изолирован: ошибка или зависание одного не
/// влияет на остальные. Сбор выполняется вне UI-потока, обновления
/// публикуются в UI-потоке. Основные данные не требуют прав
/// администратора.
/// </summary>
public sealed class SystemMonitorService : IDisposable
{
    private readonly object _gate = new();
    private Timer? _timer;
    private int _subscribers;
    private bool _enabled = true;
    private int _sampling;               // защита от параллельных замеров
    private bool _disposed;
    private CancellationTokenSource? _cts;

    // Состояние провайдеров с «отключением повторов до восстановления»:
    // таймаут нативного вызова не останавливается, поэтому после первой
    // ошибки/таймаута провайдер не вызывается повторно до RetryInterval.
    private static readonly TimeSpan RetryInterval = TimeSpan.FromMinutes(5);
    private static readonly TimeSpan ProviderTimeout = TimeSpan.FromSeconds(2);

    private MetricState _gpuState = MetricState.Loading;
    private DateTime _gpuRetryAt = DateTime.MinValue;
    private string? _gpuError;

    private MetricState _tempState = MetricState.Loading;
    private DateTime _tempRetryAt = DateTime.MinValue;
    private string? _tempError;

    private readonly NetworkMonitorService _netSampler = new();
    private bool _netPrimed;

    private SystemStatsSnapshot _current = SystemStatsSnapshot.LoadingSnapshot;

    public SystemMonitorService(SystemMonitorSettings? settings = null)
    {
        Settings = settings ?? new SystemMonitorSettings();
    }

    public SystemMonitorSettings Settings { get; private set; }

    /// <summary>Последний снимок (обновляется в UI-потоке).</summary>
    public SystemStatsSnapshot Current
    {
        get { lock (_gate) return _current; }
    }

    /// <summary>Время последнего успешного получения CPU.</summary>
    public DateTime? LastCpuAt { get; private set; }

    /// <summary>Время последнего успешного получения RAM.</summary>
    public DateTime? LastRamAt { get; private set; }

    public MetricState GpuState { get { lock (_gate) return _gpuState; } }
    public MetricState TempState { get { lock (_gate) return _tempState; } }
    public string? LastError { get; private set; }

    /// <summary>Обновление снимка. Вызывается ВСЕГДА в UI-потоке.</summary>
    public event Action<SystemStatsSnapshot>? Updated;

    // ------------------------------------------------------------------
    // Жизненный цикл (подписка виджетов + игровой режим)
    // ------------------------------------------------------------------

    /// <summary>Первый подписчик: запускает таймер (2 с по умолчанию).</summary>
    public void Attach()
    {
        lock (_gate)
        {
            _subscribers++;
            if (_subscribers == 1) StartLocked();
        }
    }

    /// <summary>Последний подписчик отписался: останавливаем таймер.</summary>
    public void Detach()
    {
        lock (_gate)
        {
            if (_subscribers > 0) _subscribers--;
            if (_subscribers == 0) StopLocked();
        }
    }

    public int SubscriberCount { get { lock (_gate) return _subscribers; } }

    /// <summary>Глобальное включение (игровой режим выключает).</summary>
    public void Start()
    {
        lock (_gate)
        {
            _enabled = true;
            if (_subscribers > 0) StartLocked();
        }
    }

    public void Stop()
    {
        lock (_gate)
        {
            // Игровой режим: таймер выключен, повторный Attach()
            // виджета не должен его поднимать до Start().
            _enabled = false;
            StopLocked();
        }
    }

    public void EnsureStarted()
    {
        lock (_gate)
        {
            if (_subscribers > 0 && _timer is null) StartLocked();
        }
    }

    private void StartLocked()
    {
        if (_disposed || _timer is not null || !_enabled) return;

        _cts = new CancellationTokenSource();
        int interval = Math.Clamp(Settings.IntervalMs, 1000, 60000);
        _timer = new Timer(_ => _ = SampleSafeAsync(), null,
            0, interval);
        DiagnosticLog.Info("SystemMonitor",
            $"Сбор показателей запущен (интервал {interval} мс)");
    }

    private void StopLocked()
    {
        _timer?.Dispose();
        _timer = null;
        _cts?.Cancel();
        _cts?.Dispose();
        _cts = null;
        _netPrimed = false;
    }

    /// <summary>Обновить настройки (диагностика: GPU/температуры).</summary>
    public void Configure(SystemMonitorSettings settings)
    {
        lock (_gate)
        {
            Settings = settings;
            if (_timer is not null)
            {
                StopLocked();
                StartLocked();
            }
        }
    }

    /// <summary>Сбросить latch неисправных провайдеров (кнопка повтора).</summary>
    public void ResetProviderLatches()
    {
        lock (_gate)
        {
            _gpuState = MetricState.Loading;
            _gpuRetryAt = DateTime.MinValue;
            _gpuError = null;
            _tempState = MetricState.Loading;
            _tempRetryAt = DateTime.MinValue;
            _tempError = null;
        }
        DiagnosticLog.Info("SystemMonitor",
            "Повторные попытки GPU/температур разрешены");
    }

    // ------------------------------------------------------------------
    // Сбор
    // ------------------------------------------------------------------

    private async Task SampleSafeAsync()
    {
        // Ни одного параллельного замера: предыдущий ещё идёт — выходим.
        if (Interlocked.Exchange(ref _sampling, 1) == 1) return;

        var token = _cts?.Token ?? CancellationToken.None;
        try
        {
            var snapshot = await Task.Run(() => Collect(token), token);
            Publish(snapshot);
        }
        catch (OperationCanceledException)
        {
            // Сервис остановлен — молча.
        }
        catch (Exception ex)
        {
            LastError = ex.Message;
            DiagnosticLog.Error("SystemMonitor",
                "Сбой сбора показателей", ex);
        }
        finally
        {
            Interlocked.Exchange(ref _sampling, 0);
        }
    }

    /// <summary>Выполняется в фоновом потоке (Task.Run).</summary>
    private SystemStatsSnapshot Collect(CancellationToken token)
    {
        token.ThrowIfCancellationRequested();

        // --- CPU и RAM: лёгкие нативные вызовы, всегда доступны ---
        double cpu = 0;
        ulong totalRam = 0, usedRam = 0;
        DateTime? cpuAt = null, ramAt = null;
        string? error = null;

        try
        {
            // Первый замер CPU — базовый (дельта), возвращает -1:
            // до второго тика показываем «Загрузка», а не −1 %.
            double sampledCpu = CpuSampler.Sample();
            if (sampledCpu >= 0)
            {
                cpu = sampledCpu;
                cpuAt = DateTime.Now;
            }
        }
        catch (Exception ex) { error = "CPU: " + ex.Message; }

        try
        {
            if (RamSampler.Sample(out totalRam, out usedRam))
                ramAt = DateTime.Now;
        }
        catch (Exception ex) { error = $"RAM: {ex.Message}"; }

        // --- Диск ---
        double? diskFree = null;
        var diskState = MetricState.Unavailable;
        if (!Settings.DiskEnabled)
        {
            diskState = MetricState.Disabled;
        }
        else
        {
            try
            {
                var root = Path.GetPathRoot(AppContext.BaseDirectory)
                           ?? "C:\\";
                if (GetDiskFreeSpaceEx(root, out _, out var total, out var free)
                    && total > 0)
                {
                    diskFree = free * 100.0 / total;
                    diskState = MetricState.Ok;
                }
                else
                {
                    diskState = MetricState.Unavailable;
                }
            }
            catch (Exception ex)
            {
                diskState = MetricState.Unavailable;
                error ??= "Disk: " + ex.Message;
            }
        }

        // --- Сеть (свой сэмплер, без таймера) ---
        double down = 0, up = 0;
        var netState = MetricState.Unavailable;
        if (!Settings.NetworkEnabled)
        {
            netState = MetricState.Disabled;
        }
        else
        {
            try
            {
                _netSampler.Sample();
                if (_netPrimed)
                {
                    down = _netSampler.DownBps;
                    up = _netSampler.UpBps;
                    netState = MetricState.Ok;
                }
                else
                {
                    _netPrimed = true; // первый замер — базовый
                    netState = MetricState.Loading;
                }
            }
            catch (Exception ex)
            {
                netState = MetricState.Unavailable;
                error ??= "Net: " + ex.Message;
            }
        }

        // --- GPU и температура: потенциально зависающие сторонние
        //     источники. Изоляция: отдельная задача + таймаут + latch
        //     (после ошибки повтор только через RetryInterval), чтобы
        //     не накапливать зависшие потоки. ---
        double? gpu = null;
        MetricState gpuState;
        if (!Settings.GpuEnabled)
        {
            gpuState = MetricState.Disabled;
        }
        else
        {
            var (state, value, err) = RunIsolated(
                () => GpuSampler.Sample(),
                ref _gpuState, ref _gpuRetryAt, ref _gpuError,
                "GPU");
            gpuState = state;
            gpu = value;
            error ??= err;
        }

        double? temp = null;
        MetricState tempState;
        if (!Settings.TemperatureEnabled)
        {
            tempState = MetricState.Disabled;
        }
        else
        {
            var (state, value, err) = RunIsolated(
                () => TemperatureSampler.Sample(),
                ref _tempState, ref _tempRetryAt, ref _tempError,
                "Temperature");
            tempState = state;
            temp = value;
            error ??= err;
        }

        token.ThrowIfCancellationRequested();

        if (cpuAt is not null) LastCpuAt = cpuAt;
        if (ramAt is not null) LastRamAt = ramAt;

        return new SystemStatsSnapshot(
            cpuAt is null, cpu, totalRam, usedRam,
            gpu, gpuState,
            temp, tempState,
            diskFree, diskState,
            down, up, netState,
            DateTime.Now, error);
    }

    /// <summary>
    /// Запуск одного потенциально зависающего провайдера с таймаутом.
    /// Если провайдер не уложился или упал — состояние Unavailable и
    /// повтор запрещён до RetryInterval (таймаут не убивает нативный
    /// вызов, поэтому нельзя запускать его заново каждый тик).
    /// </summary>
    private (MetricState State, double? Value, string? Error) RunIsolated(
        Func<double?> sampler,
        ref MetricState state, ref DateTime retryAt, ref string? lastError,
        string name)
    {
        var now = DateTime.Now;

        if (state == MetricState.Unavailable && now < retryAt)
            return (MetricState.Unavailable, null, lastError);

        try
        {
            var task = Task.Run(sampler);
            if (!task.Wait(ProviderTimeout))
            {
                lastError = $"{name}: таймаут {ProviderTimeout.TotalSeconds:0} с";
                state = MetricState.Unavailable;
                retryAt = now + RetryInterval;
                DiagnosticLog.Warn("SystemMonitor",
                    $"{name} не ответил за {ProviderTimeout.TotalSeconds:0} с " +
                    "— повтор через 5 мин");
                return (state, null, lastError);
            }

            var value = task.Result;
            if (value is null)
            {
                lastError ??= $"{name}: данные недоступны";
                state = MetricState.Unavailable;
                retryAt = now + RetryInterval;
                return (state, null, lastError);
            }

            state = MetricState.Ok;
            lastError = null;
            return (state, value, null);
        }
        catch (AggregateException aex)
        {
            lastError = $"{name}: {aex.InnerException?.Message ?? aex.Message}";
            state = MetricState.Unavailable;
            retryAt = now + RetryInterval;
            DiagnosticLog.Warn("SystemMonitor",
                $"{name} недоступен: {lastError} (повтор через 5 мин)");
            return (state, null, lastError);
        }
        catch (Exception ex)
        {
            lastError = $"{name}: {ex.Message}";
            state = MetricState.Unavailable;
            retryAt = now + RetryInterval;
            DiagnosticLog.Warn("SystemMonitor",
                $"{name} недоступен: {lastError} (повтор через 5 мин)");
            return (state, null, lastError);
        }
    }

    private void Publish(SystemStatsSnapshot snapshot)
    {
        if (_disposed) return;

        void Deliver()
        {
            if (_disposed) return;
            lock (_gate) _current = snapshot;
            Updated?.Invoke(snapshot);
        }

        var dispatcher = Application.Current?.Dispatcher;
        if (dispatcher is null || dispatcher.CheckAccess()) Deliver();
        else dispatcher.BeginInvoke((Action)Deliver);
    }

    // ------------------------------------------------------------------
    // Провайдеры
    // ------------------------------------------------------------------

    /// <summary>CPU: GetSystemTimes, дельта между замерами.</summary>
    private static class CpuSampler
    {
        [DllImport("kernel32.dll")]
        private static extern bool GetSystemTimes(out long idleTime,
            out long kernelTime, out long userTime);

        private static long _prevIdle, _prevKernel, _prevUser;
        private static bool _hasPrevious;
        private static readonly object Lock = new();

        /// <summary>Возвращает загрузку 0..100 или -1 (нет данных).</summary>
        public static double Sample()
        {
            if (!GetSystemTimes(out long idle, out long kernel, out long user))
                return -1;

            lock (Lock)
            {
                if (!_hasPrevious)
                {
                    _prevIdle = idle;
                    _prevKernel = kernel;
                    _prevUser = user;
                    _hasPrevious = true;
                    return -1;
                }

                long idleDelta = idle - _prevIdle;
                long kernelDelta = kernel - _prevKernel;
                long userDelta = user - _prevUser;

                _prevIdle = idle;
                _prevKernel = kernel;
                _prevUser = user;

                long total = kernelDelta + userDelta;
                if (total <= 0) return -1;

                // kernel включает idle
                double busy = total - idleDelta;
                return Math.Clamp(busy * 100.0 / total, 0, 100);
            }
        }
    }

    /// <summary>RAM: GlobalMemoryStatusEx, без прав администратора.</summary>
    private static class RamSampler
    {
        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Auto)]
        private struct MEMORYSTATUSEX
        {
            public uint dwLength;
            public uint dwMemoryLoad;
            public ulong ullTotalPhys;
            public ulong ullAvailPhys;
            public ulong ullTotalPageFile;
            public ulong ullAvailPageFile;
            public ulong ullTotalVirtual;
            public ulong ullAvailVirtual;
            public ulong ullAvailExtendedVirtual;
        }

        [DllImport("kernel32.dll", CharSet = CharSet.Auto)]
        private static extern bool GlobalMemoryStatusEx(
            ref MEMORYSTATUSEX buffer);

        public static bool Sample(out ulong total, out ulong used)
        {
            total = 0;
            used = 0;
            var status = new MEMORYSTATUSEX
            {
                dwLength = (uint)Marshal.SizeOf<MEMORYSTATUSEX>()
            };
            if (!GlobalMemoryStatusEx(ref status)) return false;
            total = status.ullTotalPhys;
            used = status.ullTotalPhys - status.ullAvailPhys;
            return true;
        }
    }

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern bool GetDiskFreeSpaceEx(string lpDirectoryName,
        out ulong lpFreeBytesAvailableToCaller,
        out ulong lpTotalNumberOfBytes,
        out ulong lpTotalNumberOfFreeBytes);

    /// <summary>
    /// GPU: агрегированная загрузка через PDH-счётчики
    /// "\\GPU Engine(*)\\Utilization Percentage". Локализация не важна —
    /// используется английское имя счётчика (PdhAddEnglishCounter).
    /// Нет данных/нет драйвера → Unavailable (не блокирует остальное).
    /// </summary>
    private static class GpuSampler
    {
        [DllImport("pdh.dll", CharSet = CharSet.Unicode)]
        private static extern int PdhOpenQuery(IntPtr dwUserData,
            IntPtr dwUserDataLen, out IntPtr phQuery);

        [DllImport("pdh.dll", CharSet = CharSet.Unicode)]
        private static extern int PdhAddEnglishCounter(IntPtr hQuery,
            string szFullCounterPath, IntPtr dwUserData, out IntPtr phCounter);

        [DllImport("pdh.dll")]
        private static extern int PdhCollectQueryData(IntPtr hQuery);

        [DllImport("pdh.dll")]
        private static extern int PdhGetFormattedCounterValue(
            IntPtr hCounter, int dwFormat, out int lpdwType,
            out double lpdValue);

        [DllImport("pdh.dll")]
        private static extern int PdhCloseQuery(IntPtr hQuery);

        private const int PDH_FMT_DOUBLE = 0x00000200;

        public static double? Sample()
        {
            if (PdhOpenQuery(IntPtr.Zero, 0, out var query) != 0)
                return null;

            try
            {
                const string path =
                    "\\GPU Engine(*)\\Utilization Percentage";
                if (PdhAddEnglishCounter(query, path, IntPtr.Zero,
                        out var counter) != 0)
                    return null;

                // Базовый сбор, короткая пауза и целевой сбор:
                // значение считается как дельта за интервал.
                if (PdhCollectQueryData(query) != 0) return null;
                System.Threading.Thread.Sleep(150);
                if (PdhCollectQueryData(query) != 0) return null;

                if (PdhGetFormattedCounterValue(counter, PDH_FMT_DOUBLE,
                        out _, out var value) != 0)
                    return null;

                if (double.IsNaN(value) || double.IsInfinity(value))
                    return null;

                // Сумма по всем engine-инстансам может превышать 100.
                return Math.Clamp(value, 0, 100);
            }
            finally
            {
                PdhCloseQuery(query);
            }
        }
    }

    /// <summary>
    /// Температура: WMI root\wmi MSAcpi_ThermalZoneTemperature.
    /// Необязательный источник: часто требует прав или отсутствует на
    /// десктопах → честно Unavailable, не влияя на CPU/RAM.
    /// </summary>
    private static class TemperatureSampler
    {
        public static double? Sample()
        {
            // Прямой COM-interop с WMI без внешних NuGet-пакетов.
            Type? locatorType = Type.GetTypeFromProgID("WbemScripting.SWbemLocator");
            if (locatorType is null) return null;

            dynamic? locator = null;
            dynamic? services = null;
            dynamic? results = null;
            try
            {
                locator = Activator.CreateInstance(locatorType);
                if (locator is null) return null;

                services = locator.ConnectServer(".", "root\\wmi",
                    null, null, null, null, null, null);
                results = services.ExecQuery(
                    "SELECT * FROM MSAcpi_ThermalZoneTemperature");

                // SWbemObjectSet: перечисление через Count/ItemIndex
                // (надёжнее, чем приведение к IEnumerable).
                int count = Convert.ToInt32(results.Count);
                if (count > 64) count = 64;
                double? max = null;
                for (int i = 0; i < count; i++)
                {
                    dynamic? obj = results.ItemIndex(i);
                    if (obj is null) continue;
                    dynamic? prop = obj.Properties_(
                        "CurrentTemperature");
                    dynamic? value = prop?.Value;
                    if (value is null) continue;
                    double deciKelvin = Convert.ToDouble(value);
                    double celsius = deciKelvin / 10.0 - 273.15;
                    if (celsius is < -50 or > 150) continue;
                    max = max is null ? celsius : Math.Max(max.Value, celsius);
                }

                return max;
            }
            catch
            {
                // Нет прав, нет датчика, служба WMI недоступна.
                return null;
            }
            finally
            {
                ReleaseCom(results);
                ReleaseCom(services);
                ReleaseCom(locator);
            }
        }

        private static void ReleaseCom(object? com)
        {
            if (com is not null && Marshal.IsComObject(com))
            {
                try { Marshal.ReleaseComObject(com); }
                catch { /* уже освобождено */ }
            }
        }
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;

        lock (_gate)
        {
            StopLocked();
            _subscribers = 0;
        }

        _netSampler.Dispose();
        DiagnosticLog.Info("SystemMonitor", "Сервис остановлен");
    }
}
