using MercadoPago.Resource.User;
using Microsoft.EntityFrameworkCore;
using SRM.Api.Data;
using SRM.Api.Models.Entities;
using SRM.Api.Models.Enums;
using SRM.Api.Services.Interfaces;
using SRM.Api.Utils;
using System.Text.RegularExpressions;

namespace SRM.Api.Services
{
    public class AuthService(AppDbContext _db, ITokenService _tokenService, IUserService _userService) : IAuthService
    {
        public async Task<Result<string>> LoginUser(string email, string pwd)
        {
            // find user with email
            var userWithEmail = await _db.AppUsers.FirstOrDefaultAsync(user => user.Email == email && user.Usertype != UserType.Guest);

            if (userWithEmail == null)
                return Result<string>.Fail("El usuario con ese email no existe.");

            if (userWithEmail.Usertype == UserType.Guest)
                return Result<string>.Fail("El usuario con ese email no existe.");

            // compare hash
            if (!BCrypt.Net.BCrypt.Verify(pwd, userWithEmail.PwdHash))
                return Result<string>.Fail("Contrasena incorrecta.");

            // return token
            var token = _tokenService.CreateToken(userWithEmail.Id, userWithEmail.Email, userWithEmail.Usertype);
            return Result<string>.Ok(token.Value!);
        }

        public async Task<Result<string>> RegisterUser(string firstName, string lastName, string telefono, string email, string pwd)
        {
            var passwordValidation = _userService.ValidatePassword(pwd);
            if (!passwordValidation.Success) return Result<string>.Fail(passwordValidation!.Error);

            var newUser = new AppUser
            {
                Name = firstName,
                LastName = lastName,
                Email = email,
                Telefono = telefono,
                PwdHash = BCrypt.Net.BCrypt.HashPassword(pwd),
                Usertype = UserType.User
            };

            var validateUserResult = await _userService.ValidateUser(newUser);
            if (!validateUserResult.Success) return Result<string>.Fail(validateUserResult!.Error);

            _db.AppUsers.Add(newUser);
            await _db.SaveChangesAsync();

            var token = _tokenService.CreateToken(newUser.Id, newUser.Email, newUser.Usertype);
            return Result<string>.Ok(token.Value!);
        }
    }
}
