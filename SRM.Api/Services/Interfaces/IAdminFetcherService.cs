using SRM.Api.Utils;

namespace SRM.Api.Services.Interfaces
{
    public interface IAdminFetcherService
    {
        Task<string> GetAdminEmail();
        Task<Result<string>> GetAdminTelephone();
    }
}
