namespace SRM.Api.Config
{
    public class GmailOptions
    {
        public string ClientId { get; set; } = "";
        public string ClientSecret { get; set; } = "";
        public string RefreshToken { get; set; } = "";
        public string SenderEmail { get; set; } = "";
        public string SenderName { get; set; } = "Reservas Moreno";
    }
}
