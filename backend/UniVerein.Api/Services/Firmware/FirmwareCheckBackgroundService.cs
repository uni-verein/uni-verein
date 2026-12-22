using System;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Serilog;
using UniVerein.Api.Editions;
using UniVerein.Api.Tenancy;
using UniVerein.Api.Models.Enums;

namespace UniVerein.Api.Services.Firmware
{
    public class FirmwareCheckBackgroundService : BackgroundService
    {
        private readonly IServiceScopeFactory _scopeFactory;
        private readonly IFeatureGate _featureGate;
        private readonly TimeSpan _interval = TimeSpan.FromHours(1);

        public FirmwareCheckBackgroundService(IServiceScopeFactory scopeFactory, IFeatureGate featureGate)
        {
            _scopeFactory = scopeFactory;
            _featureGate = featureGate;
        }

        protected override async Task ExecuteAsync(CancellationToken cancellationToken)
        {
            if (!_featureGate.IsAvailable(Feature.VERSION_CHECK))
                return;

            using PeriodicTimer timer = new(_interval);

            while (!cancellationToken.IsCancellationRequested && await timer.WaitForNextTickAsync(cancellationToken))
            {
                await CheckFirmwareAsync(cancellationToken);
            }
        }

        private async Task CheckFirmwareAsync(CancellationToken cancellationToken)
        {
            try
            {
                await _scopeFactory.ForEachTenantAsync(async services =>
                {
                    try
                    {
                        await services.GetRequiredService<FirmwareService>().CheckLatestFirmwareAsync(cancellationToken);
                    }
                    catch (Exception ex)
                    {
                        Log.Error(ex, "FirmwareCheckBackgroundService: Error while firmware check of tenant {TenantId}.",
                            services.GetRequiredService<TenantContext>().TenantId);
                    }
                }, cancellationToken);
            }
            catch (Exception ex)
            {
                Log.Error(ex, "FirmwareCheckBackgroundService: Error while firmware check.");
            }
        }
    }
}