using FluentAssertions;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using SRM.Api.Data;
using SRM.Api.Models.Dto.Apartment;
using SRM.Api.Models.Dto.User;
using SRM.Api.Models.Entities;
using SRM.Api.Models.Enums;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;

namespace SRM.IntegrationTests;

public class ApartmentIntegrationTests : IClassFixture<CustomWebApplicationFactory>
{
    private readonly CustomWebApplicationFactory _factory;

    public ApartmentIntegrationTests(CustomWebApplicationFactory factory)
    {
        _factory = factory;
    }

    public static IFormFile CreateMockImageFile()
    {
        // Minimal valid 1x1 pixel transparent GIF byte array
        byte[] gifBytes = {
        0x47, 0x49, 0x46, 0x38, 0x39, 0x61, 0x01, 0x00, 0x01, 0x00,
        0x80, 0x00, 0x00, 0x00, 0x00, 0x00, 0xff, 0xff, 0xff, 0x21,
        0xf9, 0x04, 0x01, 0x00, 0x00, 0x00, 0x00, 0x2c, 0x00, 0x00,
        0x00, 0x00, 0x01, 0x00, 0x01, 0x00, 0x00, 0x02, 0x02, 0x44,
        0x01, 0x00, 0x3b
    };

        var stream = new MemoryStream(gifBytes);
        return new FormFile(stream, 0, stream.Length, "image", "test.gif")
        {
            Headers = new HeaderDictionary(),
            ContentType = "image/gif"
        };
    }


    private static CreateApartmentDto BuildApartmentPayload()
    {
        var suffix = Guid.NewGuid().ToString("N")[..8];
        return new CreateApartmentDto
        {
            Name = $"Depto {suffix}",
            Description = $"Descripcion valida para el departamento {suffix}. Debe tener al menos 10 caracteres para pasar la validacion del backend.",
            Price = 2500m,
            Location = $"Calle {suffix} 123",
            Images = [CreateMockImageFile()],
            Latitude = -34.6037,
            Longitude = -58.3816
        };
    }

    private static MultipartFormDataContent BuildApartmentMultipartPayload()
    {
        var suffix = Guid.NewGuid().ToString("N")[..8];
        var content = new MultipartFormDataContent();

        content.Add(new StringContent($"Depto {suffix}"), "Name");
        content.Add(new StringContent($"Descripcion valida para el departamento {suffix}. Debe tener al menos 10 caracteres para pasar la validacion del backend."), "Description");
        content.Add(new StringContent("2500"), "Price");
        content.Add(new StringContent($"Calle {suffix} 123"), "Location");
        content.Add(new StringContent("-34.6037"), "Latitude");
        content.Add(new StringContent("-58.3816"), "Longitude");

        // Valid mock JPEG byte array
        byte[] jpegBytes = { 0xFF, 0xD8, 0xFF, 0xE0, 0x00, 0x10, 0x4A, 0x46, 0x49, 0x46, 0x00 };
        var fileContent = new ByteArrayContent(jpegBytes);
        fileContent.Headers.ContentType = new MediaTypeHeaderValue("image/jpeg");
        content.Add(fileContent, "Images", "test.jpg");

        return content;
    }

    private async Task<Guid> CreateApartmentAsync(HttpClient client)
    {
        using var payload = BuildApartmentMultipartPayload();
        var response = await client.PostAsync("/api/Apartment", payload);
        var responseBody = await response.Content.ReadAsStringAsync();

        response.StatusCode.Should().BeOneOf(new[] { HttpStatusCode.OK, HttpStatusCode.Created }, "Error body: {0}", responseBody);

        var apartment = await response.Content.ReadFromJsonAsync<Apartment>();
        apartment.Should().NotBeNull();
        apartment!.Id.Should().NotBe(Guid.Empty);

        return apartment.Id;
    }

    private async Task<HttpClient> CreateAdminClientAsync()
    {
        var client = _factory.CreateClient(new WebApplicationFactoryClientOptions
        {
            AllowAutoRedirect = false,
            BaseAddress = new Uri("https://localhost")
        });

        var email = $"admin{Guid.NewGuid():N}@example.com";
        var password = "Password123!";

        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();

            db.AppUsers.Add(new AppUser
            {
                Id = Guid.NewGuid(),
                Name = "Admin",
                LastName = "User",
                Email = email,
                Telefono = "1123456789",
                PwdHash = BCrypt.Net.BCrypt.HashPassword(password),
                Usertype = UserType.Admin
            });

            await db.SaveChangesAsync();
        }

        var loginResponse = await client.PostAsJsonAsync("/api/User/login", new LoginUserRequestDto
        {
            Email = email,
            Pwd = password
        });

        var loginBody = await loginResponse.Content.ReadAsStringAsync();
        loginResponse.StatusCode.Should().Be(HttpStatusCode.OK, "Error body: {0}", loginBody);
        loginResponse.Headers.TryGetValues("Set-Cookie", out var cookies).Should().BeTrue();
        cookies.Should().Contain(cookie => cookie.Contains("X-Access-Token="));

        return client;
    }

    //private async Task<Guid> CreateApartmentAsync(HttpClient client)
    //{
    //    var payload = BuildApartmentPayload();
    //    var response = await client.PostAsJsonAsync("/api/Apartment", payload);
    //    var responseBody = await response.Content.ReadAsStringAsync();

    //    response.StatusCode.Should().BeOneOf(new[] { HttpStatusCode.OK, HttpStatusCode.Created }, "Error body: {0}", responseBody);

    //    var apartment = await response.Content.ReadFromJsonAsync<Apartment>();
    //    apartment.Should().NotBeNull();
    //    apartment!.Id.Should().NotBe(Guid.Empty);

    //    return apartment.Id;
    //}

    [Fact]
    public async Task CreateApartment_AsAdmin_ReturnsSuccess()
    {
        using var client = await CreateAdminClientAsync();
        using var payload = BuildApartmentMultipartPayload();
        var response = await client.PostAsync("/api/Apartment", payload);
        var responseBody = await response.Content.ReadAsStringAsync();

        response.StatusCode.Should().BeOneOf(new[] { HttpStatusCode.OK, HttpStatusCode.Created }, "Error body: {0}", responseBody);
    }

    [Fact]
    public async Task CreateApartment_WithoutAuth_ReturnsUnauthorized()
    {
        using var client = _factory.CreateClient(new WebApplicationFactoryClientOptions
        {
            AllowAutoRedirect = false,
            BaseAddress = new Uri("https://localhost")
        });

        using var payload = BuildApartmentMultipartPayload();
        var response = await client.PostAsync("/api/Apartment", payload);
        var responseBody = await response.Content.ReadAsStringAsync();

        response.StatusCode.Should().Be(HttpStatusCode.Unauthorized, "Error body: {0}", responseBody);
    }

    [Fact]
    public async Task SoftDeleteApartment_RemovesFromListing()
    {
        using var client = await CreateAdminClientAsync();
        var apartmentId = await CreateApartmentAsync(client);

        var deleteResponse = await client.DeleteAsync($"/api/Apartment/{apartmentId}");
        var deleteBody = await deleteResponse.Content.ReadAsStringAsync();
        deleteResponse.StatusCode.Should().Be(HttpStatusCode.OK, "Error body: {0}", deleteBody);

        var listingResponse = await client.GetAsync("/api/Apartment");
        var listingBody = await listingResponse.Content.ReadAsStringAsync();
        listingResponse.StatusCode.Should().Be(HttpStatusCode.OK, "Error body: {0}", listingBody);

        var apartments = await listingResponse.Content.ReadFromJsonAsync<List<ApartmentListingDto>>();
        apartments.Should().NotBeNull();
        apartments!.Should().NotContain(a => a.Id == apartmentId);
    }

    [Fact]
    public async Task DisableApartment_AsAdmin_MarksApartmentDisabled()
    {
        using var client = await CreateAdminClientAsync();
        var apartmentId = await CreateApartmentAsync(client);

        var disableResponse = await client.PostAsync($"/api/Apartment/{apartmentId}/disable", content: null);
        var disableBody = await disableResponse.Content.ReadAsStringAsync();
        disableResponse.StatusCode.Should().Be(HttpStatusCode.OK, "Error body: {0}", disableBody);

        var detailsResponse = await client.GetAsync($"/api/Apartment/{apartmentId}");
        var detailsBody = await detailsResponse.Content.ReadAsStringAsync();
        detailsResponse.StatusCode.Should().Be(HttpStatusCode.OK, "Error body: {0}", detailsBody);

        var apartment = await detailsResponse.Content.ReadFromJsonAsync<ApartmentDetailsDto>();
        apartment.Should().NotBeNull();
        apartment!.IsDisabled.Should().BeTrue();
    }

    [Fact]
    public async Task UploadImage_WithValidFile_ReturnsSuccess()
    {
        using var client = await CreateAdminClientAsync();
        var apartmentId = await CreateApartmentAsync(client);

        var bytes = new byte[] { 0xFF, 0xD8, 0xFF, 0xE0, 0x00, 0x10, 0x4A, 0x46, 0x49, 0x46, 0x00 };
        using var content = new MultipartFormDataContent();
        using var fileContent = new ByteArrayContent(bytes);
        fileContent.Headers.ContentType = new MediaTypeHeaderValue("image/jpeg");
        content.Add(fileContent, "Images", "photo.jpg");

        var response = await client.PostAsync($"/api/Apartment/{apartmentId}/images", content);
        var responseBody = await response.Content.ReadAsStringAsync();

        response.StatusCode.Should().Be(HttpStatusCode.OK, "Error body: {0}", responseBody);
    }

    [Fact]
    public async Task UploadImage_WithInvalidExtension_ReturnsBadRequest()
    {
        using var client = await CreateAdminClientAsync();
        var apartmentId = await CreateApartmentAsync(client);

        var bytes = "este no es una imagen real"u8.ToArray();
        using var content = new MultipartFormDataContent();
        using var fileContent = new ByteArrayContent(bytes);
        fileContent.Headers.ContentType = new MediaTypeHeaderValue("text/plain");
        content.Add(fileContent, "Images", "mal.txt");

        var response = await client.PostAsync($"/api/Apartment/{apartmentId}/images", content);
        var responseBody = await response.Content.ReadAsStringAsync();

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest, "Error body: {0}", responseBody);
    }

    [Fact]
    public async Task GetImage_WithPathTraversal_ReturnsNotFound()
    {
        using var client = _factory.CreateClient(new WebApplicationFactoryClientOptions
        {
            AllowAutoRedirect = false,
            BaseAddress = new Uri("https://localhost")
        });

        var response = await client.GetAsync("/images/..%2F..%2Fappsettings.json");

        response.StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task GetApartment_WithUnknownId_ReturnsNotFound()
    {
        using var client = _factory.CreateClient(new WebApplicationFactoryClientOptions
        {
            AllowAutoRedirect = false,
            BaseAddress = new Uri("https://localhost")
        });

        var response = await client.GetAsync($"/api/Apartment/{Guid.NewGuid()}");

        response.StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task UpdateApartment_AsAdmin_ReturnsSuccess()
    {
        using var client = await CreateAdminClientAsync();
        var apartmentId = await CreateApartmentAsync(client);

        var response = await client.PutAsJsonAsync($"/api/Apartment/{apartmentId}", new UpdateApartmentDto
        {
            Name = $"Updated {Guid.NewGuid():N}",
            Description = "Updated description with enough detail.",
            Price = 2750m,
            Location = "Updated address",
            latitude = -34.6037,
            longitude = -58.3816
        });
        var body = await response.Content.ReadAsStringAsync();

        response.StatusCode.Should().Be(HttpStatusCode.OK, "Error body: {0}", body);
    }

    [Fact]
    public async Task UpdateApartment_WithoutAuth_ReturnsUnauthorized()
    {
        using var client = _factory.CreateClient(new WebApplicationFactoryClientOptions
        {
            AllowAutoRedirect = false,
            BaseAddress = new Uri("https://localhost")
        });

        var response = await client.PutAsJsonAsync($"/api/Apartment/{Guid.NewGuid()}", new UpdateApartmentDto
        {
            Name = "Unauthorized update"
        });

        response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }
}
