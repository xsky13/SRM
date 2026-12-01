using SRM.Api.Utils;

namespace SRM.Api.Services.Interfaces
{
    public interface IPriceCalculationService
    {
        Task<Result<decimal>> GetFullPrice(Guid apartmentId, DateOnly checkInDate, DateOnly checkOutDate);
        Task<Result<decimal>> GetSignPrice(Guid apartmentId, DateOnly checkInDate, DateOnly checkOutDate);
        Task<Result<decimal>> GetRestPrice(Guid reservationId);
    }
}
