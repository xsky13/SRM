using SRM.Api.Models.Dto.Payment;
using SRM.Api.Models.Enums;
using SRM.Api.Models.Interfaces;

namespace SRM.Api.Models.Entities
{
    public class Payment : IAuditable
    {
        public Guid Id { get; set; }
        public decimal Amount { get; set; }
        public bool IsManual { get; set; }
        public bool IsSign { get; set; }
        public bool IsRefund { get; set; } = false;
        public DateTime PaymentDate { get; set; }
        public PaymentStatus PaymentStatus { get; set; }
        public string MpPaymentId { get; set; } = string.Empty;

        // para editar pagos
        public DateOnly? PendingCheckInDate { get; set; }
        public DateOnly? PendingCheckOutDate { get; set; }
        public ReservationState? PreviousReservationState { get; set; }

        public Guid ReservationId { get; set; }
        public Reservation Reservation { get; set; } = null!;

        public Guid AppUserId { get; set; }
        public AppUser AppUser { get; set; } = null!;

        //public Guid? TicketId { get; set; }
        //public Ticket? Ticket { get; set; }

        public PaymentDto ToDto()
        {
            return new PaymentDto
            {
                Id = Id,
                Amount = Amount,
                IsManual = IsManual,
                IsSign = IsSign,
                IsRefund = IsRefund,
                PaymentDate = PaymentDate,
                PaymentStatus = PaymentStatus,
                ReservationId = ReservationId,
                AppUserId = AppUserId,
                //TicketId = TicketId
            };
        }

        public PaymentWithUserEmailDto ToDtoWithUserEmail()
        {
            return new PaymentWithUserEmailDto
            {
                Id = Id,
                Amount = Amount,
                IsManual = IsManual,
                IsSign = IsSign,
                IsRefund = IsRefund,
                PaymentDate = PaymentDate,
                PaymentStatus = PaymentStatus,
                ReservationId = ReservationId,
                AppUserId = AppUserId,
                //TicketId = TicketId,
                Email = ""
            };
        }
    }
}
