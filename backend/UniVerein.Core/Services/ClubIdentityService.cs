using System.Linq;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using UniVerein.Api.Models;
using UniVerein.DAL.Data;
using UniVerein.DAL.Entities;

namespace UniVerein.Api.Services;

public class ClubIdentityService
{
    private readonly TenantRepository _repo;

    public ClubIdentityService(TenantRepository repo)
    {
        _repo = repo;
    }

    public async Task<ClubIdentity> GetAsync()
    {
        CreditorConfigEntity? creditor = await _repo.Query<CreditorConfigEntity>().Where(x => x.DeletedAt == null).FirstOrDefaultAsync();
        if (creditor != null)
            return new ClubIdentity(creditor.Name, BuildAddress(creditor.StreetNameAndNumber, creditor.PostCode, creditor.CityName), creditor.TaxNumber);

        WebPageConfigEntity? webPage = await _repo.Query<WebPageConfigEntity>().Where(x => x.DeletedAt == null).FirstOrDefaultAsync();
        return new ClubIdentity(string.IsNullOrWhiteSpace(webPage?.PageName) ? "Verein" : webPage.PageName, null, null);
    }

    public static string? BuildAddress(string? street, string? postalCode, string? city)
    {
        string place = string.Join(" ", new[] { postalCode, city }.Where(x => !string.IsNullOrWhiteSpace(x)));
        string address = string.Join(", ", new[] { street, place }.Where(x => !string.IsNullOrWhiteSpace(x)));
        return address.Length == 0 ? null : address;
    }
}
