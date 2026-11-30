using SRM.Api.Models.Dto.Apartment;
using SRM.Api.Models.Dto.Payment;
using SRM.Api.Models.Dto.User;
using SRM.Api.Models.Enums;

namespace SRM.Api.Models.Dto.Reservation
{
    public class ReservationDetailDto
    {
        public Guid ReservationId { get; set; }
        public DateOnly CheckInDate { get; set; }
        public DateOnly CheckOutDate { get; set; }
        public Guid ApartmentId { get; set; }
        public ReservationState State { get; set; }
        public DateTime UpdatedAt { get; set; }
        public DateTime CreatedAt { get; set; }
        public bool HasConflict { get; set; }
        public Guid? ConflictId { get; set; }
        public Guid AppUserId { get; set; }
        public UserListingDto? AppUser { get; set; }
        public List<PaymentDto> Payments { get; set; }
        public ApartmentListingDto? Apartment { get; set; }
        public decimal FullCost { get; set; }
    }
}
