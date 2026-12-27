using Microsoft.EntityFrameworkCore;
using SRM.Api.Data;
using SRM.Api.Models.Dto.Payment;
using SRM.Api.Models.Entities;
using SRM.Api.Models.Enums;
using SRM.Api.Repository.Interfaces;
using SRM.Api.Services.Interfaces;
using SRM.Api.Services.Mail;
using SRM.Api.Utils;
using System.Globalization;

namespace SRM.Api.Services
{
    public class PaymentService(
        AppDbContext _db, 
        IReservationService _reservationService, 
        IBankService _bankService, 
        IUserService _userService, 
        ILogger<GlobalExceptionHandler> logger, 
        IMailService _mailService,
        IAdminFetcherService _adminFetcherService,
        IVerificationCodeService _verificationCodeService,
        IApartmentRepository _apartmentRepository
    ) : IPaymentService
    {
        public async Task CardPaymentWebhook(PaymentWebhookRequest request)
        {
            if (request.Type != "payment") return;

            // en base al estado de este actualizar el estado del pago
            // convertirlo a long porque los pagos de mercado pago trabajan con long
            if (!long.TryParse(request.Data.Id, out var mpPaymentId))
            {
                logger.LogWarning("Webhook con data.id no numérico: {DataId}", request.Data.Id);
                return;
            }

            // conseguir el pago con ese id
            var payment = await _db.Payments.FirstOrDefaultAsync(p => p.MpPaymentId == request.Data.Id);
            if (payment == null)
            {
                logger.LogWarning("Pago con el id no existe: {PaymentId}", request.Data.Id);
                throw new KeyNotFoundException($"Pago {request.Data.Id} no encontrado"); // supuestamente con esto mp reintenta el pago porque es 404??
            }

            // actualizar estado del pago
            var latestStatus = await _bankService.GetAsync(mpPaymentId);
            var newStatus = PaymentStatusMapper.MapMercadoPagoStatus(latestStatus);
            if (payment.PaymentStatus == newStatus) return;
            payment.PaymentStatus = newStatus;

            // finalmente tambien actualizar el estado de la reserva
            var reservation = await _db.Reservations.FindAsync(payment.ReservationId);
            if (reservation != null)
            {
                // hay que verificar si al hacer el pago hay que actualizar las fechas de la reserva, o su estado (con payment.PreviousReservationState)
                // PreviousReservationState se usa en caso de error y tener que hacer fallback
                var isDateChange = payment.PendingCheckInDate.HasValue && payment.PendingCheckOutDate.HasValue;
                var requestedCheckInDate = payment.PendingCheckInDate;
                var requestedCheckOutDate = payment.PendingCheckOutDate;
                var dateChangeUnavailable = false;

                switch (newStatus)
                {
                    case PaymentStatus.Approved:
                        if (isDateChange)
                        {
                            // editarse una reserva, si setea al estado de PaymentPending, todavia no se actualizaron las fechas, entonces cualquiera puede reservar en ellas
                            var unavailable = await _reservationService.DatesAreInvalid(payment.PendingCheckOutDate!.Value, payment.PendingCheckInDate!.Value, reservation.ApartmentId, reservation.Id);
                            if (unavailable)
                            {
                                // el pago ya se cobro, quedan las fechas viejas y hay que reembolsar a mano
                                dateChangeUnavailable = true;
                                logger.LogError("Pago {PaymentId} aprobado pero las fechas nuevas de la reserva {ReservationId} ya no estan disponibles", payment.Id, reservation.Id);
                                reservation.State = payment.PreviousReservationState ?? ReservationState.ConfirmedPaymentIncomplete;

                                var culture = CultureInfo.GetCultureInfo("es-AR");
                                await _mailService.SendMail(
                                    MailMessageFormatter.Create(
                                        "Pago aprobado; fechas no disponibles",
                                        "El pago se aprobó después de que otra reserva ocupara las nuevas fechas. La reserva conserva sus fechas anteriores. Revisá el caso y gestioná manualmente la devolución del importe cobrado.",
                                        ("Reserva", reservation.Id.ToString()),
                                        ("Fechas solicitadas", $"{payment.PendingCheckInDate!.Value.ToString("dd 'de' MMMM 'de' yyyy", culture)} al {payment.PendingCheckOutDate!.Value.ToString("dd 'de' MMMM 'de' yyyy", culture)}"),
                                        ("Importe a devolver", payment.Amount.ToString("C", culture))),
                                    "Acción requerida: devolución de un pago",
                                    await _adminFetcherService.GetAdminEmail(),
                                    "Administrador");
                            }
                            else
                            {
                                reservation.CheckInDate = payment.PendingCheckInDate!.Value;
                                reservation.CheckOutDate = payment.PendingCheckOutDate!.Value;
                                reservation.State = ReservationState.ConfirmedPaymentComplete;
                            }

                            await _reservationService.MarkConflictingRange(reservation.CheckInDate, reservation.CheckOutDate, reservation.Id, reservation.ApartmentId);
                        }
                        else if (payment.IsSign)
                        {
                            if (reservation.State != ReservationState.ConfirmedPaymentComplete)
                                reservation.State = ReservationState.ConfirmedPaymentIncomplete;
                        }
                        else reservation.State = ReservationState.ConfirmedPaymentComplete; // el pago es lo restante, se puede poner como confirmado completo

                        break;
                    case PaymentStatus.Rejected or PaymentStatus.Cancelled:
                        // si estamos tratando de modificar la reserva y se rechaza el pago, volvemos al estado anterior de la reserva
                        reservation.State = payment.PreviousReservationState ?? (isDateChange ? ReservationState.ConfirmedPaymentIncomplete : ReservationState.Cancelled);
                        break;
                    case PaymentStatus.Refunded or PaymentStatus.ChargedBack or PaymentStatus.InMediation:
                        logger.LogError("Pago {PaymentId} paso a {Status} (reserva {ReservationId}): requiere revision manual", payment.Id, newStatus, reservation.Id);
                        // TODO: avisar al admin, decidir que hacer con la reserva
                        var adminEmail = await _adminFetcherService.GetAdminEmail();
                        var statusDescription = newStatus switch
                        {
                            PaymentStatus.Refunded => "reembolsado",
                            PaymentStatus.ChargedBack => "con contracargo",
                            PaymentStatus.InMediation => "en mediación",
                            _ => newStatus.ToString()
                        };
                        await _mailService.SendMail(
                            MailMessageFormatter.Create(
                                "El pago requiere revisión",
                                "El proveedor de pagos informó un cambio que requiere que revises esta operación.",
                                ("Reserva", reservation.Id.ToString()),
                                ("Pago", payment.Id.ToString()),
                                ("Estado", statusDescription),
                                ("Importe", payment.Amount.ToString("C", CultureInfo.GetCultureInfo("es-AR")))),
                            "Revisión requerida: actualización de pago",
                            adminEmail,
                            "Administrador");

                        break;
                }

                if (newStatus == PaymentStatus.Approved || newStatus == PaymentStatus.Rejected || newStatus == PaymentStatus.Cancelled)
                {
                    payment.PendingCheckInDate = null;
                    payment.PendingCheckOutDate = null;
                    payment.PreviousReservationState = null;
                }

                reservation.UpdatedAt = DateTime.UtcNow;
                await _db.SaveChangesAsync();

                if (newStatus == PaymentStatus.Approved)
                {
                    var user = await _db.AppUsers.Select(u => new { u.Id, u.Email, u.Name }).Where(u => u.Id == reservation.AppUserId).FirstOrDefaultAsync();
                    if (user == null)
                    {
                        logger.LogWarning("Usuario con el id no existe: {UserId}", reservation.AppUserId);
                        return;
                    }

                    var culture = CultureInfo.GetCultureInfo("es-AR");
                    var isSignPayment = payment.IsSign;
                    var messageHeading = dateChangeUnavailable
                        ? "No pudimos aplicar el cambio de fechas"
                        : isSignPayment ? "¡Tu seña fue aprobada!" : "¡Tu pago fue aprobado!";
                    var messageBody = dateChangeUnavailable
                        ? "El pago sí fue aprobado, pero otra persona reservó las fechas solicitadas antes de que pudiéramos aplicar el cambio. Tu reserva conserva sus fechas anteriores. El equipo de reservas revisará la operación y coordinará la devolución del importe cobrado."
                        : isSignPayment
                            ? "La reserva quedó confirmada con el pago de la seña. Si queda un saldo pendiente, podrás completar el pago desde tu cuenta."
                            : "El pago fue aprobado y la reserva quedó confirmada.";
                    var emailDetails = new List<(string Label, string Value)>
                    {
                        ("Reserva", reservation.Id.ToString()),
                        ("Fechas actuales", $"{reservation.CheckInDate.ToString("dd 'de' MMMM 'de' yyyy", culture)} al {reservation.CheckOutDate.ToString("dd 'de' MMMM 'de' yyyy", culture)}"),
                        ("Ingreso", $"{reservation.CheckInDate.ToString("dd 'de' MMMM 'de' yyyy", culture)}, por la tarde"),
                        ("Salida", $"{reservation.CheckOutDate.ToString("dd 'de' MMMM 'de' yyyy", culture)}, por la mañana"),
                        ("Importe aprobado", payment.Amount.ToString("C", culture))
                    };
                    if (dateChangeUnavailable)
                    {
                        emailDetails.Insert(
                            1,
                            ("Fechas solicitadas", $"{requestedCheckInDate!.Value.ToString("dd 'de' MMMM 'de' yyyy", culture)} al {requestedCheckOutDate!.Value.ToString("dd 'de' MMMM 'de' yyyy", culture)}"));
                    }

                    await _mailService.SendMail(
                        MailMessageFormatter.Create(messageHeading, messageBody, emailDetails.ToArray()),
                        dateChangeUnavailable
                            ? "Importante: no pudimos aplicar el cambio de fechas"
                            : isSignPayment ? "Seña aprobada: tu reserva está confirmada" : "Pago aprobado: tu reserva está confirmada",
                        user.Email,
                        user.Name ?? "Cliente");

                }
            }
        }

        public async Task<Result<PaymentDto>> AdminAddPaymentAsync(Guid reservationId, AdminAddPaymentDto request)
        {
            var reservation = await _db.Reservations
                .Include(r => r.Apartment)
                .FirstOrDefaultAsync(r => r.Id == reservationId);

            if (reservation == null)
                return Result<PaymentDto>.Fail("No se encontro la reserva", 404);

            if (reservation.HasConflict)
                return Result<PaymentDto>.Fail("No se puede agregar pagos a reserva con conflictos de fecha");

            if (reservation.State != ReservationState.NotConfirmed && reservation.State != ReservationState.ConfirmedPaymentIncomplete)
                return Result<PaymentDto>.Fail("No se puede agregar un pago a una reserva cancelada, completa, o con pago pendiente.");

            if (reservation.State == ReservationState.NotConfirmed)
            {
                var conflicting = await _reservationService.DatesAreInvalid(reservation.CheckOutDate, reservation.CheckInDate, reservation.ApartmentId, reservation.Id);
                if (conflicting) return Result<PaymentDto>.Fail("Las fechas de esta reserva ya no estan disponibles.");
            }

            var totalReservationCost = (reservation.CheckOutDate.DayNumber - reservation.CheckInDate.DayNumber) * reservation.Apartment.Price;
            var paid = await _db.Payments
                .Where(p => p.ReservationId == reservation.Id && p.PaymentStatus == PaymentStatus.Approved)
                .SumAsync(p => p.Amount);

            var amount = totalReservationCost - paid;
            if (amount <= 0)
                return Result<PaymentDto>.Fail("La reserva ya esta pagada.");

            var payment = new Payment
            {
                Id = Guid.NewGuid(),
                Amount = amount,
                IsManual = true,
                IsSign = false,
                PaymentDate = DateTime.UtcNow,
                PaymentStatus = PaymentStatus.Approved,
                ReservationId = reservation.Id,
                AppUserId = reservation.AppUserId
            };

            _db.Payments.Add(payment);

            reservation.State = ReservationState.ConfirmedPaymentComplete;
            reservation.UpdatedAt = DateTime.UtcNow;

            await _reservationService.MarkConflictingRange(reservation.CheckInDate, reservation.CheckOutDate, reservation.Id, reservation.ApartmentId);

            try
            {
                await _db.SaveChangesAsync();
            }
            catch (DbUpdateException ex) when (ex.IsOverlap())
            {
                _db.ChangeTracker.Clear();
                return Result<PaymentDto>.Fail("Las fechas de esta reserva ya no estan disponibles.");
            }

            return Result<PaymentDto>.Ok(payment.ToDto());
        }



        private async Task<Result<Reservation>> GetPayableReservation(Guid reservationId, Guid? userId, ReservationState required)
        {
            var reservation = await _db.Reservations.FirstOrDefaultAsync(r => r.Id == reservationId);
            if (reservation == null) return Result<Reservation>.Fail("No se encontro la reserva", 404);

            if (userId == null || reservation.AppUserId != userId) return Result<Reservation>.Fail("Esta reserva no te pertenece.", 403);
            if (reservation.State != required) return Result<Reservation>.Fail("La reserva no esta en un estado que permita este pago.");

            return Result<Reservation>.Ok(reservation);
        }

        private async Task ApplyPaymentOutcome(Reservation reservation, Payment payment, ReservationState approvedState, ReservationState? prevState)
        {
            switch (payment.PaymentStatus)
            {
                case PaymentStatus.Approved:
                    reservation.State = approvedState; // puede ser ConfirmedPaymentIncomplete o ConfirmedPaymentComplete
                    // si es pago de resto no hay que buscar fechas con conflictos, porque ya esta confirmada anteriormente
                    // y supuestamente ya se hizo este chequeo
                    if (prevState == null || prevState.Value != ReservationState.ConfirmedPaymentIncomplete)
                        await _reservationService.MarkConflictingRange(reservation.CheckInDate, reservation.CheckOutDate, reservation.Id, reservation.ApartmentId);
                    break;
                case PaymentStatus.Rejected or PaymentStatus.Cancelled:
                    reservation.State = prevState ?? ReservationState.Cancelled;
                    break;
                default: // pending, in_process, authorized: el webhook lo resuelve
                    payment.PreviousReservationState = prevState;
                    reservation.State = ReservationState.PaymentPending;
                    break;
            }
            reservation.UpdatedAt = DateTime.UtcNow;
        }


        /* THIS IS THE ONLY METHOD INVOLVED IN RECEIVING PAYMENTS FROM GUEST USERS */
        public async Task<Result<PaymentWithUserEmailDto>> ProcessFullPayment(CreatePaymentRequest request, Guid apartmentId, Guid? userId = null, Guid? reservationId = null)
        {
            Reservation reservation;
            Guid userIdToUse;
            decimal amount;
            ReservationState? prevState = null;

            var apartmentIsDisabled = await _apartmentRepository.ApartmentIsDisabled(apartmentId);
            if (apartmentIsDisabled) return Result<PaymentWithUserEmailDto>.Fail("No se puede efectuar un pago sobre un departmento deshabilitado.");
            
            if (reservationId.HasValue)
            {
                // buscar la reserva y validarla 
                var existing = await GetPayableReservation(reservationId.Value, userId, ReservationState.NotConfirmed);
                if (!existing.Success) return Result<PaymentWithUserEmailDto>.Fail(existing.Error!);

                reservation = existing.Value!;
                userIdToUse = userId!.Value;
                prevState = reservation.State;

                // se busca el precio con los datos de la reserva en vez de los del request
                var amountResult = await GetFullPrice(reservation.ApartmentId, reservation.CheckInDate, reservation.CheckOutDate);
                if (!amountResult.Success) return Result<PaymentWithUserEmailDto>.Fail(amountResult.Error!);
                amount = amountResult.Value;

                var conflicting = await _reservationService.DatesAreInvalid(
                    reservation.CheckOutDate, reservation.CheckInDate, reservation.ApartmentId, reservation.Id);
                if (conflicting) return Result<PaymentWithUserEmailDto>.Fail("Ya hay una reserva con estas fechas");

                reservation.State = ReservationState.PaymentPending; // bloquea las fechas mientras se cobra
            }
            else
            {
                if (request.CheckOutDate <= request.CheckInDate)
                    return Result<PaymentWithUserEmailDto>.Fail("La fecha de checkout no puede ser anterior a la de checkin");

                var amountResult = await GetFullPrice(apartmentId, request.CheckInDate, request.CheckOutDate);
                if (!amountResult.Success) return Result<PaymentWithUserEmailDto>.Fail(amountResult.Error!);
                amount = amountResult.Value;

                Guid? foundAccountId = null;
                if (userId == null && request.Code != null)
                {
                    // si el usuario es nulo y el codigo no lo es, podemos intentar conectar con una cuenta registrada
                    var checkCode = await _verificationCodeService.VerifyCode(request.Payer.Email, request.Code);
                    if (!checkCode.Success) return Result<PaymentWithUserEmailDto>.Fail(checkCode.Error!);

                    // codigo es valido, buscar cuenta para conectar
                    var user = await _db.AppUsers.FirstOrDefaultAsync(u => u.Email == request.Payer.Email);
                    if (user != null) foundAccountId = user.Id;
                }

                userIdToUse = userId ?? foundAccountId ?? _userService.CreateUser(email: request.Payer.Email).Id;

                var reservationResult = await _reservationService.CreateReservation(request.CheckInDate, request.CheckOutDate, apartmentId, userIdToUse);
                if (!reservationResult.Success) return Result<PaymentWithUserEmailDto>.Fail(reservationResult.Error!);
                reservation = reservationResult.Value!;
            }

            await _db.SaveChangesAsync(); // bloquea las fechas antes de cobrar

            var paymentResult = await _bankService.CreatePayment(request, amount, userIdToUse, reservation.Id, isSign: false);
            if (!paymentResult.Success)
            {
                reservation.State = prevState ?? ReservationState.Cancelled;
                // borramos el usuario si fue un usuario ghost
                if (userId == null) await _userService.DeleteUser(userIdToUse);

                await _db.SaveChangesAsync();
                return Result<PaymentWithUserEmailDto>.Fail(paymentResult.Error!);
            }

            var payment = paymentResult.Value!;
            await ApplyPaymentOutcome(reservation, payment, ReservationState.ConfirmedPaymentComplete, prevState);
            try { await _db.SaveChangesAsync(); }
            catch (DbUpdateException ex) when (ex.IsOverlap())
            {
                _db.ChangeTracker.Clear();

                var adminEmail = await _adminFetcherService.GetAdminEmail();
                var user = await _db.AppUsers.Select(u => new { u.Id, u.Email, u.Name }).Where(u => u.Id == reservation.AppUserId).FirstOrDefaultAsync();
                var culture = CultureInfo.GetCultureInfo("es-AR");
                await _mailService.SendMail(
                    MailMessageFormatter.Create(
                        "Pago recibido; fechas ya no disponibles",
                        "El pago se procesó, pero otra persona confirmó una reserva para esas fechas antes de que esta operación pudiera guardarse. Revisá el caso y gestioná manualmente la devolución.",
                        ("Reserva", reservation.Id.ToString()),
                        ("Correo del cliente", user?.Email ?? "No disponible"),
                        ("Fechas solicitadas", $"{reservation.CheckInDate.ToString("dd 'de' MMMM 'de' yyyy", culture)} al {reservation.CheckOutDate.ToString("dd 'de' MMMM 'de' yyyy", culture)}"),
                        ("Importe a devolver", payment.Amount.ToString("C", culture))),
                    "Acción requerida: revisar pago y disponibilidad",
                    adminEmail,
                    "Administrador");
                return Result<PaymentWithUserEmailDto>.Fail("Ya hay una reserva con estas fechas. El administrador lo estara reembolsando en breve.");
            }

            if (payment.PaymentStatus == PaymentStatus.Approved)
            {
                // notificar al usuario
                var culture = new CultureInfo("es-AR");

                await _mailService.SendMail(
                    MailMessageFormatter.Create(
                        "¡Tu reserva está confirmada!",
                        "Tu pago fue aprobado y la reserva quedó confirmada. Estos son los datos de tu estadía:",
                        ("Reserva", reservation.Id.ToString()),
                        ("Fechas", $"{reservation.CheckInDate.ToString("dd 'de' MMMM 'de' yyyy", culture)} al {reservation.CheckOutDate.ToString("dd 'de' MMMM 'de' yyyy", culture)}"),
                        ("Ingreso", $"{reservation.CheckInDate.ToString("dd 'de' MMMM 'de' yyyy", culture)}, por la tarde"),
                        ("Salida", $"{reservation.CheckOutDate.ToString("dd 'de' MMMM 'de' yyyy", culture)}, por la mañana"),
                        ("Importe aprobado", payment.Amount.ToString("C", culture))),
                    "Reserva confirmada: pago aprobado",
                    request.Payer.Email,
                    null
                );

                var adminEmail = await _adminFetcherService.GetAdminEmail();
                await _mailService.SendMail(
                    MailMessageFormatter.Create(
                        "Nueva reserva con pago completo",
                        "Se aprobó un pago completo y la reserva quedó confirmada.",
                        ("Reserva", reservation.Id.ToString()),
                        ("Correo del cliente", request.Payer.Email),
                        ("Fechas", $"{reservation.CheckInDate.ToString("dd 'de' MMMM 'de' yyyy", culture)} al {reservation.CheckOutDate.ToString("dd 'de' MMMM 'de' yyyy", culture)}"),
                        ("Ingreso", $"{reservation.CheckInDate.ToString("dd 'de' MMMM 'de' yyyy", culture)}, por la tarde"),
                        ("Salida", $"{reservation.CheckOutDate.ToString("dd 'de' MMMM 'de' yyyy", culture)}, por la mañana"),
                        ("Importe", payment.Amount.ToString("C", culture))),
                    "Nueva reserva confirmada: pago completo",
                    adminEmail,
                    "Administrador"
                );
            }

            var dto = payment.ToDtoWithUserEmail();
            dto.Email = request.Payer.Email;
            return Result<PaymentWithUserEmailDto>.Ok(dto);
        }

        public async Task<Result<PaymentWithUserEmailDto>> ProcessSignPayment(CreatePaymentRequest request, Guid apartmentId, Guid userId, Guid? reservationId = null)
        {
            Reservation reservation;
            decimal amount;
            ReservationState? prevState = null;

            var apartmentIsDisabled = await _apartmentRepository.ApartmentIsDisabled(apartmentId);
            if (apartmentIsDisabled) return Result<PaymentWithUserEmailDto>.Fail("No se puede efectuar un pago sobre un departmento deshabilitado.");

            if (reservationId.HasValue)
            {
                var existingReservation = await GetPayableReservation(reservationId.Value, userId, ReservationState.NotConfirmed);
                if (!existingReservation.Success) return Result<PaymentWithUserEmailDto>.Fail(existingReservation.Error!);
                reservation = existingReservation.Value!;
                prevState = reservation.State;

                // se consigue el monto a pagar con los datos de la reserva de la db en vez de los datos entrantes
                var amountResult = await GetSignPrice(reservation.ApartmentId, reservation.CheckInDate, reservation.CheckOutDate); // GetSignPrice
                if (!amountResult.Success) return Result<PaymentWithUserEmailDto>.Fail(amountResult.Error!);
                amount = amountResult.Value;

                // check for conflicting dates
                var conflicting = await _reservationService.DatesAreInvalid(reservation.CheckOutDate, reservation.CheckInDate, reservation.ApartmentId, reservation.Id);
                if (conflicting)
                    return Result<PaymentWithUserEmailDto>.Fail("Las fechas son invalidas, o alguien ya confirmó una reserva en este plazo.");

                reservation.State = ReservationState.PaymentPending; // lock down the reservation dates during payment so nobody else takes them.
            }
            else
            {
                if (request.CheckOutDate <= request.CheckInDate)
                    return Result<PaymentWithUserEmailDto>.Fail("La fecha de checkout no puede ser anterior a la de checkin");

                var amountResult = await GetSignPrice(apartmentId, request.CheckInDate, request.CheckOutDate);
                if (!amountResult.Success) return Result<PaymentWithUserEmailDto>.Fail(amountResult.Error!);
                amount = amountResult.Value;

                var reservationResult = await _reservationService.CreateReservation(request.CheckInDate, request.CheckOutDate, apartmentId, userId);
                if (!reservationResult.Success) return Result<PaymentWithUserEmailDto>.Fail(reservationResult.Error!);
                reservation = reservationResult.Value!;
            }

            await _db.SaveChangesAsync(); // guardar los datos en la base de datos para que nadie entre con los mismos datos antes

            var paymentResult = await _bankService.CreatePayment(request, amount, userId, reservation.Id, isSign: true);
            if (!paymentResult.Success)
            {
                reservation.State = prevState ?? ReservationState.Cancelled; // se setea a cancelada en el caso de que es una reserva nueva
                await _db.SaveChangesAsync();
                return Result<PaymentWithUserEmailDto>.Fail(paymentResult.Error!);
            }


            var payment = paymentResult.Value!;
            await ApplyPaymentOutcome(reservation, payment, ReservationState.ConfirmedPaymentIncomplete, prevState); // Incomplete al aprobar
            try { await _db.SaveChangesAsync(); }
            catch (DbUpdateException ex) when (ex.IsOverlap())
            {
                _db.ChangeTracker.Clear();

                var adminEmail = await _adminFetcherService.GetAdminEmail();
                var user = await _db.AppUsers.Select(u => new { u.Id, u.Email, u.Name }).Where(u => u.Id == reservation.AppUserId).FirstOrDefaultAsync();
                /*TODO: VALIDATE?*/
                if (user != null)
                {
                    var culture = CultureInfo.GetCultureInfo("es-AR");
                    await _mailService.SendMail(
                        MailMessageFormatter.Create(
                            "Pago recibido; fechas ya no disponibles",
                            "El pago de la seña se procesó, pero otra persona confirmó una reserva para esas fechas antes de que esta operación pudiera guardarse. Revisá el caso y gestioná manualmente la devolución.",
                            ("Reserva", reservation.Id.ToString()),
                            ("Correo del cliente", user.Email),
                            ("Fechas solicitadas", $"{reservation.CheckInDate.ToString("dd 'de' MMMM 'de' yyyy", culture)} al {reservation.CheckOutDate.ToString("dd 'de' MMMM 'de' yyyy", culture)}"),
                            ("Importe a devolver", payment.Amount.ToString("C", culture))),
                        "Acción requerida: revisar pago y disponibilidad",
                        adminEmail,
                        "Administrador");
                }

                return Result<PaymentWithUserEmailDto>.Fail("Ya hay una reserva con estas fechas. El administrador lo estara reembolsando en breve.");
            }

            if (payment.PaymentStatus == PaymentStatus.Approved)
            {
                // notificar al usuario
                var culture = new CultureInfo("es-AR");

                await _mailService.SendMail(
                    MailMessageFormatter.Create(
                        "¡Tu seña fue aprobada!",
                        "La reserva quedó confirmada con el pago de la seña. Si queda un saldo pendiente, podrás completar el pago desde tu cuenta.",
                        ("Reserva", reservation.Id.ToString()),
                        ("Fechas", $"{reservation.CheckInDate.ToString("dd 'de' MMMM 'de' yyyy", culture)} al {reservation.CheckOutDate.ToString("dd 'de' MMMM 'de' yyyy", culture)}"),
                        ("Ingreso", $"{reservation.CheckInDate.ToString("dd 'de' MMMM 'de' yyyy", culture)}, por la tarde"),
                        ("Salida", $"{reservation.CheckOutDate.ToString("dd 'de' MMMM 'de' yyyy", culture)}, por la mañana"),
                        ("Importe de la seña", payment.Amount.ToString("C", culture))),
                    "Seña aprobada: tu reserva está confirmada",
                    request.Payer.Email,
                    null
                );

                var adminEmail = await _adminFetcherService.GetAdminEmail();
                await _mailService.SendMail(
                    MailMessageFormatter.Create(
                        "Nueva reserva con seña aprobada",
                        "Se aprobó el pago de la seña y la reserva quedó confirmada.",
                        ("Reserva", reservation.Id.ToString()),
                        ("Correo del cliente", request.Payer.Email),
                        ("Fechas", $"{reservation.CheckInDate.ToString("dd 'de' MMMM 'de' yyyy", culture)} al {reservation.CheckOutDate.ToString("dd 'de' MMMM 'de' yyyy", culture)}"),
                        ("Ingreso", $"{reservation.CheckInDate.ToString("dd 'de' MMMM 'de' yyyy", culture)}, por la tarde"),
                        ("Salida", $"{reservation.CheckOutDate.ToString("dd 'de' MMMM 'de' yyyy", culture)}, por la mañana"),
                        ("Importe de la seña", payment.Amount.ToString("C", culture))),
                    "Nueva reserva confirmada: seña aprobada",
                    adminEmail,
                    "Administrador"
                );
            }

            var dto = payment.ToDtoWithUserEmail();
            dto.Email = request.Payer.Email;

            return Result<PaymentWithUserEmailDto>.Ok(dto);
        }

        public async Task<Result<PaymentWithUserEmailDto>> ProcessRestPayment(CreatePaymentRequest request, Guid reservationId, Guid userId)
        {
            // reservation already exists
            var existingReservation = await GetPayableReservation(reservationId, userId, ReservationState.ConfirmedPaymentIncomplete);
            if (!existingReservation.Success) return Result<PaymentWithUserEmailDto>.Fail(existingReservation.Error!);
            var reservation = existingReservation.Value!;
            var prevState = reservation.State;

            // conseguir monto
            var amountResult = await GetRestPrice(reservationId);
            if (!amountResult.Success) return Result<PaymentWithUserEmailDto>.Fail(amountResult.Error!);

            reservation.State = ReservationState.PaymentPending; // evita un segundo cobro mientras este esta en curso
            await _db.SaveChangesAsync();

            var paymentResult = await _bankService.CreatePayment(request, amountResult.Value, userId, reservation.Id, isSign: false);
            if (!paymentResult.Success)
            {
                reservation.State = prevState;
                await _db.SaveChangesAsync();
                return Result<PaymentWithUserEmailDto>.Fail(paymentResult.Error!);
            }

            Payment payment = paymentResult.Value!;
            await ApplyPaymentOutcome(reservation, payment, ReservationState.ConfirmedPaymentComplete, prevState);
            await _db.SaveChangesAsync();

            if (payment.PaymentStatus == PaymentStatus.Approved)
            {
                // notificar al usuario
                var culture = new CultureInfo("es-AR");

                await _mailService.SendMail(
                    MailMessageFormatter.Create(
                        "¡Tu pago fue aprobado!",
                        "El pago del saldo pendiente fue aprobado. Tu reserva quedó pagada en su totalidad.",
                        ("Reserva", reservation.Id.ToString()),
                        ("Fechas", $"{reservation.CheckInDate.ToString("dd 'de' MMMM 'de' yyyy", culture)} al {reservation.CheckOutDate.ToString("dd 'de' MMMM 'de' yyyy", culture)}"),
                        ("Ingreso", $"{reservation.CheckInDate.ToString("dd 'de' MMMM 'de' yyyy", culture)}, por la tarde"),
                        ("Salida", $"{reservation.CheckOutDate.ToString("dd 'de' MMMM 'de' yyyy", culture)}, por la mañana"),
                        ("Importe aprobado", payment.Amount.ToString("C", culture))),
                    "Saldo pagado: tu reserva está completa",
                    request.Payer.Email,
                    null
                );
            }

            var dto = payment.ToDtoWithUserEmail();
            dto.Email = request.Payer.Email;

            return Result<PaymentWithUserEmailDto>.Ok(dto);
        }




        public async Task<Result<decimal>> GetFullPrice(Guid apartmentId, DateOnly checkInDate, DateOnly checkOutDate)
        {
            decimal apartmentCost = await _db.Apartments
                .Where(a => a.Id == apartmentId)
                .Select(a => a.Price)
                .FirstOrDefaultAsync();

            if (apartmentCost == 0) // no se encontro el departamento
                return Result<decimal>.Fail("El departamento no existe.");

            var diff = checkOutDate.DayNumber - checkInDate.DayNumber;
            var nights = Math.Max(diff, 1);
            var fullCost = nights * apartmentCost;

            return Result<decimal>.Ok(fullCost);
        }

        public async Task<Result<decimal>> GetSignPrice(Guid apartmentId, DateOnly checkInDate, DateOnly checkOutDate)
        {
            decimal apartmentCost = await _db.Apartments
                .Where(a => a.Id == apartmentId)
                .Select(a => a.Price)
                .FirstOrDefaultAsync();

            if (apartmentCost == 0) // no se encontro el departamento
                return Result<decimal>.Fail("El departamento no existe.");

            var diff = checkOutDate.DayNumber - checkInDate.DayNumber;
            var nights = Math.Max(diff, 1);
            var fullCost = nights * apartmentCost * 0.1m;

            return Result<decimal>.Ok(fullCost);
        }

        public async Task<Result<decimal>> GetRestPrice(Guid reservationId)
        {
            var reservation = await _db.Reservations
                .Include(r => r.Apartment)
                .FirstOrDefaultAsync(r => r.Id == reservationId);

            if (reservation == null)
                return Result<decimal>.Fail("La reserva no existe.");

            // sacar los dias desde la reserva ya creada porque el usuario podria pasar fechas que acorten la reserva
            var diff = reservation.CheckOutDate.DayNumber - reservation.CheckInDate.DayNumber;
            var nights = Math.Max(diff, 1);
            var fullCost = nights * reservation.Apartment.Price;

            var totalPaid = await _db.Payments
                .Where(p => p.ReservationId == reservationId && p.PaymentStatus == PaymentStatus.Approved)
                .SumAsync(p => p.Amount);

            if (totalPaid >= fullCost)
                return Result<decimal>.Fail("Ya se pagó la reserva.");

            return Result<decimal>.Ok(fullCost - totalPaid);
        }

    }
}
