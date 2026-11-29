using SRM.Api.Models.Dto.Payment;
namespace SRM.Api.Models.Dto.Reservation
{
    public class EditOwnReservationRequestNoPaymentDto
    {
        public DateOnly NewStartDate { get; set; }
        public DateOnly NewEndDate { get; set; }
    }
    public class EditOwnReservationRequestPaymentDto : MpPaymentObject
    {
        public DateOnly NewStartDate { get; set; }
        public DateOnly NewEndDate { get; set; }
    }
}
