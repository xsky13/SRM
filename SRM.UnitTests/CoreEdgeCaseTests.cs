using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Moq;
using SRM.Api.Data;
using SRM.Api.Models.Entities;
using SRM.Api.Models.Enums;
using SRM.Api.Services;
using SRM.Api.Services.Interfaces;
using SRM.Api.Utils;

namespace SRM.UnitTests;

public class CoreEdgeCaseTests
{
    [Theory]
    [InlineData("approved", PaymentStatus.Approved)]
    [InlineData("pending", PaymentStatus.Pending)]
    [InlineData("in_process", PaymentStatus.Pending)]
    [InlineData("authorized", PaymentStatus.Pending)]
    [InlineData("rejected", PaymentStatus.Rejected)]
    [InlineData("cancelled", PaymentStatus.Cancelled)]
    [InlineData("refunded", PaymentStatus.Refunded)]
    [InlineData("charged_back", PaymentStatus.ChargedBack)]
    [InlineData("in_mediation", PaymentStatus.InMediation)]
    public void PaymentStatusMapper_MapsKnownStatuses(string status, PaymentStatus expected)
    {
        PaymentStatusMapper.MapMercadoPagoStatus(status).Should().Be(expected);
    }

    [Theory]
    [InlineData("")]
    [InlineData("unknown")]
    [InlineData(null)]
    public void PaymentStatusMapper_RejectsUnknownStatuses(string? status)
    {
        var action = () => PaymentStatusMapper.MapMercadoPagoStatus(status);

        action.Should().Throw<ArgumentOutOfRangeException>()
            .WithParameterName("mercadoPagoStatus");
    }

    [Fact]
    public void EscapeLike_EscapesSqlLikeWildcardsAndBackslash()
    {
        Escape.EscapeLike(@"a\b%_").Should().Be(@"a\\b\%\_");
    }

    [Fact]
    public void EscapeLike_LeavesPlainTextUnchanged()
    {
        Escape.EscapeLike("simple-text").Should().Be("simple-text");
    }

    [Fact]
    public void Result_OkContainsValueAndSuccessStatus()
    {
        var result = Result<string>.Ok("value");

        result.Success.Should().BeTrue();
        result.Value.Should().Be("value");
        result.Error.Should().BeNull();
        result.StatusCode.Should().Be(200);
    }

    [Theory]
    [InlineData(400)]
    [InlineData(404)]
    [InlineData(403)]
    public void Result_FailContainsErrorAndRequestedStatus(int statusCode)
    {
        var result = Result<string>.Fail("failure", statusCode);

        result.Success.Should().BeFalse();
        result.Value.Should().BeNull();
        result.Error.Should().Be("failure");
        result.StatusCode.Should().Be(statusCode);
    }

    [Fact]
    public async Task UserService_ValidateUser_NormalizesNamePhoneEmail()
    {
        using var db = CreateDbContext();
        var service = new UserService(db);
        var user = new AppUser
        {
            Id = Guid.NewGuid(),
            Name = "  María ",
            LastName = "  Díaz ",
            Email = "  Maria.Diaz@Example.COM ",
            Telefono = "+54 9 11 1234-5678",
            Usertype = UserType.User
        };

        var result = await service.ValidateUser(user);

        result.Success.Should().BeTrue();
        user.Name.Should().Be("María");
        user.LastName.Should().Be("Díaz");
        user.Email.Should().Be("maria.diaz@example.com");
        user.Telefono.Should().StartWith("+54");
    }

    [Fact]
    public async Task UserService_ValidateUser_RejectsDuplicateEmail()
    {
        using var db = CreateDbContext();
        db.AppUsers.Add(new AppUser
        {
            Id = Guid.NewGuid(),
            Name = "Existing",
            LastName = "User",
            Email = "duplicate@example.com",
            Telefono = "+54 9 11 1234-5678",
            Usertype = UserType.User
        });
        await db.SaveChangesAsync();
        var service = new UserService(db);
        var duplicate = new AppUser
        {
            Id = Guid.NewGuid(),
            Name = "New",
            LastName = "User",
            Email = " DUPLICATE@EXAMPLE.COM ",
            Telefono = "+54 9 11 8765-4321",
            Usertype = UserType.User
        };

        var result = await service.ValidateUser(duplicate);

        result.Success.Should().BeFalse();
        result.Error.Should().Be("Ya existe un usuario con ese email.");
    }

    [Theory]
    [InlineData("", "Last", "test@example.com", "El nombre es obligatorio.")]
    [InlineData("Name", "", "test@example.com", "El apellido es obligatorio.")]
    [InlineData("Name", "Last", "not-an-email", "El email es invalido.")]
    [InlineData("Name", "Last", "test@example.com", "Telefono invalido.")]
    public async Task UserService_ValidateUser_RejectsInvalidFields(
        string name,
        string lastName,
        string email,
        string expectedError)
    {
        using var db = CreateDbContext();
        var service = new UserService(db);
        var phone = expectedError == "Telefono invalido." ? "123" : "+54 9 11 1234-5678";
        var user = new AppUser
        {
            Id = Guid.NewGuid(),
            Name = name,
            LastName = lastName,
            Email = email,
            Telefono = phone,
            Usertype = UserType.User
        };

        var result = await service.ValidateUser(user);

        result.Success.Should().BeFalse();
        result.Error.Should().Be(expectedError);
    }

    [Fact]
    public async Task AuthService_Login_RejectsUnknownUser()
    {
        using var db = CreateDbContext();
        var tokenService = new Mock<ITokenService>();
        var userService = new Mock<IUserService>();
        var service = new AuthService(db, tokenService.Object, userService.Object);

        var result = await service.LoginUser("missing@example.com", "Password123!");

        result.Success.Should().BeFalse();
        result.Error.Should().Be("El usuario con ese email no existe.");
    }

    [Fact]
    public async Task AuthService_Login_RejectsWrongPassword()
    {
        using var db = CreateDbContext();
        db.AppUsers.Add(new AppUser
        {
            Id = Guid.NewGuid(),
            Name = "Test",
            LastName = "User",
            Email = "test@example.com",
            Telefono = "+54 9 11 1234-5678",
            PwdHash = BCrypt.Net.BCrypt.HashPassword("CorrectPassword!"),
            Usertype = UserType.User
        });
        await db.SaveChangesAsync();
        var tokenService = new Mock<ITokenService>();
        var userService = new Mock<IUserService>();
        var service = new AuthService(db, tokenService.Object, userService.Object);

        var result = await service.LoginUser("test@example.com", "WrongPassword!");

        result.Success.Should().BeFalse();
        result.Error.Should().Be("Contrasena incorrecta.");
    }

    private static AppDbContext CreateDbContext()
    {
        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .Options;
        return new AppDbContext(options);
    }
}
