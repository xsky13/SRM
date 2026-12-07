using SRM.Api.Utils;

namespace SRM.Api.Services.Interfaces
{
    public interface IAuthService
    {
        Task<Result<string>> LoginUser(string email, string pwd);
        Task<Result<string>> RegisterUser(string firstName, string lastName, string telefono, string email, string pwd, string code);
        Task<Result<bool>> SendPasswordResetCode(string email);
        Task<Result<bool>> ValidatePasswordResetCode(string email, string code);
        Task<Result<bool>> ResetPassword(string email, string code, string newPassword);
    }
}
