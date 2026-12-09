using SRM.Api.Models.Entities;
using SRM.Api.Models.Pagination;

namespace SRM.Api.Services.Interfaces
{
    public interface IAuditService
    {
        Task<PagedResponse<AuditLog>> ReadAuditLog(PaginationParameters filter);
    }
}
