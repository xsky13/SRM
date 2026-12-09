using SRM.Api.Models.Interfaces;

namespace SRM.Api.Models.Entities
{
    public class VerificationCode : IAuditable
    {
        public Guid Id { get; set; }
        public byte[] CodeHash { get; set; } = [];
        public int Attempts { get; set; }
        public string Email { get; set; } = "";
        public DateTime DateCreated { get; set; }
        public DateTime ExpiryTime { get; set; }
        public DateTime? TimeVerified { get; set; }
    }
}
