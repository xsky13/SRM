namespace SRM.Api.Repository.Interfaces
{
    public interface IApartmentRepository
    {
        Task<bool> ApartmentIsDisabled(Guid apartmentId);
    }
}
