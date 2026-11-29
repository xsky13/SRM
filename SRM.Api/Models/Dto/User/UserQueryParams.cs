using SRM.Api.Models.Pagination;

namespace SRM.Api.Models.Dto.User
{
    public class UserQueryParams : PaginationParameters
    {
        public bool FilterGuests { get; set; }
    }
}
