using Google.Apis.Auth.OAuth2;
using Google.Apis.Auth.OAuth2.Flows;
using Google.Apis.Auth.OAuth2.Responses;
using Google.Apis.Gmail.v1;
using Google.Apis.Gmail.v1.Data;
using Google.Apis.Services;
using Microsoft.Extensions.Options;
using MimeKit;
using SRM.Api.Config;

namespace SRM.Api.Services.Mail
{
    public sealed class GmailMailSender : IMailSender, IDisposable
    {
        private readonly GmailService _gmail;
        private readonly GmailOptions _options;
        private readonly ILogger<SmtpMailSender> _logger;

        public GmailMailSender(IOptions<GmailOptions> options, ILogger<SmtpMailSender> logger)
        {
            _options = options.Value;
            _logger = logger;

            var flow = new GoogleAuthorizationCodeFlow(new GoogleAuthorizationCodeFlow.Initializer
            {
                ClientSecrets = new ClientSecrets
                {
                    ClientId = _options.ClientId,
                    ClientSecret = _options.ClientSecret
                },
                Scopes = [GmailService.Scope.GmailSend]
            });

            var credential = new UserCredential(flow, "user", new TokenResponse
            {
                RefreshToken = _options.RefreshToken
            });

            _gmail = new GmailService(new BaseClientService.Initializer
            {
                HttpClientInitializer = credential,
                ApplicationName = "SRM"
            });
        }

        public async Task SendAsync(QueuedMail mail, CancellationToken ct)
        {
            var email = new MimeMessage();

            email.From.Add(new MailboxAddress(_options.SenderName, _options.SenderEmail));
            email.To.Add(MailboxAddress.Parse(mail.To));
            email.Subject = mail.Title;

            email.Body = new BodyBuilder
            {
                HtmlBody = mail.Body,
                TextBody = MailMessageFormatter.ToPlainText(mail.Body)
            }.ToMessageBody();

            using var stream = new MemoryStream();
            await email.WriteToAsync(stream, ct);

            var rawMessage = Convert.ToBase64String(
                stream.ToArray())
                .Replace('+', '-')
                .Replace('/', '_')
                .TrimEnd('=');

            var message = new Message
            {
                Raw = rawMessage
            };

            try
            {
                await _gmail.Users.Messages.Send(message, "me").ExecuteAsync(ct);

                _logger.LogInformation("Mail sent to {To}", mail.To);
            }
            catch (Exception e)
            {
                _logger.LogInformation("\n\nOcurrio un error: {error}\n\n", e);
            }
        }

        public void Dispose()
        {
            _gmail.Dispose();
        }
    }
}
