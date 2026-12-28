using System;
using System.Data.Common;
using System.Threading;
using System.Threading.Tasks;
using Npgsql;

namespace UniVerein.DAL.Data;

public class PostgresTenantConnectionInitializer : ITenantConnectionInitializer
{
    public const string SettingName = "app.tenant_id";

    public Task InitializeAsync(DbConnection connection, Guid tenantId, CancellationToken cancellationToken = default)
    {
        return SetAsync(connection, tenantId.ToString("D"), cancellationToken);
    }

    public async Task ResetAsync(DbConnection connection, CancellationToken cancellationToken = default)
    {
        try
        {
            await SetAsync(connection, string.Empty, cancellationToken);
        }
        catch (DbException)
        {
        }
    }

    private static async Task SetAsync(DbConnection connection, string value, CancellationToken cancellationToken)
    {
        if (connection is not NpgsqlConnection)
            return;

        await using DbCommand command = connection.CreateCommand();
        command.CommandText = $"SELECT set_config('{SettingName}', @value, false)";
        DbParameter parameter = command.CreateParameter();
        parameter.ParameterName = "value";
        parameter.Value = value;
        command.Parameters.Add(parameter);
        await command.ExecuteNonQueryAsync(cancellationToken);
    }
}
