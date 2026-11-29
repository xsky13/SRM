using SRM.Api.Models.Entities;
using SRM.Api.Models.Enums;
using SRM.Api.Utils;

namespace SRM.Api.Repository.Interfaces
{
    public interface IReservationRepository
    {
        public Task<Result<Reservation>> CreateReservation(Guid id, ReservationState state, DateOnly checkInDate, DateOnly checkOutDate, Guid apartmentId, Guid userId);
    }
}
