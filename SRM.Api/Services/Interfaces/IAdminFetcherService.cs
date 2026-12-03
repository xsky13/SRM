namespace SRM.Api.Services.Interfaces
{
    public interface IAdminFetcherService
    {
        Task<string> GetAdminEmail();
    }
}
