using SRM.Api.Models.Dto.Apartment;
using SRM.Api.Models.Entities;
using SRM.Api.Utils;
using SRM.Api.Models.Dto.Images; // <-- Asegurate de tener este usin
namespace SRM.Api.Services.Interfaces
{
    public interface IApartmentService
    {
        Task<Result<List<ApartmentListingDto>>> GetAll(int limit = 10);
        Task<Result<ApartmentDetailsDto>> GetById(Guid id);
        Task<Result<ApartmentDetailsDto>> CreateApartmentAsync(CreateApartmentDto dto);
        Task<Result<Apartment>> UpdateApartmentAsync(Guid id, UpdateApartmentDto dto);

        Task<Result<List<ImageDto>>> AddImagesAsync(Guid id, AddImagesDto dto, bool creatingApartment = false);
        Task<Result<bool>> RemoveImagesAsync(Guid id, RemoveImagesDto dto);
        Task<Result<Apartment>> DeleteApartmentAsync(Guid id);
        Task<Result> DisableApartment(Guid apartmentId);
    }
}