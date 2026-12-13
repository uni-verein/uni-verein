using System.Threading.Tasks;
using UniVerein.DAL.Data;

namespace UniVerein.Api.Services;

public interface IReferenceDataSeeder
{
    Task SeedAsync(TenantRepository repo);
}
