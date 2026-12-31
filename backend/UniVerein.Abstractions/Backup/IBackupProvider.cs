using System.IO;
using System.Threading;
using System.Threading.Tasks;

namespace UniVerein.Api.Backup;

public interface IBackupProvider
{
    Task WriteDatabaseDumpAsync(Stream output, CancellationToken cancellationToken = default);

    Task RestoreDatabaseAsync(Stream sql, CancellationToken cancellationToken = default);
}
