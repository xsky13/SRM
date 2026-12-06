namespace SRM.Api.Models.Entities
{
    public class VerificationCode
    {
        public Guid Id { get; set; }
        public int Code { get; set; }
        public string Email { get; set; } = "";
        public DateTime DateCreated { get; set; }
        public DateTime ExpiryTime { get; set; }
        public DateTime? TimeVerified { get; set; }
    }
}
