using SRM.Api.Models.Pagination;
using SRM.Api.Utils;
using System.Text.Json.Serialization;

namespace SRM.Api.Models.Dto.Audit
{
    public class AuditParameterFilters : PaginationParameters
    {
        public string Action { get; set; } = ""; // Created | Updated | Deleted
        public string EntityType { get; set; } = ""; // ["Apartment", "AppUser", "Image", "Payment", "Reservation", "VerificationCode"];
        [JsonConverter(typeof(UtcDateJsonConverter))]
        public DateTime? BeforeDate { get; set; }
        [JsonConverter(typeof(UtcDateJsonConverter))]
        public DateTime? AfterDate { get; set; }
    }
}
