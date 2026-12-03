using Microsoft.EntityFrameworkCore;
using SRM.Api.Data;
using SRM.Api.Models.Enums;
using SRM.Api.Services.Interfaces;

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
    }
}
