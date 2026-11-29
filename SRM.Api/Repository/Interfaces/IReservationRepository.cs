using SRM.Api.Models.Entities;
using SRM.Api.Models.Enums;
using SRM.Api.Utils;

namespace SRM.Api.Repository.Interfaces
{
    public interface IReservationRepository
    {
        public Task<Result<Reservation>> CreateReservation(Guid id, ReservationState state, DateTime checkInDate, DateTime checkOutDate, Guid apartmentId, Guid userId);
    }
}
