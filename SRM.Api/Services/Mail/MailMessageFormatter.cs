using System.Net;
using System.Text.RegularExpressions;

namespace SRM.Api.Services.Mail
{
    public static class MailMessageFormatter
    {
        public static string Create(string heading, string message, params (string Label, string Value)[] details)
        {
            var detailRows = string.Join(
                Environment.NewLine,
                details.Select(detail => $$"""
                    <tr>
                        <td style="padding: 10px 12px; color: #536174; border-bottom: 1px solid #e8edf2;">{{WebUtility.HtmlEncode(detail.Label)}}</td>
                        <td style="padding: 10px 12px; color: #172b4d; font-weight: 600; border-bottom: 1px solid #e8edf2;">{{WebUtility.HtmlEncode(detail.Value)}}</td>
                    </tr>
                    """));

            var detailsTable = details.Length == 0
                ? string.Empty
                : $$"""
                    <table role="presentation" width="100%" cellpadding="0" cellspacing="0" style="margin: 24px 0; border: 1px solid #e8edf2; border-radius: 8px; border-collapse: separate;">
                        <tbody>{{detailRows}}</tbody>
                    </table>
                    """;

            return $$"""
                <!doctype html>
                <html lang="es">
                <head>
                    <meta charset="utf-8">
                    <meta name="viewport" content="width=device-width, initial-scale=1">
                    <title>{{WebUtility.HtmlEncode(heading)}}</title>
                </head>
                <body style="margin: 0; padding: 24px 12px; background-color: #f3f6fa; color: #263445; font-family: Arial, Helvetica, sans-serif; line-height: 1.6;">
                    <table role="presentation" width="100%" cellpadding="0" cellspacing="0">
                        <tbody>
                            <tr>
                                <td align="center">
                                    <table role="presentation" width="100%" cellpadding="0" cellspacing="0" style="max-width: 600px; background-color: #ffffff; border: 1px solid #e5eaf0; border-radius: 12px;">
                                        <tbody>
                                            <tr>
                                                <td style="padding: 22px 28px; background-color: #173b63; color: #ffffff; border-radius: 12px 12px 0 0; font-size: 15px; font-weight: 700; letter-spacing: 0.4px;">
                                                    Reservas Moreno
                                                </td>
                                            </tr>
                                            <tr>
                                                <td style="padding: 28px;">
                                                    <h1 style="margin: 0 0 16px; color: #173b63; font-size: 23px; line-height: 1.3;">{{WebUtility.HtmlEncode(heading)}}</h1>
                                                    <p style="margin: 0; font-size: 16px;">{{WebUtility.HtmlEncode(message)}}</p>
                                                    {{detailsTable}}
                                                    <p style="margin: 24px 0 0; color: #536174; font-size: 14px;">Gracias por elegirnos.<br>Equipo de Reservas Moreno</p>
                                                </td>
                                            </tr>
                                        </tbody>
                                    </table>
                                    <p style="margin: 16px 0 0; color: #738092; font-size: 12px;">Este correo fue enviado por Reservas Moreno.</p>
                                </td>
                            </tr>
                        </tbody>
                    </table>
                </body>
                </html>
                """;
        }

        public static string ToPlainText(string html)
        {
            var withoutHead = Regex.Replace(
                html,
                @"<head\b[^>]*>.*?</head\s*>",
                string.Empty,
                RegexOptions.IgnoreCase | RegexOptions.Singleline);
            var withLineBreaks = Regex.Replace(
                withoutHead,
                @"<br\s*/?>|</(?:p|div|h[1-6]|tr|table|li)>",
                Environment.NewLine,
                RegexOptions.IgnoreCase);
            var withoutTags = Regex.Replace(withLineBreaks, "<[^>]+>", " ");
            var decoded = WebUtility.HtmlDecode(withoutTags);
            return Regex.Replace(decoded, @"[ \t]+", " ").Trim();
        }
    }
}
