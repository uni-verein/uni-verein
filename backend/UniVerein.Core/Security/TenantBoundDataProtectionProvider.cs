using Microsoft.AspNetCore.DataProtection;
using UniVerein.DAL.Data;

namespace UniVerein.Api.Security;

public class TenantBoundDataProtectionProvider : IDataProtectionProvider
{
    private readonly IDataProtectionProvider _inner;
    private readonly ITenantContext _tenant;

    public TenantBoundDataProtectionProvider(IDataProtectionProvider inner, ITenantContext tenant)
    {
        _inner = inner;
        _tenant = tenant;
    }

    public IDataProtector CreateProtector(string purpose)
    {
        return new TenantBoundDataProtector(_inner, _tenant, [purpose]);
    }
}
