using Microsoft.EntityFrameworkCore;
using PhoneNumbers;
using SRM.Api.Data;
using SRM.Api.Models.Dto.User;
using SRM.Api.Models.Entities;
using SRM.Api.Models.Enums;
using SRM.Api.Models.Pagination;
using SRM.Api.Services.Interfaces;
using SRM.Api.Utils;
using SRM.Api.Utils.Extensions;
using System.ComponentModel.DataAnnotations;
using System.Text;
using System.Text.RegularExpressions;

namespace SRM.Api.Services
{
    public class UserService(AppDbContext _db, IVerificationCodeService _verificationCodeService) : IUserService
    {
        private static readonly PhoneNumberUtil PhoneUtil = PhoneNumberUtil.GetInstance();
        private static readonly Regex NameRegex = new(
            @"^\p{L}[\p{L}\p{M}]*(?:[ '\u2019-]\p{L}[\p{L}\p{M}]*)*\z",
            RegexOptions.CultureInvariant,
            TimeSpan.FromMilliseconds(100));

        public AppUser CreateUser(string firstName, string lastName, string telefono, string email, string pwd, UserType userType)
        {

            var newUser = new AppUser
            {
                Id = Guid.NewGuid(),
                Name = firstName,
                LastName = lastName,
                Email = email,
                Telefono = telefono,
                PwdHash = BCrypt.Net.BCrypt.HashPassword(pwd),
                Usertype = userType
            };

            _db.AppUsers.Add(newUser);
            return newUser;
        }

        public AppUser CreateUser(string email)
        {
            var newUser = new AppUser
            {
                Id = Guid.NewGuid(),
                Name = "",
                LastName = "",
                Email = email,
                Telefono = "",
                Usertype = UserType.Guest
            };
            _db.AppUsers.Add(newUser);
            return newUser;
        }

        public string? NormalizePhone(string? phone)
        {
            if (string.IsNullOrWhiteSpace(phone))
                return null;

            try
            {
                bool hasCountryCode = phone.TrimStart().StartsWith('+');

                var number = PhoneUtil.Parse(phone, "AR");
                if (!PhoneUtil.IsValidNumber(number))
                    return null;

                return hasCountryCode
                    ? PhoneUtil.Format(number, PhoneNumberFormat.E164)
                    : PhoneUtil.GetNationalSignificantNumber(number);
            }
            catch (NumberParseException)
            {
                return null;
            }
        }

        private static string NormalizeName(string s) =>
            Regex.Replace(s.Trim(), @"\s+", " ").Normalize(NormalizationForm.FormC);

        private static Result<bool>? ValidateName(string? raw, string label)
        {
            if (string.IsNullOrWhiteSpace(raw)) return Result<bool>.Fail($"{label} es obligatorio.");
            var name = NormalizeName(raw);
            if (name.Length > 100) return Result<bool>.Fail($"{label} es demasiado largo.");
            if (!NameRegex.IsMatch(name)) return Result<bool>.Fail($"{label} contiene caracteres invalidos.");
            return null;
        }

        public Result<bool> ValidatePassword(string? password)
        {
            // no Trim(): unlike names or emails, a password is never modified before validation
            if (string.IsNullOrEmpty(password))
                return Result<bool>.Fail("La contraseña es obligatoria.");

            var errors = new List<string>();

            if (password.Length < 8) errors.Add("Debe tener al menos 8 caracteres.");
            if (password.Length > 20) errors.Add("No puede tener mas de 20 caracteres.");
            if (password.Any(char.IsWhiteSpace)) errors.Add("No puede contener espacios.");
            if (!password.Any(char.IsUpper)) errors.Add("Debe tener al menos una mayuscula.");
            if (!password.Any(char.IsLower)) errors.Add("Debe tener al menos una minuscula.");
            if (!password.Any(char.IsDigit)) errors.Add("Debe tener al menos un numero.");
            if (!password.Any(c => !char.IsLetterOrDigit(c) && !char.IsWhiteSpace(c)))
                errors.Add("Debe tener al menos un caracter especial.");

            return errors.Count == 0
                ? Result<bool>.Ok(true)
                : Result<bool>.Fail("La contraseña no es valida. " + string.Join(" ", errors));
        }

        public async Task<Result<bool>> ValidateUser(AppUser user, Guid? excludeUserId = null, bool validateEmailUnique = true)
        {
            if (user is null)
                return Result<bool>.Fail("Usuario invalido.");

            var nameValidation = ValidateName(user.Name, "El nombre");
            if (nameValidation != null)
                return nameValidation;

            var lastNameValidation = ValidateName(user.LastName, "El apellido");
            if (lastNameValidation != null)
                return lastNameValidation;

            user.Name = NormalizeName(user.Name!);
            user.LastName = NormalizeName(user.LastName!);

            user.Email = user.Email?.Trim().ToLowerInvariant();
            //user.Telefono = user.Telefono?.Trim();

            var phone = NormalizePhone(user.Telefono);
            if (phone == null) return Result<bool>.Fail("Telefono invalido.");
            user.Telefono = phone;

            if (string.IsNullOrWhiteSpace(user.Email))
                return Result<bool>.Fail("El email es obligatorio.");

            if (!new EmailAddressAttribute().IsValid(user.Email) || user.Email.Split('@').Last().Split('.').Length < 2)
                return Result<bool>.Fail("El email es invalido.");

            //if (await _db.AppUsers.AnyAsync(u => u.Email == user.Email))
            //    return Result<bool>.Fail("Ya existe un usuario con ese email.");

            if (validateEmailUnique && await _db.AppUsers.AnyAsync(u =>
                u.Email == user.Email &&
                u.Id != excludeUserId))
            {
                return Result<bool>.Fail("Ya existe un usuario con ese email.");
            }
            return Result<bool>.Ok(true);
        }

        public async Task<bool> UserExists(Guid userId)
        {
            return await _db.AppUsers.AnyAsync(u => u.Id == userId);
        }

        public async Task DeleteUser(Guid userId)
        {
            var user = await _db.AppUsers.FindAsync(userId);
            if (user == null) return;
            _db.AppUsers.Remove(user);
            await _db.SaveChangesAsync();
        }


        public async Task<Result<UserListingDto>> GetUser(Guid userId)
        {
            var user = await _db.AppUsers.FindAsync(userId);
            if (user == null) return Result<UserListingDto>.Fail("No existe el usuario");

            return Result<UserListingDto>.Ok(user.ToListingDto());
        }

        public async Task<Result<PagedResponse<UserSearchDto>>> SearchUsersAsync(string? query, UserQueryParams filter)
        {
            if (filter.PageNumber < 1 || filter.PageNumber > 100_000)
                return Result<PagedResponse<UserSearchDto>>.Fail("La pagina debe ser mayor que 0.");

            if (filter.PageSize < 1 || filter.PageSize > 50)
                return Result<PagedResponse<UserSearchDto>>.Fail($"El tamaño de pagina debe estar entre 1 y {50}.");

            IQueryable<AppUser> usersQuery = _db.AppUsers
                .AsNoTracking();

            if (filter.FilterGuests)
                usersQuery = usersQuery.Where(u => u.Usertype != UserType.Guest);

            var projectedQuery = usersQuery.Select(u => new UserSearchDto
            {
                Id = u.Id,
                Name = u.Name,
                LastName = u.LastName,
                Email = u.Email,
                Telefono = u.Telefono,
                Usertype = u.Usertype
            });

            var term = query?.Trim();
            if (!string.IsNullOrEmpty(term))
            {
                if (term.Length > 100)
                    return Result<PagedResponse<UserSearchDto>>.Fail("La busqueda es demasiado larga.");

                var pattern = $"%{Escape.EscapeLike(term)}%";
                projectedQuery = projectedQuery.Where(u =>
                    EF.Functions.ILike(u.Name, pattern) ||
                    EF.Functions.ILike(u.LastName, pattern) ||
                    EF.Functions.ILike(u.Email, pattern));
            }

            var response = await projectedQuery
                .OrderBy(u => u.LastName).ThenBy(u => u.Name).ThenBy(u => u.Id)
                .ToPagedResponseAsync(filter.PageNumber, filter.PageSize);

            return Result<PagedResponse<UserSearchDto>>.Ok(response);
        }

        public async Task<Result<bool>> SendCodeForEmailUpdate(Guid userId, string newEmail)
        {
            var emailValidationResult = GlobalValidations.EmailValidation(newEmail);
            if (!emailValidationResult.Success) return Result<bool>.Fail(emailValidationResult.Error!);
            var email = emailValidationResult.Value!;

            var userWithEmailExists = await _db.AppUsers.AnyAsync(u => u.Email == email && u.Id != userId);
            if (userWithEmailExists) return Result<bool>.Fail("Ya existe un usuario con ese email.");

            await _verificationCodeService.SendEmailResetCode(email);
            return Result<bool>.Ok(true);
        }

        public async Task<Result<bool>> UpdateEmail(Guid userId, string newEmail, string code)
        {
            var emailValidationResult = GlobalValidations.EmailValidation(newEmail);
            if (!emailValidationResult.Success) return Result<bool>.Fail(emailValidationResult.Error!);
            var email = emailValidationResult.Value!;

            var userWithEmailExists = await _db.AppUsers.AnyAsync(u => u.Email == email && u.Id != userId);
            if (userWithEmailExists) return Result<bool>.Fail("Ya existe un usuario con ese email.");

            var verificationResult = await _verificationCodeService.VerifyCode(email, code);
            if (!verificationResult.Success) return Result<bool>.Fail(verificationResult.Error!);

            // update
            var updatedCount = await _db.AppUsers
                .Where(u => u.Id == userId)
                .ExecuteUpdateAsync(setters => setters.SetProperty(u => u.Email, email));
            if (updatedCount == 0)
                return Result<bool>.Fail("Usuario no econtrado.");

            return Result<bool>.Ok(true);
        }

        public async Task<Result<UserListingDto>> UpdateUser(Guid userId, UpdateUserRequestDto request)
        {
            var user = await _db.AppUsers.FindAsync(userId);

            if (user == null)
                return Result<UserListingDto>.Fail("El usuario no existe.");

            user.Name = request.FirstName;
            user.LastName = request.LastName;
            user.Email = request.Email;
            user.Telefono = request.Telefono;

            var validation = await ValidateUser(user, user.Id);

            if (!validation.Success)
                return Result<UserListingDto>.Fail(validation.Error!);

            await _db.SaveChangesAsync();

            return Result<UserListingDto>.Ok(user.ToListingDto());
        }


        public async Task<Result<UserListingDto>> UpdateUserExcludingEmail(Guid userId, UserUpdateOwnAccountRequestDto request)
        {
            var user = await _db.AppUsers.FindAsync(userId);

            if (user == null)
                return Result<UserListingDto>.Fail("El usuario no existe.");

            user.Name = request.FirstName;
            user.LastName = request.LastName;
            user.Telefono = request.Telefono;

            var validation = await ValidateUser(user, user.Id);

            if (!validation.Success)
                return Result<UserListingDto>.Fail(validation.Error!);

            await _db.SaveChangesAsync();

            return Result<UserListingDto>.Ok(user.ToListingDto());
        }

        public async Task<PagedResponse<UserListingDto>> ListUsers(UserQueryParams filter)
        {
            IQueryable<AppUser> query = _db.AppUsers
                .AsNoTracking()
                .OrderBy(u => u.Id);

            if (filter.FilterGuests)
                query = query.Where(u => u.Usertype != UserType.Guest);


            var projectedQuery = query.Select(u => u.ToListingDto());

            var response = await projectedQuery.ToPagedResponseAsync(filter.PageNumber, filter.PageSize);

            return response;
        }

        public async Task<Result<UserListingDto>> GetUserById(Guid userId)
        {
            var user = await _db.AppUsers
                .Where(u => u.Id == userId)
                .Select(u => u.ToListingDto())
                .FirstOrDefaultAsync();

            if (user == null) return Result<UserListingDto>.Fail("El usuario no existe", 404);

            return Result<UserListingDto>.Ok(user);
        }

        public async Task<Result<bool>> UserCanDeleteAccount(Guid userId)
        {
            var today = ArgentinaDate.Today();
            if (!await UserExists(userId)) return Result<bool>.Fail("El usuario no existe.");

            var userReservations = await _db.Reservations
                .Where(r => r.CheckOutDate >= today && r.State != ReservationState.Cancelled && r.AppUserId == userId)
                .AnyAsync();

            if (userReservations) return Result<bool>.Fail("No puede eliminar su cuenta con reservas pendientes. Si realmente quiere continuar, debe cancelar todas las que tiene programadas a futuro.");

            return Result<bool>.Ok(true);

        }

        public async Task<Result<bool>> UpdatePassword(string newPwd, string oldPwd, Guid userId)
        {
            var user = await _db.AppUsers.FindAsync(userId);
            if (user == null) return Result<bool>.Fail("El usuario no existe");

            var passwordValidation = ValidatePassword(newPwd);
            if (!passwordValidation.Success)
                return Result<bool>.Fail(passwordValidation.Error!);

            if (string.IsNullOrEmpty(oldPwd) || string.IsNullOrEmpty(user.PwdHash) || !BCrypt.Net.BCrypt.Verify(oldPwd, user.PwdHash))
                return Result<bool>.Fail("Contrasena anterior incorrecta.");

            user.PwdHash = BCrypt.Net.BCrypt.HashPassword(newPwd);
            await _db.SaveChangesAsync();
            return Result<bool>.Ok(true);
        }

        public async Task<Result<bool>> UpdatePasswordAdmin(string newPwd, Guid userId)
        {
            var user = await _db.AppUsers.FindAsync(userId);
            if (user == null) return Result<bool>.Fail("El usuario no existe");

            var passwordValidation = ValidatePassword(newPwd);
            if (!passwordValidation.Success)
                return Result<bool>.Fail(passwordValidation.Error!);

            user.PwdHash = BCrypt.Net.BCrypt.HashPassword(newPwd);
            await _db.SaveChangesAsync();
            return Result<bool>.Ok(true);
        }

        public async Task<bool> UserWithEmailHasReservations(string email, UserType? type = UserType.Guest)
        {
            email = email.Trim().ToLowerInvariant();
            var user = await _db.AppUsers.FirstOrDefaultAsync(u => u.Email == email && u.Usertype == type);
            var userId = user == null ? Guid.Empty : user.Id;

            var reservationsExist = await _db.Reservations.AnyAsync(r => r.AppUserId == userId);
            return reservationsExist;
        }
    }
}