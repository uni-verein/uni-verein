using System.Threading.Tasks;
using Microsoft.AspNetCore.Http;
using UniVerein.DAL.Entities;

namespace UniVerein.Api.Services.Accounts;

public interface IPublicBaseUrlResolver
{
    Task<string?> ResolveAsync();

    string CandidateFor(HttpRequest request);

    void Remember(WebPageConfigEntity config, HttpRequest request);
}
