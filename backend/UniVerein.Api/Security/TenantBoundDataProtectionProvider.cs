using Microsoft.AspNetCore.DataProtection;
using UniVerein.DAL.Data;

namespace UniVerein.Api.Security;

public class TenantBoundDataProtectionProvider : IDataProtectionProvider
{
    private readonly IDataProtectionProvider _inner;
    private readonly ITenantProvider _tenant;

    public TenantBoundDataProtectionProvider(IDataProtectionProvider inner, ITenantProvider tenant)
    {
        _inner = inner;
        _tenant = tenant;
    }

    public IDataProtector CreateProtector(string purpose)
    {
        return new TenantBoundDataProtector(_inner, _tenant, [purpose]);
    }
}
