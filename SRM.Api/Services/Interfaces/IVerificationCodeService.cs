using SRM.Api.Models.Entities;
using SRM.Api.Utils;

namespace SRM.Api.Services.Interfaces
{
    public interface IVerificationCodeService
    {
        Task<Result<VerificationCode>> SendEmailResetCode(string rawEmail);
        Task<Result<VerificationCode>> SendCode(string rawEmail, bool checkEmailFirst = false);
        Task<Result<VerificationCode>> SendPasswordResetCode(string rawEmail);
        Task<Result<VerificationCode>> VerifyCode(string email, string? code);
    }
}
