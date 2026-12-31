using System.Threading.Tasks;

namespace UniVerein.Api.Services.Accounts;

public interface IFirstAdminInviter
{
    Task<FirstAdminInvitationResult> InviteAsync(string email, string publicBaseUrl);
}
