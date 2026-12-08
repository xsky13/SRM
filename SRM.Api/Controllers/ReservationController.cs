using SRM.Api.Models.Dto.Payment;
using SRM.Api.Models.Dto.Reservation;
using SRM.Api.Services.Interfaces;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Authorization;
using SRM.Api.Models.Entities;
using SRM.Api.Models.Enums;
using System.Security.Claims;
using SRM.Api.Utils.Extensions;
using SRM.Api.Models.Pagination;

namespace SRM.Api.Controllers
{
    [ApiController]
    [Route("api/[controller]")]
    public class ReservationController(IReservationService _reservationService, IUserService _userService, IPaymentService _paymentService) : ControllerBase
    {
        [HttpGet("{id}")]
        public async Task<ActionResult<ReservationDetailDto>> GetByReservationId(string id) // uso string para el id, porque si uso guid y mando uno invalido va a fallar con error 400 sin mensjae especifico
        {
            var userId = User.GetUserId();
            if (userId == null) return Unauthorized();

            if (!Guid.TryParse(id, out var reservationId))
                return BadRequest(new { Error = "El ID de reserva no es válido." });

            var response = await _reservationService.GetReservationById(reservationId, userId.Value);
            return response.ToActionResult();
        }

        [HttpGet("apartment/{id}")]
        public async Task<ActionResult<List<ReservationListingDto>>> GetByApartmentId(Guid id)
        {
            var response = await _reservationService.GetAllByApartmentId(id);
            return response.ToActionResult();
        }



        [HttpGet("user/{userId}")]
        public async Task<ActionResult<PagedResponse<ReservationListingDto>>> GetByUserId(Guid userId, [FromQuery] PaginationParameters filter)
        {
            var response = await _reservationService.GetByUserId(userId, filter);
            return response.ToActionResult();
        }

        [HttpGet("user/{userId}/future")]
        public async Task<ActionResult<PagedResponse<ReservationListingDto>>> GetByUserIdFuture(Guid userId, [FromQuery] UserReservationsQueryParameters filter)
        {
            var response = await _reservationService.GetByUserIdFuture(userId, filter);
            return response.ToActionResult();
        }

        [HttpGet("user/{userId}/past")]
        public async Task<ActionResult<PagedResponse<ReservationListingDto>>> GetByUserIdPast(Guid userId, [FromQuery] UserReservationsQueryParameters filter)
        {
            var response = await _reservationService.GetByUserIdPast(userId, filter);
            return response.ToActionResult();
        }



        //[HttpPost]
        //public async Task<ActionResult<Reservation>> CreateReservation([FromBody] CreateReservationRequestDto request)
        //{

        //    // encontrar el usuario a travez del token de autenticacion
        //    var userId = User.FindFirst(ClaimTypes.NameIdentifier)?.Value;

        //    if (userId == null)
        //        return Unauthorized();

        //    var userGuid = Guid.Empty;
        //    if (!Guid.TryParse(userId, out userGuid))
        //        return BadRequest("Id invalido.");

        //    // llamar al servicio de usuario para validad al usuario y obtener su guid
        //    if (!await _userService.UserExists(userGuid))
        //        return BadRequest("Usuario no encontrado.");

        //    var response = await _reservationService.CreateReservation(request.CheckInDate, request.CheckOutDate, request.ApartmentId, userGuid);

        //    return response.ToActionResult();

        //}

        [HttpPost("with_auth")]
        public async Task<ActionResult<Reservation>> CreateAuthReservation([FromBody] CreateReservationRequestDto request)
        {

            // encontrar el usuario a travez del token de autenticacion
            var userId = User.FindFirst(ClaimTypes.NameIdentifier)?.Value;

            if (userId == null)
                return Unauthorized();

            var userGuid = Guid.Empty;
            if (!Guid.TryParse(userId, out userGuid))
                return BadRequest("Id invalido.");

            // llamar al servicio de usuario para validad al usuario y obtener su guid
            if (!await _userService.UserExists(userGuid))
                return BadRequest("Usuario no encontrado.");

            var response = await _reservationService.CreateAuthReservation(request.CheckInDate, request.CheckOutDate, request.ApartmentId, userGuid);

            return response.ToActionResult();

        }

        [Authorize]
        [HttpPost("admin_create")]
        public async Task<ActionResult<ReservationListingDto>> AdminCreateReservation([FromBody] AdminCreateReservationDto request)
        {
            if (!User.IsInRole(UserType.Admin.ToString()))
                return Forbid();

            var response = await _reservationService.AdminCreateReservationAsync(request);
            return response.ToActionResult();
        }

        [Authorize]
        [HttpGet]
        public async Task<ActionResult<PagedResponse<ReservationDetailDto>>> GetAllReservationsForAdmin([FromQuery] AdminReservationParameterQuery filter)
        {
            if (!User.IsInRole(UserType.Admin.ToString()))
                return Forbid();

            var response = await _reservationService.GetAllForAdmin(filter);
            return response.ToActionResult();
        }


        /* CHANGED THIS TO BE ACCESSIBLE FOR NORMAL USER, BECAUSE I NEED QUICKER LISTINGS IN THE CALENDAR*/
        //[Authorize]
        [HttpGet("admin/apartment/{apartmentId}")]
        public async Task<ActionResult<PagedResponse<ReservationDetailDto>>> GetReservationsByAppartmentIdForAdmin([FromQuery] AdminReservationParameterQuery filter, Guid apartmentId)
        {
            //if (!User.IsInRole(UserType.Admin.ToString()))
            //    return Forbid();

            var response = await _reservationService.ListReservationsByApartmentAdmin(apartmentId, filter);
            return response.ToActionResult();
        }

        [Authorize]
        [HttpGet("admin/user/{userId}")]
        public async Task<ActionResult<PagedResponse<ReservationDetailDto>>> GetReservationsByUserIdForAdmin([FromQuery] AdminReservationParameterQuery filter, Guid userId)
        {
            if (!User.IsInRole(UserType.Admin.ToString()))
                return Forbid();

            var response = await _reservationService.ListReservationsByUserAdmin(userId, filter);
            return response.ToActionResult();
        }

        [Authorize]
        [HttpDelete("{id}/admin")]
        public async Task<ActionResult<ReservationDetailDto>> AdminCancelReservation(Guid id)
        {
            if (!User.IsInRole(UserType.Admin.ToString()))
                return Forbid();

            var response = await _reservationService.AdminCancelReservationAsync(id);
            return response.ToActionResult();
        }

        [Authorize]
        [HttpPost("{id}/add_payment_admin")]
        public async Task<ActionResult<PaymentDto>> AdminAddPayment([FromBody] AdminAddPaymentDto request, Guid id)
        {
            if (!User.IsInRole(UserType.Admin.ToString()))
                return Forbid();

            var response = await _paymentService.AdminAddPaymentAsync(id, request);
            return response.ToActionResult();
        }

        [HttpPut("{reservationId}")]
        public async Task<ActionResult<ReservationDetailDto>> EditOwnReservation([FromBody] EditOwnReservationRequestNoPaymentDto request, Guid reservationId)
        {
            var userId = User.GetUserId();
            if (userId == null) return Unauthorized();

            if (!await _userService.UserExists(userId.Value))
                return BadRequest("Usuario no encontrado.");

            var reservationValidation = await _reservationService.ValidateReservation(request.NewEndDate, request.NewStartDate, reservationId, userId.Value);
            if (!reservationValidation.Success) return StatusCode(reservationValidation.StatusCode, new { Message = reservationValidation.Error! });
            var reservation = reservationValidation.Value!;

            // cuanto tiempo hay a comparacion de la reserva actual?
            var newNights = Math.Max(request.NewEndDate.DayNumber - request.NewStartDate.DayNumber, 1);
            var oldNights = Math.Max(reservation.CheckOutDate.DayNumber - reservation.CheckInDate.DayNumber, 1);

            // hay menos tiempo
            if (newNights <= oldNights)
            {
                var result = await _reservationService.EditOwnReservation(request, reservation, userId.Value);
                await _reservationService.UnmarkConflictingRange(result.Value.CheckInDate, result.Value.CheckOutDate, reservation.Id);

                return result.ToActionResult();
            }

            if (reservation.State == Models.Enums.ReservationState.NotConfirmed)
            {
                var result = await _reservationService.EditOwnReservation(request, reservation, userId.Value);
                await _reservationService.MarkConflictingRange(result.Value.CheckInDate, result.Value.CheckOutDate, reservation.Id, reservation.ApartmentId);
                return result.ToActionResult();
            }

            // no hay ningun otro caso que resolver en este camino
            return BadRequest("Estado de reserva invalido para este caso");
        }

        [HttpPut("{reservationId}/full")]
        public async Task<ActionResult<ReservationDetailDto>> EditOwnReservationFull([FromBody] EditOwnReservationRequestPaymentDto request, Guid reservationId)
        {
            var userId = User.GetUserId();
            if (userId == null) return Unauthorized();

            if (!await _userService.UserExists(userId.Value))
                return BadRequest("Usuario no encontrado.");

            var reservationValidation = await _reservationService.ValidateReservation(request.NewEndDate, request.NewStartDate, reservationId, userId.Value);
            if (!reservationValidation.Success) return StatusCode(reservationValidation.StatusCode, new { Message = reservationValidation.Error! });
            var reservation = reservationValidation.Value!;

            /*
             ESTA FUNCION MANEJA EL CASO DE QUE HAYA PAGOS VALIDOS
            */
            if (reservation.State != Models.Enums.ReservationState.ConfirmedPaymentComplete && reservation.State != Models.Enums.ReservationState.ConfirmedPaymentIncomplete)
                return BadRequest("Esta reserva no esta confirmada.");

            var newNights = Math.Max(request.NewEndDate.DayNumber - request.NewStartDate.DayNumber, 1);
            var oldNights = Math.Max(reservation.CheckOutDate.DayNumber - reservation.CheckInDate.DayNumber, 1);

            // hay menos tiempo (verificar por la dudas)
            if (newNights <= oldNights)
            {
                var editResult = await _reservationService.EditOwnReservation(new EditOwnReservationRequestNoPaymentDto
                {
                    NewEndDate = request.NewEndDate,
                    NewStartDate = request.NewStartDate
                }, reservation, userId.Value);

                await _reservationService.UnmarkConflictingRange(request.NewStartDate, request.NewEndDate, reservation.Id);


                return editResult.ToActionResult();
            }

            var result = await _reservationService.EditOwnReservationFull(request, reservation, userId.Value);
            return result.ToActionResult();
        }


        [HttpPost("cancel/{reservationId}")]
        public async Task<ActionResult<ReservationDetailDto>> CancelReservation(Guid reservationId)
        {
            var userId = User.FindFirst(ClaimTypes.NameIdentifier)?.Value;

            if (userId == null)
                return Unauthorized();

            var userGuid = Guid.Empty;

            if (!Guid.TryParse(userId, out userGuid))
                return BadRequest("Id invalido.");

            if (!await _userService.UserExists(userGuid))
                return BadRequest("Usuario no encontrado.");

            var response = await _reservationService.CancelReservation(reservationId, userGuid);

            return response.ToActionResult();
        }

        [Authorize(Roles = "Admin")]
        [HttpPost("uncancel/{reservationId}")]
        public async Task<ActionResult<ReservationDetailDto>> UnancelReservation(Guid reservationId)
        {
            var response = await _reservationService.UncancelReservationAdmin(reservationId);

            return response.ToActionResult();
        }

        [HttpPost("send-reminder")]
        public async Task<ActionResult> SendReminder()
        {
            await _reservationService.SendReminderMails();
            return Ok();
        }


    }
}
