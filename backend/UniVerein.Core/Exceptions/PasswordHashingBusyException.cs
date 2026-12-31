using System.Net;

namespace UniVerein.Api.Exceptions;

public class PasswordHashingBusyException : BaseHttpException
{
    public PasswordHashingBusyException()
        : base(ApiErrorCodes.PASSWORD_HASHING_BUSY, HttpStatusCode.ServiceUnavailable,
            errorMessage: "The server is busy. Please try again in a moment.")
    {
    }
}
