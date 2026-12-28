using System.Collections.Generic;

namespace UniVerein.DAL.Data;

public record RowLevelSecurityReport(IReadOnlyList<string> Problems)
{
    public bool IsSecure => Problems.Count == 0;
}
