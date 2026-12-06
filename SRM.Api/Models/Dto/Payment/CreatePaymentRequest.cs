namespace SRM.Api.Models.Dto.Payment
{

    public class Identification
    {
        public string Type { get; set; }
        public string Number { get; set; }
    }
    public class Payer
    {
        public string Email { get; set; }
        public Identification Identification { get; set; }
    }

    public class MpPaymentObject
    {
        public decimal TransactionAmount { get; set; }
        public string Token { get; set; }
        public int Installments { get; set; }
        public string Payment_Method_Id { get; set; }
        public Payer Payer { get; set; }
        public Guid? ReservationId { get; set; } = null;
    }

    public class CreatePaymentRequest : MpPaymentObject
    {
        public DateOnly CheckInDate { get; set; }
        public DateOnly CheckOutDate { get; set; }

        public string? Code { get; set; }
    }
}
