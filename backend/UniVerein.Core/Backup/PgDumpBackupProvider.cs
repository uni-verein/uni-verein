using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Configuration;
using UniVerein.Api.Helper;

namespace UniVerein.Api.Backup;

public class PgDumpBackupProvider : IBackupProvider
{
    public const string DropAllTablesSql = """
        DO $$
        DECLARE
            r record;
        BEGIN
            FOR r IN SELECT tablename FROM pg_tables WHERE schemaname = 'public' LOOP
                EXECUTE format('DROP TABLE IF EXISTS public.%I CASCADE', r.tablename);
            END LOOP;
        END $$;

        """;

    private readonly PostgresConnectionSettings _settings;

    public PgDumpBackupProvider(IConfiguration configuration)
    {
        _settings = PostgresConnectionSettings.From(configuration);
    }

    public static IReadOnlyList<string> BuildDumpArguments(PostgresConnectionSettings settings)
    {
        List<string> arguments = ["-h", settings.Host];
        if (settings.Port != null)
            arguments.AddRange(["-p", settings.Port.Value.ToString()]);

        arguments.AddRange(["-U", settings.User, "--format=plain", "--no-owner", "--clean", "--if-exists", settings.Database]);
        return arguments;
    }

    public static IReadOnlyList<string> BuildRestoreArguments(PostgresConnectionSettings settings)
    {
        List<string> arguments = ["-X", "-h", settings.Host];
        if (settings.Port != null)
            arguments.AddRange(["-p", settings.Port.Value.ToString()]);

        arguments.AddRange(["-U", settings.User, "-d", settings.Database, "-v", "ON_ERROR_STOP=1"]);
        return arguments;
    }

    public async Task WriteDatabaseDumpAsync(Stream output, CancellationToken cancellationToken = default)
    {
        ProcessStartInfo psi = CreateStartInfo("pg_dump", BuildDumpArguments(_settings));
        psi.RedirectStandardOutput = true;
        psi.RedirectStandardError = true;

        using Process process = new() { StartInfo = psi };
        process.Start();

        Task copyTask = process.StandardOutput.BaseStream.CopyToAsync(output, cancellationToken);
        Task<string> errorTask = process.StandardError.ReadToEndAsync(cancellationToken);

        await Task.WhenAll(copyTask, errorTask);
        await process.WaitForExitAsync(cancellationToken);

        if (process.ExitCode != 0)
            throw new Exception($"Backup failed: {await errorTask}");
    }

    public async Task RestoreDatabaseAsync(Stream sql, CancellationToken cancellationToken = default)
    {
        ProcessStartInfo psi = CreateStartInfo("psql", BuildRestoreArguments(_settings));
        psi.RedirectStandardInput = true;
        psi.RedirectStandardError = true;

        using Process process = new() { StartInfo = psi };
        process.Start();

        try
        {
            await process.StandardInput.BaseStream.WriteAsync(Encoding.UTF8.GetBytes(DropAllTablesSql), cancellationToken);
            await PsqlRestoreInput.CopyRestrictedAsync(sql, process.StandardInput.BaseStream,
                PsqlRestoreInput.CreateRestrictKey(), cancellationToken);
        }
        catch (IOException)
        {
        }

        try
        {
            process.StandardInput.Close();
        }
        catch (IOException)
        {
        }

        string errors = await process.StandardError.ReadToEndAsync(cancellationToken);
        await process.WaitForExitAsync(cancellationToken);

        if (process.ExitCode != 0)
            throw new Exception($"Restore failed: {errors}");
    }

    private ProcessStartInfo CreateStartInfo(string fileName, IReadOnlyList<string> arguments)
    {
        ProcessStartInfo psi = new()
        {
            FileName = fileName,
            UseShellExecute = false,
            CreateNoWindow = true
        };
        foreach (string argument in arguments)
            psi.ArgumentList.Add(argument);

        psi.Environment["PGPASSWORD"] = _settings.Password;
        return psi;
    }
}
