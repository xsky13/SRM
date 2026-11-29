namespace SRM.Api.Models.Dto.Reservation
{
    public class CreateReservationRequestDto
    {
        public DateOnly CheckInDate { get; set; }
        public DateOnly CheckOutDate { get; set; }
        public Guid ApartmentId { get; set; }
    }
}
