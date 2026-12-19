using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;

namespace NexusDesktop.Services;

/// <summary>
/// Real per-adapter network throughput via the IP Helper API
/// (GetIfTable). Loopback and down interfaces are skipped.
/// </summary>
public sealed class NetworkMonitorService : IDisposable
{
    [DllImport("iphlpapi.dll", SetLastError = true)]
    private static extern uint GetIfTable(byte[]? pIfTable,
        ref uint pdwSize, bool bOrder);

    private const int OffsetName = 0;        // WCHAR[256]
    private const int OffsetType = 512;
    private const int OffsetOperStatus = 544;
    private const int OffsetInOctets = 552;
    private const int OffsetOutOctets = 576;
    private const int OffsetDescrLen = 600;
    private const int OffsetDescr = 604;
    private const int FixedRowSize = 860;
    private const uint IfTypeSoftwareLoopback = 24;
    private const uint IfOperStatusUp = 1;

    private readonly object _gate = new();
    private Timer? _timer;
    private readonly Dictionary<string, (ulong In, ulong Out, long Ticks)> _last = new();
    private string? _selectedAdapter;

    public double DownBps { get; private set; }
    public double UpBps { get; private set; }
    public string AdapterName { get; private set; } = "";

    public event Action? Updated;

    /// <summary>Adapter name filter; null/empty = automatic choice.</summary>
    public void Configure(string? adapterNameFilter)
    {
        lock (_gate) _selectedAdapter = adapterNameFilter;
    }

    public void Start(int intervalMs = 1000)
    {
        lock (_gate)
        {
            if (_timer is not null) return;

            Sample();
            _timer = new Timer(_ =>
            {
                Sample();
                PublishUpdated();
            }, null, intervalMs, intervalMs);
        }
    }

    /// <summary>
    /// Обработчики пишут в WPF-элементы, поэтому событие публикуется
    /// только в UI-потоке (иначе кроем приложение исключением вне UI).
    /// </summary>
    private void PublishUpdated()
    {
        void Deliver() => Updated?.Invoke();

        var dispatcher = System.Windows.Application.Current?.Dispatcher;
        if (dispatcher is null || dispatcher.CheckAccess()) Deliver();
        else dispatcher.BeginInvoke((Action)Deliver);
    }

    private int _subscribers;

    /// <summary>Первый виджет «Интернет» запускает сбор.</summary>
    public void Attach()
    {
        lock (_gate)
        {
            _subscribers++;
            if (_subscribers == 1 && _timer is null) Start();
        }
    }

    /// <summary>Последний виджет отписался — сбор останавливается.</summary>
    public void Detach()
    {
        lock (_gate)
        {
            if (_subscribers > 0) _subscribers--;
            if (_subscribers == 0) Stop();
        }
    }

    public void EnsureStarted(string? adapterFilter = null)
    {
        Configure(adapterFilter);
        Start();
    }

    public void Stop()
    {
        lock (_gate)
        {
            _timer?.Dispose();
            _timer = null;
            _last.Clear();
        }
    }

    private sealed class Row
    {
        public string Name = "";
        public string Description = "";
        public uint Type;
        public uint OperStatus;
        public ulong In;
        public ulong Out;
    }

    private static List<Row> ReadRows()
    {
        var rows = new List<Row>();

        uint size = 0;
        GetIfTable(null, ref size, false);
        if (size == 0 || size > 4 * 1024 * 1024) return rows;

        var buffer = new byte[size];
        if (GetIfTable(buffer, ref size, false) != 0) return rows;
        if (buffer.Length < 4) return rows;

        uint count = BitConverter.ToUInt32(buffer, 0);
        if (count == 0) return rows;

        int rowSize = (size - 4) % count == 0
            ? (int)((size - 4) / count)
            : FixedRowSize;

        if (rowSize < OffsetDescr + 4) return rows;

        for (uint i = 0; i < count; i++)
        {
            int offset = 4 + (int)i * rowSize;
            if (offset + rowSize > buffer.Length) break;

            var row = new Row
            {
                Name = ReadWideString(buffer, offset + OffsetName, 256),
                Type = BitConverter.ToUInt32(buffer, offset + OffsetType),
                OperStatus = BitConverter.ToUInt32(buffer,
                    offset + OffsetOperStatus),
                In = BitConverter.ToUInt64(buffer, offset + OffsetInOctets),
                Out = BitConverter.ToUInt64(buffer, offset + OffsetOutOctets)
            };

            int descrLen = (int)Math.Min(
                (uint)256, BitConverter.ToUInt32(buffer,
                    offset + OffsetDescrLen));
            if (descrLen > 0 && offset + OffsetDescr + descrLen <= buffer.Length)
                row.Description = Encoding.ASCII.GetString(buffer,
                    offset + OffsetDescr, descrLen).TrimEnd('\0');

            if (string.IsNullOrWhiteSpace(row.Name))
                row.Name = row.Description;

            rows.Add(row);
        }

        return rows;
    }

    private static string ReadWideString(byte[] buffer, int offset, int maxChars)
    {
        var chars = new char[maxChars];
        int count = 0;

        for (int i = 0; i < maxChars; i++)
        {
            int at = offset + i * 2;
            if (at + 1 >= buffer.Length) break;

            char c = (char)(buffer[at] | (buffer[at + 1] << 8));
            if (c == '\0') break;

            chars[count++] = c;
        }

        return new string(chars, 0, count);
    }

    public void Sample()
    {
        try
        {
            var rows = ReadRows();
            long now = DateTime.UtcNow.Ticks;

            string? filter;
            lock (_gate) filter = _selectedAdapter;

            Row? chosen = null;

            foreach (var row in rows)
            {
                if (row.OperStatus != IfOperStatusUp) continue;
                if (row.Type == IfTypeSoftwareLoopback) continue;
                if (row.Name.Contains("Loopback", StringComparison.OrdinalIgnoreCase))
                    continue;

                if (!string.IsNullOrEmpty(filter))
                {
                    if (row.Name.Contains(filter, StringComparison.OrdinalIgnoreCase) ||
                        row.Description.Contains(filter,
                            StringComparison.OrdinalIgnoreCase))
                    {
                        chosen = row;
                        break;
                    }

                    continue;
                }

                // Automatic: prefer the adapter that currently carries
                // the most traffic; fall back to the first up adapter.
                if (chosen is null)
                {
                    chosen = row;
                    continue;
                }

                if (_last.TryGetValue(row.Name, out var prev))
                {
                    ulong inNow = row.In >= prev.In ? row.In - prev.In : 0;
                    ulong outNow = row.Out >= prev.Out ? row.Out - prev.Out : 0;

                    if (_last.TryGetValue(chosen.Name, out var prevChosen))
                    {
                        ulong cin = chosen.In >= prevChosen.In
                            ? chosen.In - prevChosen.In : 0;
                        ulong cout = chosen.Out >= prevChosen.Out
                            ? chosen.Out - prevChosen.Out : 0;

                        if (inNow + outNow > cin + cout)
                            chosen = row;
                    }
                }
            }

            if (chosen is null)
            {
                DownBps = 0;
                UpBps = 0;
                AdapterName = "";
                return;
            }

            AdapterName = string.IsNullOrWhiteSpace(chosen.Description)
                ? chosen.Name : chosen.Description;

            if (_last.TryGetValue(chosen.Name, out var previous))
            {
                double seconds = (now - previous.Ticks) / (double)
                    TimeSpan.TicksPerSecond;

                if (seconds > 0.2)
                {
                    DownBps = chosen.In >= previous.In
                        ? (chosen.In - previous.In) / seconds : 0;
                    UpBps = chosen.Out >= previous.Out
                        ? (chosen.Out - previous.Out) / seconds : 0;
                }
            }

            _last.Clear();
            _last[chosen.Name] = (chosen.In, chosen.Out, now);
        }
        catch
        {
            DownBps = 0;
            UpBps = 0;
        }
    }

    public static string FormatSpeed(double bytesPerSecond)
    {
        if (bytesPerSecond < 1024)
            return $"{bytesPerSecond:0} Б/с";

        if (bytesPerSecond < 1024 * 1024)
            return $"{bytesPerSecond / 1024:0.#} КБ/с";

        if (bytesPerSecond < 1024.0 * 1024 * 1024)
            return $"{bytesPerSecond / (1024 * 1024):0.#} МБ/с";

        return $"{bytesPerSecond / (1024.0 * 1024 * 1024):0.##} ГБ/с";
    }

    public void Dispose() => Stop();
}
