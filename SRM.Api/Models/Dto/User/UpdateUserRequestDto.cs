namespace SRM.Api.Models.Dto.User
{
    public class UpdateUserRequestDto
    {
        public string FirstName { get; set; }
        public string LastName { get; set; }
        public string Telefono { get; set; }
        public string Email { get; set; }
    }

    public class UserUpdateOwnAccountRequestDto
    {
        public string FirstName { get; set; }
        public string LastName { get; set; }
        public string Telefono { get; set; }
    }
}
