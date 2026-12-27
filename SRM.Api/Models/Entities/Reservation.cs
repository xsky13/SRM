using SRM.Api.Models.Dto.Reservation;
using SRM.Api.Models.Enums;
using SRM.Api.Models.Interfaces;

namespace SRM.Api.Models.Entities
{
    public class Reservation : ISoftDeletable, IAuditable
    {
        public Guid Id { get; set; } //
        public DateOnly CheckInDate { get; set; }
        public DateOnly CheckOutDate { get; set; }
        public ReservationState State { get; set; }
        public bool ReminderSent { get; set; } = false;

        public DateTime CreatedAt { get; set; }
        public DateTime UpdatedAt { get; set; }

        public bool HasConflict { get; set; } = false;
        public Guid? ConflictId { get; set; }

        public bool IsDeleted { get; set; }
        public DateTime? DeletedOnUTC { get; set; }

        public Guid ApartmentId { get; set; } //
        public Apartment Apartment { get; set; } = null!;

        public Guid AppUserId { get; set; }
        public AppUser AppUser { get; set; } = null!;

        public List<Payment> Payments { get; set; } = [];

        public ReservationDetailDto ToReservationDetailDto()
        {
            return new ReservationDetailDto
            {
                ReservationId = Id,
                CheckInDate = CheckInDate,
                CheckOutDate = CheckOutDate,
                ApartmentId = ApartmentId,
                State = State,
                UpdatedAt = UpdatedAt,
                CreatedAt = CreatedAt,
                HasConflict = HasConflict,
                ConflictId = ConflictId,
                AppUserId = AppUserId,
                AppUser = AppUser?.ToListingDto(),
                Apartment = Apartment?.ToListingDto(),
                Payments = Payments?.Select(p => p.ToDto()).ToList() ?? []
            };
        }

        public ReservationListingDto ToListingDto()
        {
            return new ReservationListingDto
            {
                Id = Id,
                CheckInDate = CheckInDate,
                CheckOutDate = CheckOutDate,
                ApartmentId = ApartmentId,
                ApartmentName = Apartment?.Name ?? "",
                IsApartmentDisabled = Apartment?.IsDisabled ?? false,
                ReservationState = State,
                IsDeleted = IsDeleted,
                HasConflict = HasConflict,
                ConflictId = ConflictId,
            };
        }
    }
}
