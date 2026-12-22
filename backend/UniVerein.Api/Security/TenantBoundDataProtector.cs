using System;
using System.Linq;
using Microsoft.AspNetCore.DataProtection;
using UniVerein.DAL.Data;

namespace UniVerein.Api.Security;

public class TenantBoundDataProtector : IDataProtector
{
    private readonly IDataProtectionProvider _inner;
    private readonly ITenantProvider _tenant;
    private readonly string[] _purposes;

    public TenantBoundDataProtector(IDataProtectionProvider inner, ITenantProvider tenant, string[] purposes)
    {
        _inner = inner;
        _tenant = tenant;
        _purposes = purposes;
    }

    public IDataProtector CreateProtector(string purpose)
    {
        return new TenantBoundDataProtector(_inner, _tenant, _purposes.Append(purpose).ToArray());
    }

    public byte[] Protect(byte[] plaintext)
    {
        return Resolve().Protect(plaintext);
    }

    public byte[] Unprotect(byte[] protectedData)
    {
        return Resolve().Unprotect(protectedData);
    }

    private IDataProtector Resolve()
    {
        string tenantPurpose = $"UniVerein.Tenant:{_tenant.TenantId:N}";
        return _inner.CreateProtector(tenantPurpose, _purposes);
    }
}
