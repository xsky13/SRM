namespace SRM.Api.Models.Dto.User
{
    public class ResetPasswordRequestDto
    {
        public string Email { get; set; } = string.Empty;
        public string Code { get; set; } = string.Empty;
        public string NewPwd { get; set; } = string.Empty;
    }
}
