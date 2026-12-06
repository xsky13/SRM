namespace SRM.Api.Models.Dto.Code
{
    public class SendCodeRequest
    {
        public string Email { get; set; }
        public bool CheckEmailFirst { get; set; } = false;
    }
}
