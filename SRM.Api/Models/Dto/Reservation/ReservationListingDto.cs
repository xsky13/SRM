using SRM.Api.Models.Enums;
using System;
using System.Collections.Generic;
using System.Text;

namespace SRM.Api.Models.Dto.Reservation
{
    public class ReservationListingDto
    {
        public Guid Id { get; set; }
        public DateOnly CheckInDate { get; set; }
        public DateOnly CheckOutDate { get; set; }
        public Guid ApartmentId { get; set; } //
        public string ApartmentName { get; set; }
        public bool IsApartmentDisabled { get; set; }
        public ReservationState ReservationState { get; set; }

        public bool HasConflict { get; set; }
        public Guid? ConflictId { get; set; }

        public bool? IsDeleted { get; set; }
    }
}
