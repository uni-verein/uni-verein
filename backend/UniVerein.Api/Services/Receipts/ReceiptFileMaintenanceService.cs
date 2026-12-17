using System;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Serilog;

namespace UniVerein.Api.Services.Receipts;

public class ReceiptFileMaintenanceService : BackgroundService
{
    private static readonly TimeSpan StartupDelay = TimeSpan.FromSeconds(30);

    private readonly IServiceScopeFactory _scopeFactory;
    private readonly ReceiptFileMaintenanceQueue _queue;

    public ReceiptFileMaintenanceService(IServiceScopeFactory scopeFactory, ReceiptFileMaintenanceQueue queue)
    {
        _scopeFactory = scopeFactory;
        _queue = queue;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        try
        {
            await Task.Delay(StartupDelay, stoppingToken);
            while (!stoppingToken.IsCancellationRequested)
            {
                await RunOnceAsync(stoppingToken);
                await _queue.WaitForRequestAsync(stoppingToken);
            }
        }
        catch (OperationCanceledException)
        {
        }
    }

    private async Task RunOnceAsync(CancellationToken cancellationToken)
    {
        try
        {
            await ReceiptFileBackfillService.RunForAllTenantsAsync(_scopeFactory, cancellationToken);
            await ReceiptFileOrphanCheck.RunAsync(_scopeFactory, cancellationToken);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            Log.Error(ex, "ReceiptFileMaintenanceService: Error while checking the receipt files.");
        }
    }
}
