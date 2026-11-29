namespace SRM.Api.Models.Dto.Reservation
{
    public class AdminCreateReservationDto
    {
        public Guid ApartmentId { get; set; }
        public DateOnly StartDate { get; set; }
        public DateOnly EndDate { get; set; }

        public bool IsRegisteredUser { get; set; }
        public Guid? UserId { get; set; }
        public GuestUserInfoDto? GuestUserInfo { get; set; }
    }
}
