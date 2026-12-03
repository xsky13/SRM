using Microsoft.EntityFrameworkCore;
using SRM.Api.Data;
using SRM.Api.Models.Enums;
using SRM.Api.Services.Interfaces;
using SRM.Api.Utils;

namespace SRM.Api.Services
{
    public class AdminFetcherService(AppDbContext _db, IConfiguration _configuration) : IAdminFetcherService
    {
        public async Task<string> GetAdminEmail()
        {
            string? adminEmail = await _db.AppUsers
                .Where(u => u.Usertype == UserType.Admin)
                .Select(u => u.Email)
                .FirstOrDefaultAsync();

            return adminEmail ?? _configuration["ADMIN_MAIL"] ?? "";
        }

        public async Task<Result<string>> GetAdminTelephone()
        {
            string? adminTelefono = await _db.AppUsers
                .Where(u => u.Usertype == UserType.Admin)
                .Select(u => u.Telefono)
                .FirstOrDefaultAsync();

            if (adminTelefono == null) return Result<string>.Fail("No se encontro usuario administrador");

            return Result<string>.Ok(adminTelefono);
        }
    }
}
