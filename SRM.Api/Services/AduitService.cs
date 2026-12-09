using Microsoft.EntityFrameworkCore;
using SRM.Api.Data;
using SRM.Api.Models.Entities;
using SRM.Api.Models.Pagination;
using SRM.Api.Services.Interfaces;
using SRM.Api.Utils.Extensions;

namespace SRM.Api.Services
{
    public class AduitService(AppDbContext _db) : IAuditService
    {
        public async Task<PagedResponse<AuditLog>> ReadAuditLog(PaginationParameters filter)
        {
            var query = _db.AuditLogs
                .AsNoTracking()
                .OrderByDescending(a => a.OccurredAt);

            var response = await query.ToPagedResponseAsync(filter.PageNumber, filter.PageSize);
            return response;
        }
    }
}
