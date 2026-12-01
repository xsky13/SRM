using Microsoft.EntityFrameworkCore;
using SRM.Api.Data;
using SRM.Api.Models.Enums;
using SRM.Api.Services.Interfaces;
using SRM.Api.Utils;

namespace SRM.Api.Services
{
    public class PriceCalculationService(AppDbContext _db) : IPriceCalculationService
    {
        public async Task<Result<decimal>> GetFullPrice(Guid apartmentId, DateOnly checkInDate, DateOnly checkOutDate)
        {
            decimal apartmentCost = await _db.Apartments
                .Where(a => a.Id == apartmentId)
                .Select(a => a.Price)
                .FirstOrDefaultAsync();

            if (apartmentCost == 0) // no se encontro el departamento
                return Result<decimal>.Fail("El departamento no existe.");

            var diff = checkOutDate.DayNumber - checkInDate.DayNumber;
            var nights = Math.Max(diff, 1);
            var fullCost = nights * apartmentCost;

            return Result<decimal>.Ok(fullCost);
        }

        public async Task<Result<decimal>> GetSignPrice(Guid apartmentId, DateOnly checkInDate, DateOnly checkOutDate)
        {
            decimal apartmentCost = await _db.Apartments
                .Where(a => a.Id == apartmentId)
                .Select(a => a.Price)
                .FirstOrDefaultAsync();

            if (apartmentCost == 0) // no se encontro el departamento
                return Result<decimal>.Fail("El departamento no existe.");

            var diff = checkOutDate.DayNumber - checkInDate.DayNumber;
            var nights = Math.Max(diff, 1);
            var fullCost = nights * apartmentCost * 0.1m;

            return Result<decimal>.Ok(fullCost);
        }

        public async Task<Result<decimal>> GetRestPrice(Guid reservationId)
        {
            var reservation = await _db.Reservations
                .Include(r => r.Apartment)
                .FirstOrDefaultAsync(r => r.Id == reservationId);

            if (reservation == null)
                return Result<decimal>.Fail("La reserva no existe.");

            // sacar los dias desde la reserva ya creada porque el usuario podria pasar fechas que acorten la reserva
            var diff = reservation.CheckOutDate.DayNumber - reservation.CheckInDate.DayNumber;
            var nights = Math.Max(diff, 1);
            var fullCost = nights * reservation.Apartment.Price;

            var totalPaid = await _db.Payments
                .Where(p => p.ReservationId == reservationId && p.PaymentStatus == PaymentStatus.Approved)
                .SumAsync(p => p.Amount);

            if (totalPaid >= fullCost)
                return Result<decimal>.Fail("Ya se pagó la reserva.");

            return Result<decimal>.Ok(fullCost - totalPaid);
        }

    }
}
