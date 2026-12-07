namespace SRM.Api.Models.Dto.User
{
    public class UpdateUserPasswordRequestAdminDto
    {
        public required string NewPwd { get; set; }
    }

    public class UpdateUserPasswordRequestDto
    {
        public required string NewPwd { get; set; }
        public required string OldPwd { get; set; }
    }
}
