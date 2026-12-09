using Microsoft.EntityFrameworkCore;
using Npgsql;
using SRM.Api.Data;
using SRM.Api.Models.Entities;
using SRM.Api.Models.Enums;
using SRM.Api.Services.Interfaces;
using SRM.Api.Services.Mail;
using SRM.Api.Utils;
using System.Security.Cryptography;
using System.Text;

namespace SRM.Api.Services
{
    public class VerificationCodeService(AppDbContext _db, IMailService _mailService) : IVerificationCodeService
    {
        private static byte[] HashCode(string email, string code) => SHA256.HashData(Encoding.UTF8.GetBytes($"{email}:{code}"));

        public Task<Result<VerificationCode>> SendCode(string rawEmail, bool checkEmailFirst = false) =>
            SendCode(rawEmail, checkEmailFirst, false, false);

        public Task<Result<VerificationCode>> SendEmailResetCode(string rawEmail) =>
            SendCode(rawEmail, false, false, true);

        public Task<Result<VerificationCode>> SendPasswordResetCode(string rawEmail) =>
            SendCode(rawEmail, false, true, false);

        private async Task<Result<VerificationCode>> SendCode(string rawEmail, bool checkEmailFirst, bool isPasswordReset, bool isEmailChange)
        {
            var emailVerificationResult = GlobalValidations.EmailValidation(rawEmail);
            if (!emailVerificationResult.Success) return Result<VerificationCode>.Fail(emailVerificationResult.Error!);
            var email = emailVerificationResult.Value!;

            // verification done only when registering users
            if (checkEmailFirst && await _db.AppUsers.AnyAsync(u => u.Email == email && u.Usertype != UserType.Guest))
                return Result<VerificationCode>.Fail("Ya existe una cuenta con ese email.");

            var now = DateTime.UtcNow;
            var verificationCode = await _db.VerificationCodes.FirstOrDefaultAsync(vc => vc.Email == email);
            if (verificationCode != null && (now - verificationCode.DateCreated).TotalSeconds < 60)
                return Result<VerificationCode>.Fail("Espere por lo menos un minuto para reintentar mandar el codigo.");

            var code = RandomNumberGenerator.GetInt32(0, 1_000_000).ToString("D6");
            // create code in db
            if (verificationCode == null)
            {
                verificationCode = new VerificationCode
                {
                    Id = Guid.NewGuid(),
                    Email = email,
                };
                _db.VerificationCodes.Add(verificationCode);
            }
            verificationCode.DateCreated = now;
            verificationCode.CodeHash = HashCode(email, code);
            verificationCode.ExpiryTime = now.AddMinutes(15);
            verificationCode.TimeVerified = null;
            verificationCode.Attempts = 0;

            try { await _db.SaveChangesAsync(); }
            catch (DbUpdateException ex) when (ex.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation })
            {
                // dos pedidos simultaneos para un email nuevo: el otro ya guardo su codigo
                return Result<VerificationCode>.Fail("Intente de nuevo en un momento.");
            }

            // use mail service to send
            var subject = isPasswordReset ? "Restablecé tu contraseña" : isEmailChange ? "Cambia tu correo electrónico" : "Verificá tu correo electrónico";
            var message = isPasswordReset
                ? "Ingresá este código para restablecer tu contraseña. Por seguridad, vence en 15 minutos. Si no solicitaste restablecerla, podés ignorar este mensaje."
                : isEmailChange ?
                    "Ingresá este código en la pantalla de actualización de cuenta para continuar. Por seguridad, vence en 15 minutos. Si no solicitaste un código, podés ignorar este mensaje."
                    : "Ingresá este código en la pantalla de registro para continuar. Por seguridad, vence en 15 minutos. Si no solicitaste un código, podés ignorar este mensaje.";
            await _mailService.SendMail(
                MailMessageFormatter.Create(
                    subject,
                    message,
                    ("Código de verificación", code),
                    ("Vigencia", "15 minutos")),
                subject,
                email,
                null);

            // done?
            return Result<VerificationCode>.Ok(verificationCode);
        }

        public async Task<Result<VerificationCode>> VerifyCode(string email, string? code)
        {
            var errorMessage = "Código inválido.";

            var verificationCode = await _db.VerificationCodes.FirstOrDefaultAsync(vc => vc.Email == email);
            if (verificationCode == null || verificationCode.TimeVerified != null || DateTime.UtcNow > verificationCode.ExpiryTime || verificationCode.Attempts >= 5)
                return Result<VerificationCode>.Fail(errorMessage);

            var matches = CryptographicOperations.FixedTimeEquals(verificationCode.CodeHash, HashCode(email, code ?? ""));
            if (!matches)
            {
                // atomico: dos intentos simultaneos no se pisan el contador
                await _db.VerificationCodes.Where(x => x.Id == verificationCode.Id)
                    .ExecuteUpdateAsync(s => s.SetProperty(x => x.Attempts, x => x.Attempts + 1));
                return Result<VerificationCode>.Fail(errorMessage);
            }
            return Result<VerificationCode>.Ok(verificationCode);
        }
    }
}
