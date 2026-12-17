using System.Collections.Generic;
using System.Threading.Tasks;
using UniVerein.Api.ApiRequests;
using UniVerein.Api.ApiResults;
using UniVerein.Api.Models;

namespace UniVerein.Api.Services;

public interface ISystemMailSender
{
    Task<List<EmailResult>> SendBatchAsync(List<(Recipient Recipient, EmailRequest Request)> mails);
}
