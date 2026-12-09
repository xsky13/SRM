namespace SRM.Api.Models.Entities
{
    public class AuditLog
    {
        public Guid Id { get; set; }
        public DateTime OccurredAt { get; set; }
        public Guid? UserId { get; set; }      // null = sistema, webhook o invitado
        public string? UserEmail { get; set; } // copia del momento: el historial sobrevive si el usuario se borra
        public string Action { get; set; } = ""; // Created | Updated | Deleted
        public string EntityType { get; set; } = "";
        public string EntityId { get; set; } = "";
        public string? Changes { get; set; }   // JSON: { "State": { "old": 2, "new": 5 } }
        public string? Origin { get; set; }    // ruta del request, p. ej. /api/payment/webhook
    }
}
