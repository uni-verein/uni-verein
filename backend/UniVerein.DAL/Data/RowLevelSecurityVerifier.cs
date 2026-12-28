using System.Collections.Generic;
using System.Data.Common;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore.Metadata;

namespace UniVerein.DAL.Data;

public static class RowLevelSecurityVerifier
{
    public static async Task<RowLevelSecurityReport> VerifyAsync(DbConnection connection, IModel model,
        CancellationToken cancellationToken = default)
    {
        List<string> problems = [];
        bool opened = connection.State != System.Data.ConnectionState.Open;
        if (opened)
            await connection.OpenAsync(cancellationToken);

        try
        {
            (bool superuser, bool bypassRls, string role) = await ReadRoleAsync(connection, cancellationToken);
            if (superuser)
                problems.Add($"The role {role} is a superuser, Row Level Security does not apply to it.");
            if (bypassRls)
                problems.Add($"The role {role} has BYPASSRLS, Row Level Security does not apply to it.");
            if (!superuser)
            {
                foreach (string memberOf in await ReadUnrestrictedMembershipsAsync(connection, cancellationToken))
                    problems.Add($"The role {role} is a member of {memberOf}, which Row Level Security does not restrict.");
            }

            Dictionary<string, TableState> states = await ReadTablesAsync(connection, cancellationToken);
            foreach (string table in TenantRlsScriptGenerator.TenantTables(model))
            {
                if (!states.TryGetValue(table, out TableState? state))
                {
                    problems.Add($"The table {table} does not exist.");
                    continue;
                }

                if (!state.Enabled)
                    problems.Add($"The table {table} has no Row Level Security.");
                if (!state.Forced)
                    problems.Add($"The table {table} does not force Row Level Security for its owner.");
                if (!state.HasPolicy)
                    problems.Add($"The table {table} has no policy {TenantRlsScriptGenerator.PolicyName}.");
                if (state.OwnerPrivileges && !superuser)
                    problems.Add($"The role {role} owns the table {table} or is a member of its owner.");
            }
        }
        finally
        {
            if (opened)
                await connection.CloseAsync();
        }

        return new RowLevelSecurityReport(problems.Distinct().ToList());
    }

    private static async Task<(bool Superuser, bool BypassRls, string Role)> ReadRoleAsync(DbConnection connection,
        CancellationToken cancellationToken)
    {
        await using DbCommand command = connection.CreateCommand();
        command.CommandText = "SELECT rolsuper, rolbypassrls, rolname FROM pg_roles WHERE rolname = current_user";
        await using DbDataReader reader = await command.ExecuteReaderAsync(cancellationToken);
        await reader.ReadAsync(cancellationToken);
        return (reader.GetBoolean(0), reader.GetBoolean(1), reader.GetString(2));
    }

    private static async Task<List<string>> ReadUnrestrictedMembershipsAsync(DbConnection connection,
        CancellationToken cancellationToken)
    {
        await using DbCommand command = connection.CreateCommand();
        command.CommandText = $"""
            SELECT r.rolname
            FROM pg_roles r
            WHERE r.rolname <> current_user AND pg_has_role(current_user, r.oid, 'MEMBER')
                  AND (r.rolsuper OR r.rolbypassrls
                       OR EXISTS (SELECT 1 FROM pg_policies p WHERE p.schemaname = 'public'
                                  AND p.policyname = '{TenantRlsScriptGenerator.MigratorPolicyName}' AND r.rolname = ANY (p.roles)))
            ORDER BY r.rolname
            """;
        List<string> roles = [];
        await using DbDataReader reader = await command.ExecuteReaderAsync(cancellationToken);
        while (await reader.ReadAsync(cancellationToken))
            roles.Add(reader.GetString(0));

        return roles;
    }

    private static async Task<Dictionary<string, TableState>> ReadTablesAsync(DbConnection connection,
        CancellationToken cancellationToken)
    {
        await using DbCommand command = connection.CreateCommand();
        command.CommandText = $"""
            SELECT c.relname, c.relrowsecurity, c.relforcerowsecurity, pg_has_role(current_user, c.relowner, 'MEMBER'),
                   EXISTS (SELECT 1 FROM pg_policies p WHERE p.schemaname = 'public' AND p.tablename = c.relname
                           AND p.policyname = '{TenantRlsScriptGenerator.PolicyName}')
            FROM pg_class c
            JOIN pg_namespace n ON n.oid = c.relnamespace
            WHERE n.nspname = 'public' AND c.relkind = 'r'
            """;
        Dictionary<string, TableState> states = new();
        await using DbDataReader reader = await command.ExecuteReaderAsync(cancellationToken);
        while (await reader.ReadAsync(cancellationToken))
            states[reader.GetString(0)] = new TableState(reader.GetBoolean(1), reader.GetBoolean(2), reader.GetBoolean(3), reader.GetBoolean(4));

        return states;
    }

    private record TableState(bool Enabled, bool Forced, bool OwnerPrivileges, bool HasPolicy);
}
