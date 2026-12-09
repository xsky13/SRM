using SRM.Api.Models.Dto.Images;
using SRM.Api.Models.Interfaces;

namespace SRM.Api.Models.Entities
{
    public class Image : ISoftDeletable, IAuditable
    {
        public Guid Id { get; set; }
        public string Url { get; set; } = string.Empty;

        public Guid ApartmentId { get; set; }
        public Apartment Apartment { get; set; } = null!;

        public bool IsDeleted { get; set; }
        public DateTime? DeletedOnUTC { get; set; }

        public ImageDto ToDto()
        {
            return new ImageDto(
                Id,
                Url,
                ApartmentId
            );
        }
    }
}
