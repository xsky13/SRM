using Microsoft.EntityFrameworkCore;
using Npgsql;
using Org.BouncyCastle.Crypto.Digests;
using SRM.Api.Data;
using SRM.Api.Models.Entities;
using SRM.Api.Models.Enums;
using SRM.Api.Services.Interfaces;
using SRM.Api.Utils;

namespace SRM.Api.Services
{
    public class AuthService(AppDbContext _db, ITokenService _tokenService, IUserService _userService, IVerificationCodeService _verificationCodeService) : IAuthService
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

        public async Task<Result<bool>> SendPasswordResetCode(string rawEmail)
        {
            var emailValidation = GlobalValidations.EmailValidation(rawEmail);
            if (!emailValidation.Success) return Result<bool>.Fail(emailValidation.Error!);

            var email = emailValidation.Value!;
            var userExists = await _db.AppUsers.AnyAsync(user =>
                user.Email == email && user.Usertype != UserType.Guest);
            if (!userExists) return Result<bool>.Ok(true);

            // Return the same response for unknown addresses and throttled requests.
            await _verificationCodeService.SendPasswordResetCode(email);
            return Result<bool>.Ok(true);
        }

        public async Task<Result<bool>> ValidatePasswordResetCode(string rawEmail, string code)
        {
            var emailValidation = GlobalValidations.EmailValidation(rawEmail);
            if (!emailValidation.Success) return Result<bool>.Fail("Código inválido o vencido.");

            var email = emailValidation.Value!;
            var userExists = await _db.AppUsers.AnyAsync(user =>
                user.Email == email && user.Usertype != UserType.Guest);
            if (!userExists) return Result<bool>.Fail("Código inválido o vencido.");

            var verificationResult = await _verificationCodeService.VerifyCode(email, code);
            return verificationResult.Success
                ? Result<bool>.Ok(true)
                : Result<bool>.Fail("Código inválido o vencido.");
        }

        public async Task<Result<bool>> ResetPassword(string rawEmail, string code, string newPassword)
        {
            var passwordValidation = _userService.ValidatePassword(newPassword);
            if (!passwordValidation.Success) return Result<bool>.Fail(passwordValidation.Error!);

            var emailValidation = GlobalValidations.EmailValidation(rawEmail);
            if (!emailValidation.Success) return Result<bool>.Fail("Código inválido o vencido.");
            var email = emailValidation.Value!;
            var user = await _db.AppUsers.FirstOrDefaultAsync(candidate =>
                candidate.Email == email && candidate.Usertype != UserType.Guest);
            if (user == null) return Result<bool>.Fail("Código inválido o vencido.");

            var verificationResult = await _verificationCodeService.VerifyCode(email, code);
            if (!verificationResult.Success) return Result<bool>.Fail("Código inválido o vencido.");

            await using var tx = await _db.Database.BeginTransactionAsync();
            var now = DateTime.UtcNow;
            var verifiedCode = verificationResult.Value!;
            var consumed = await _db.VerificationCodes
                .Where(verificationCode =>
                    verificationCode.Id == verifiedCode.Id &&
                    verificationCode.DateCreated == verifiedCode.DateCreated &&
                    verificationCode.TimeVerified == null &&
                    verificationCode.ExpiryTime > now &&
                    verificationCode.Attempts < 5)
                .ExecuteUpdateAsync(update => update.SetProperty(
                    verificationCode => verificationCode.TimeVerified,
                    now));
            if (consumed == 0) return Result<bool>.Fail("Código inválido o vencido.");

            user.PwdHash = BCrypt.Net.BCrypt.HashPassword(newPassword);
            await _db.SaveChangesAsync();
            await tx.CommitAsync();
            return Result<bool>.Ok(true);
        }

        public async Task<Result<string>> RegisterUser(string firstName, string lastName, string telefono, string email, string pwd, string code)
        {
            var passwordValidation = _userService.ValidatePassword(pwd);
            if (!passwordValidation.Success) return Result<string>.Fail(passwordValidation.Error!);

            // buscar usuario guest y conectar si existe
            var user = await _db.AppUsers
                .Where(u => u.Email == email && u.Usertype == UserType.Guest)
                .FirstOrDefaultAsync();

            if (user == null)
            {
                // buscar otro usuario con el correo, ya que lo ignoramos en la validacion
                var emailValidationResult = GlobalValidations.EmailValidation(email);
                if (!emailValidationResult.Success) return Result<string>.Fail(emailValidationResult.Error!);

                if (await _db.AppUsers.AnyAsync(u => u.Email == emailValidationResult.Value))
                    return Result<string>.Fail("Ya existe un usuario con ese email.");

                user = new AppUser { Email = email };
                _db.AppUsers.Add(user);
            }
            user.Name = firstName;
            user.LastName = lastName;
            user.Telefono = telefono;
            user.PwdHash = BCrypt.Net.BCrypt.HashPassword(pwd);
            user.Usertype = UserType.User;


            /*
             PELIGROSO: ignoramos la busqueda de otro usuario con el mismo correo. Lo hacemos porque ValidateUser busca cualquier usuario 
             con el correo ingresado. En el caso de que encontramos una cuenta guest con el mismo correo ingresado y los queremos conectar,
             este metodo nos va a dar error. Por eso ignoramos la busqueda de usuario.
             */
            var validateUserResult = await _userService.ValidateUser(user, validateEmailUnique: false); // validar datos de usuario (este metodo tambien limpia los campos)
            if (!validateUserResult.Success) return Result<string>.Fail(validateUserResult.Error!);

            // validate code
            var validationResult = await _verificationCodeService.VerifyCode(user.Email, code);
            if (!validationResult.Success) return Result<string>.Fail(validationResult.Error!);

            await using var tx = await _db.Database.BeginTransactionAsync();

            var consumed = await _db.VerificationCodes
                .Where(v => v.Id == validationResult.Value!.Id && v.TimeVerified == null)
                .ExecuteUpdateAsync(s => s.SetProperty(v => v.TimeVerified, DateTime.UtcNow));
            if (consumed == 0) return Result<string>.Fail("El codigo es incorrecto o vencio."); // otro request lo uso primero

            try { await _db.SaveChangesAsync(); }
            catch (DbUpdateException ex) when (ex.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation })
            {
                return Result<string>.Fail("Ya existe una cuenta con ese email."); // sin commit, el codigo no se consume
            }

            await tx.CommitAsync();

            var token = _tokenService.CreateToken(user.Id, user.Email, user.Usertype);
            return Result<string>.Ok(token.Value!);
        }
    }
}
