namespace UniVerein.DAL.Data;

public record TenantRlsRoles(string AppRole = "app_tenant", string MigratorRole = "app_migrator", string WorkerRole = "platform_worker");
