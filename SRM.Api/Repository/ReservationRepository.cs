using Microsoft.EntityFrameworkCore;
using SRM.Api.Data;
using SRM.Api.Models.Entities;
using SRM.Api.Models.Enums;
using SRM.Api.Repository.Interfaces;
using SRM.Api.Utils;

namespace SRM.Api.Repository
{
    public class ReservationRepository(AppDbContext _db) : IReservationRepository
    {
        public async Task<Result<Reservation>> CreateReservation(Guid id, ReservationState state, DateOnly checkInDate, DateOnly checkOutDate, Guid apartmentId, Guid userId)
        {
            var reservation = new Reservation
            {
                Id = id,
                CheckInDate = checkInDate,
                CheckOutDate = checkOutDate,
                State = state,
                CreatedAt = DateTime.UtcNow,
                UpdatedAt = DateTime.UtcNow,
                ApartmentId = apartmentId,
                AppUserId = userId
            };

            _db.Reservations.Add(reservation);

            try { await _db.SaveChangesAsync(); }
            catch (DbUpdateException ex) when (ex.IsOverlap())
            {
                _db.ChangeTracker.Clear();
                return Result<Reservation>.Fail("Ya hay una reserva con estas fechas");
            }

            return Result<Reservation>.Ok(reservation);
        }
    }
}
