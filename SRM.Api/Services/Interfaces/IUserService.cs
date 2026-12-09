using SRM.Api.Models.Dto.User;
using SRM.Api.Models.Entities;
using SRM.Api.Models.Enums;
using SRM.Api.Models.Pagination;
using SRM.Api.Utils;

namespace SRM.Api.Services.Interfaces
{
    public interface IUserService
    {
        AppUser CreateUser(string firstName, string lastName, string telefono, string email, string pwd, UserType userTyp);
        Task<Result<UserListingDto>> GetUserById(Guid userId);
        AppUser CreateUser(string email);

        Result<bool> ValidatePassword(string? password);
        Task<Result<bool>> ValidateUser(AppUser user, Guid? excludeUserId = null, bool validateEmailUnique = true);

        Task<Result<bool>> SendCodeForEmailUpdate(Guid userId, string newEmail);
        Task<Result<bool>> UpdateEmail(Guid userId, string newEmail, string code);
        Task<Result<bool>> UpdatePassword(string newPwd, string oldPwd, Guid userId);
        Task<Result<bool>> UpdatePasswordAdmin(string newPwd, Guid userId);
        Task<Result<UserListingDto>> UpdateUser(Guid userId, UpdateUserRequestDto request);
        Task<Result<UserListingDto>> UpdateUserExcludingEmail(Guid userId, UserUpdateOwnAccountRequestDto request);

        Task<bool> UserWithEmailHasReservations(string email, UserType? type = UserType.Guest);

        Task<bool> UserExists(Guid userId);
        Task<Result<UserListingDto>> GetUser(Guid userId);
        Task<PagedResponse<UserListingDto>> ListUsers(UserQueryParams filter);
        Task<Result<PagedResponse<UserSearchDto>>> SearchUsersAsync(string? query, UserQueryParams filter);
        Task DeleteUser(Guid userId);

        Task<Result<bool>> UserCanDeleteAccount(Guid userId);
    }
}