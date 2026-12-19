using System;
using System.Runtime.InteropServices;
using System.Threading;

namespace NexusDesktop.Services;

/// <summary>
/// Lightweight system sampler: real CPU usage (GetSystemTimes) and
/// physical memory (GlobalMemoryStatusEx). No admin rights required.
/// </summary>
public sealed class SystemMonitorService : IDisposable
{
    [DllImport("kernel32.dll")]
    private static extern bool GetSystemTimes(out long idleTime,
        out long kernelTime, out long userTime);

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

    private readonly object _gate = new();
    private Timer? _timer;
    private long _prevIdle, _prevKernel, _prevUser;
    private bool _hasPrevious;

    public double CpuPercent { get; private set; }
    public ulong TotalRam { get; private set; }
    public ulong UsedRam { get; private set; }
    public double RamPercent =>
        TotalRam == 0 ? 0 : UsedRam * 100.0 / TotalRam;

    public event Action? Updated;

    public void Start(int intervalMs = 1000)
    {
        lock (_gate)
        {
            if (_timer is not null) return;

            Sample();
            _timer = new Timer(_ =>
            {
                Sample();
                Updated?.Invoke();
            }, null, intervalMs, intervalMs);
        }
    }

    public void EnsureStarted(int intervalMs = 1000) => Start(intervalMs);

    public void Stop()
    {
        lock (_gate)
        {
            _timer?.Dispose();
            _timer = null;
            _hasPrevious = false;
        }
    }

    public void Sample()
    {
        try
        {
            if (GetSystemTimes(out long idle, out long kernel, out long user))
            {
                if (_hasPrevious)
                {
                    long idleDelta = idle - _prevIdle;
                    long kernelDelta = kernel - _prevKernel;
                    long userDelta = user - _prevUser;

                    long total = kernelDelta + userDelta;
                    if (total > 0)
                    {
                        // kernel includes idle time
                        double busy = total - idleDelta;
                        CpuPercent = Math.Clamp(
                            busy * 100.0 / total, 0, 100);
                    }
                }

                _prevIdle = idle;
                _prevKernel = kernel;
                _prevUser = user;
                _hasPrevious = true;
            }

            var status = new MEMORYSTATUSEX
            {
                dwLength = (uint)Marshal.SizeOf<MEMORYSTATUSEX>()
            };

            if (GlobalMemoryStatusEx(ref status))
            {
                TotalRam = status.ullTotalPhys;
                UsedRam = status.ullTotalPhys - status.ullAvailPhys;
            }
        }
        catch { }
    }

    public void Dispose() => Stop();
}
