using System.Threading;
using System.Threading.Channels;
using System.Threading.Tasks;

namespace UniVerein.Api.Services.Receipts;

public class ReceiptFileMaintenanceQueue
{
    private readonly Channel<bool> _channel = Channel.CreateBounded<bool>(
        new BoundedChannelOptions(1) { FullMode = BoundedChannelFullMode.DropWrite });

    public void RequestRun()
    {
        _channel.Writer.TryWrite(true);
    }

    public ValueTask<bool> WaitForRequestAsync(CancellationToken cancellationToken)
    {
        return _channel.Reader.ReadAsync(cancellationToken);
    }
}
