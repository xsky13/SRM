using FluentAssertions;
using SRM.Api.Services.Mail;

namespace SRM.UnitTests;

public class MailMessageFormatterTests
{
    [Fact]
    public void Create_EscapesDynamicValuesInHtml()
    {
        var html = MailMessageFormatter.Create(
            "Pago confirmado",
            "Tu reserva está confirmada.",
            ("Correo", "cliente&example.com"));

        html.Should().Contain("<h1").And.Contain("Pago confirmado");
        html.Should().Contain("cliente&amp;example.com");
    }

    [Fact]
    public void ToPlainText_RemovesHtmlMarkupAndKeepsEmailContent()
    {
        var html = MailMessageFormatter.Create(
            "Pago confirmado",
            "Tu reserva está confirmada.",
            ("Reserva", "123"));

        var text = MailMessageFormatter.ToPlainText(html);

        text.Should().Contain("Pago confirmado")
            .And.Contain("Tu reserva está confirmada.")
            .And.Contain("Reserva")
            .And.Contain("123")
            .And.NotContain("<h1")
            .And.NotContain("<table");
    }
}
