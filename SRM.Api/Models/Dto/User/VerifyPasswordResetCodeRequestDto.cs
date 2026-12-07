namespace SRM.Api.Models.Dto.User
{
    public class VerifyPasswordResetCodeRequestDto
    {
        public string Email { get; set; } = string.Empty;
        public string Code { get; set; } = string.Empty;
    }
}
