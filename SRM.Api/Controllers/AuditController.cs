using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SRM.Api.Models.Dto.Audit;
using SRM.Api.Models.Entities;
using SRM.Api.Models.Enums;
using SRM.Api.Models.Pagination;
using SRM.Api.Services.Interfaces;

namespace SRM.Api.Controllers
{
    [Route("api/[controller]")]
    [Authorize(Roles = "Admin")]
    public class AuditController(IAuditService _auditService) : ControllerBase
    {
        [HttpGet]
        public async Task<ActionResult<PagedResponse<AuditLog>>> GetAuditItems([FromQuery] AuditParameterFilters filter)
        {
            if (!User.IsInRole(UserType.Admin.ToString()))
                return Forbid();

            var result = await _auditService.ReadAuditLog(filter);
            return Ok(result);
        }
    }
}
