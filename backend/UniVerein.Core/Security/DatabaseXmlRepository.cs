using System.Collections.Generic;
using System.Linq;
using System.Xml.Linq;
using Microsoft.AspNetCore.DataProtection.Repositories;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using UniVerein.DAL.Data;
using UniVerein.DAL.Entities;

namespace UniVerein.Api.Security;

public class DatabaseXmlRepository : IXmlRepository
{
    private readonly IServiceScopeFactory _scopeFactory;

    public DatabaseXmlRepository(IServiceScopeFactory scopeFactory)
    {
        _scopeFactory = scopeFactory;
    }

    public IReadOnlyCollection<XElement> GetAllElements()
    {
        using IServiceScope scope = _scopeFactory.CreateScope();
        GlobalRepository repo = scope.ServiceProvider.GetRequiredService<GlobalRepository>();

        return repo.Query<DataProtectionKeyEntity>()
            .OrderBy(x => x.CreatedAt)
            .Select(x => x.Xml)
            .ToList()
            .Select(xml => XElement.Parse(xml))
            .ToList();
    }

    public void StoreElement(XElement element, string friendlyName)
    {
        using IServiceScope scope = _scopeFactory.CreateScope();
        GlobalRepository repo = scope.ServiceProvider.GetRequiredService<GlobalRepository>();

        repo.Add(new DataProtectionKeyEntity
        {
            FriendlyName = friendlyName,
            Xml = element.ToString(SaveOptions.DisableFormatting)
        });
        repo.SaveChangesAsync().GetAwaiter().GetResult();
    }
}
