using MercadoPago.Resource.User;
using System.ComponentModel.DataAnnotations;

namespace SRM.Api.Utils
{
    public static class GlobalValidations
    {
        public static Result<string> EmailValidation(string? email)
        {
            email = email?.Trim().ToLowerInvariant();
            if (string.IsNullOrWhiteSpace(email))
                return Result<string>.Fail("El email es obligatorio.");

            if (!new EmailAddressAttribute().IsValid(email) || email.Split('@').Last().Split('.').Length < 2)
                return Result<string>.Fail("El email es invalido.");

            return Result<string>.Ok(email);
        }
    }
}
