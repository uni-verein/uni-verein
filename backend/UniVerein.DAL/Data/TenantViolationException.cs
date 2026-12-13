using System;

namespace UniVerein.DAL.Data;

public class TenantViolationException : InvalidOperationException
{
    public TenantViolationException(string message) : base(message)
    {
    }
}
