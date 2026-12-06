using Microsoft.EntityFrameworkCore;
using Npgsql;
using SRM.Api.Data;
using SRM.Api.Models.Entities;
using SRM.Api.Models.Enums;
using SRM.Api.Services.Interfaces;
using SRM.Api.Utils;

namespace SRM.Api.Services
{
    public class VerificationCodeService(AppDbContext _db, IMailService _mailService) : IVerificationCodeService
    {
        public async Task<Result<VerificationCode>> SendCode(string rawEmail)
        {
            var emailVerificationResult = GlobalValidations.EmailValidation(rawEmail);
            if (!emailVerificationResult.Success) return Result<VerificationCode>.Fail(emailVerificationResult.Error!);
            var email = emailVerificationResult.Value!;

            if (await _db.AppUsers.AnyAsync(u => u.Email == email && u.Usertype != UserType.Guest))
                return Result<VerificationCode>.Fail("Ya existe una cuenta con ese email.");

            var now = DateTime.UtcNow;
            var verificationCode = await _db.VerificationCodes.FirstOrDefaultAsync(vc => vc.Email == email);
            if (verificationCode != null && (now - verificationCode.DateCreated).Seconds < 60)
                return Result<VerificationCode>.Fail("Espere por lo menos un minuto para reintentar mandar el codigo.");

            var number = Random.Shared.Next(000000, 999999);
            // create code in db
            if (verificationCode == null)
            {
                verificationCode = new VerificationCode
                {
                    Code = number,
                    Email = email,
                    DateCreated = DateTime.UtcNow,
                    ExpiryTime = DateTime.UtcNow.AddMinutes(15),
                    TimeVerified = null
                };
                _db.VerificationCodes.Add(verificationCode);
            }
            verificationCode.DateCreated = now;
            verificationCode.Code = number;
            verificationCode.ExpiryTime = now.AddMinutes(15);
            verificationCode.TimeVerified = null;

            try { await _db.SaveChangesAsync(); }
            catch (DbUpdateException ex) when (ex.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation })
            {
                // dos pedidos simultaneos para un email nuevo: el otro ya guardo su codigo
                return Result<VerificationCode>.Fail("Intente de nuevo en un momento.");
            }

            // use mail service to send
            await _mailService.SendMail($"Tu codigo de verificacion es {number}. Vence en 15 minutos. Si no lo pediste, ignora este mensaje.", "Verificacion de email", email, null);

            // done?
            return Result<VerificationCode>.Ok(verificationCode);
        }

        public async Task<Result<VerificationCode>> VerifyCode(string email, int code)
        {
            var errorMessage = "Código inválido.";

            var verificationCode = await _db.VerificationCodes.FirstOrDefaultAsync(vc => vc.Email == email && vc.Code == code);
            if (verificationCode == null || verificationCode.TimeVerified == null || DateTime.UtcNow > verificationCode.ExpiryTime)
                return Result<VerificationCode>.Fail(errorMessage);
            return Result<VerificationCode>.Ok(verificationCode);
        }
    }
}
