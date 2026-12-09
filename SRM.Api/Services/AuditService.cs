using Microsoft.EntityFrameworkCore;
using SRM.Api.Data;
using SRM.Api.Models.Dto.Audit;
using SRM.Api.Models.Entities;
using SRM.Api.Models.Pagination;
using SRM.Api.Services.Interfaces;
using SRM.Api.Utils.Extensions;

namespace SRM.Api.Services
{
    public class AuditService(AppDbContext _db) : IAuditService
    {
        private readonly List<string> allowedActions = ["Created", "Updated", "Deleted"];
        private readonly List<string> allowedEntities = ["Apartment", "AppUser", "Image", "Payment", "Reservation", "VerificationCode"];

        public async Task<PagedResponse<AuditLog>> ReadAuditLog(AuditParameterFilters filter)
        {
            var query = _db.AuditLogs
                .AsNoTracking();

            if (filter.Action != "" && allowedActions.Contains(filter.Action))
                query = query.Where(a => a.Action == filter.Action);

            if (filter.EntityType != "" && allowedEntities.Contains(filter.EntityType))
                query = query.Where(a => a.EntityType == filter.EntityType);

            if (filter.BeforeDate.HasValue)
                query = query.Where(a => a.OccurredAt <= filter.BeforeDate);

            if (filter.AfterDate.HasValue)
                query = query.Where(a => a.OccurredAt >= filter.AfterDate);

            query = query
                .OrderByDescending(a => a.OccurredAt)
                .ThenBy(a => a.Id);

            var response = await query.ToPagedResponseAsync(filter.PageNumber, filter.PageSize);
            return response;
        }
    }
}
