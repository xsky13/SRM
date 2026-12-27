using SRM.Api.Data;
using SRM.Api.Repository.Interfaces;

namespace SRM.Api.Repository
{
    public class ApartmentRepository(AppDbContext _db) : IApartmentRepository
    {
        public async Task<bool> ApartmentIsDisabled(Guid apartmentId)
        {
            return (await _db.Apartments.FindAsync(apartmentId))?.IsDisabled ?? false;
        }
    }
}
