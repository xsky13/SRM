using Resend;

namespace SRM.Api.Services.Mail
{
    public class ResendMailSender(IConfiguration configuration, ILogger<SmtpMailSender> logger) : IMailSender
    {
        private const string FromAddress = "onboarding@resend.dev";

        public async Task SendAsync(QueuedMail mail, CancellationToken ct)
        {
            var apiKey = configuration["RESEND_API_KEY"] ?? throw new InvalidOperationException("RESEND_API_KEY no esta configurado.");
            IResend resend = ResendClient.Create(apiKey);

            try
            {
                await resend.EmailSendAsync(new EmailMessage()
                {
                    From = FromAddress,
                    To = mail.To,
                    Subject = mail.Title,
                    HtmlBody = mail.Body,
                }, ct);

                logger.LogInformation("Mail sent to {To}", mail.To);
            } catch (Exception e)
            {
                logger.LogInformation("\n\nOcurrio un error: {error}\n\n", e);
            }
        }
    }
}
