using System;
using System.Threading;
using NexusDesktop.Models;
using NexusDesktop.Services;
using Xunit;

namespace NexusDesktop.Tests;

/// <summary>
/// ТЗ 0.2.2 П1: независимый сбор данных виджета «Система».
/// Тяжёлые/недоступные провайдеры (GPU, температура) в этих тестах
/// отключены — базовые CPU/RAM должны собираться без них быстро.
/// </summary>
public sealed class SystemMonitorServiceTests : IDisposable
{
    public void Dispose()
    {
        // Каждый тест создаёт и закрывает свой сервис.
    }

    [Fact]
    public void Attach_WithoutGpuAndTemp_PublishesRealCpuAndRam()
    {
        var settings = new SystemMonitorSettings
        {
            IntervalMs = 1000,
            GpuEnabled = false,
            TemperatureEnabled = false,
            DiskEnabled = true,
            NetworkEnabled = true
        };

        using var service = new SystemMonitorService(settings);
        service.Attach();

        try
        {
            SystemStatsSnapshot? snapshot = null;
            var deadline = DateTime.UtcNow.AddSeconds(10);

            while (DateTime.UtcNow < deadline)
            {
                snapshot = service.Current;
                if (!snapshot.Loading &&
                    snapshot.TotalRam > 0 &&
                    snapshot.CpuPercent >= 0)
                    break;

                Thread.Sleep(100);
            }

            Assert.NotNull(snapshot);
            Assert.False(snapshot!.Loading,
                "Сбор должен завершиться и уйти из состояния Загрузка");
            Assert.InRange(snapshot.CpuPercent, 0, 100);
            Assert.True(snapshot.TotalRam > 0,
                "GlobalMemoryStatusEx должен вернуть общий объём памяти");
            Assert.True(snapshot.UsedRam <= snapshot.TotalRam,
                "Использованная память не может превышать общую");
            Assert.True(service.LastCpuAt is not null,
                "Время последнего успешного CPU должно быть записано");
            Assert.True(service.LastRamAt is not null,
                "Время последнего успешного RAM должно быть записано");
            Assert.Equal(MetricState.Ok, snapshot.DiskState);
            Assert.True(snapshot.DiskFreePercent is > 0 and <= 100,
                "Свободное место на диске должно быть в пределах 0..100");
        }
        finally
        {
            service.Detach();
        }

        // После отписки последнего подписчика таймер останавливается.
        Assert.Equal(0, service.SubscriberCount);
    }

    [Fact]
    public void AttachDetach_RefcountsSubscribers()
    {
        var settings = new SystemMonitorSettings
        {
            IntervalMs = 1000,
            GpuEnabled = false,
            TemperatureEnabled = false,
            DiskEnabled = false,
            NetworkEnabled = false
        };

        using var service = new SystemMonitorService(settings);

        service.Attach();
        service.Attach();
        Assert.Equal(2, service.SubscriberCount);

        service.Detach();
        Assert.Equal(1, service.SubscriberCount);
        service.Detach();
        Assert.Equal(0, service.SubscriberCount);
    }

    [Fact]
    public void DisabledProviders_ReportDisabledState_NotCrash()
    {
        var settings = new SystemMonitorSettings
        {
            IntervalMs = 1000,
            GpuEnabled = false,
            TemperatureEnabled = false,
            DiskEnabled = false,
            NetworkEnabled = false
        };

        using var service = new SystemMonitorService(settings);
        service.Attach();

        try
        {
            var deadline = DateTime.UtcNow.AddSeconds(10);
            SystemStatsSnapshot snapshot;
            do
            {
                snapshot = service.Current;
                if (!snapshot.Loading) break;
                Thread.Sleep(100);
            } while (DateTime.UtcNow < deadline);

            Assert.False(snapshot.Loading);
            Assert.Equal(MetricState.Disabled, snapshot.GpuState);
            Assert.Equal(MetricState.Disabled, snapshot.TempState);
            Assert.Equal(MetricState.Disabled, snapshot.DiskState);
            Assert.Equal(MetricState.Disabled, snapshot.NetState);
        }
        finally
        {
            service.Detach();
        }
    }
}
