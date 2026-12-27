using Microsoft.EntityFrameworkCore;
using SRM.Api.Data;
using SRM.Api.Models.Dto.Apartment;
using SRM.Api.Models.Dto.Payment;
using SRM.Api.Models.Dto.Reservation;
using SRM.Api.Models.Entities;
using SRM.Api.Models.Enums;
using SRM.Api.Models.Pagination;
using SRM.Api.Repository;
using SRM.Api.Repository.Interfaces;
using SRM.Api.Services.Interfaces;
using SRM.Api.Services.Mail;
using SRM.Api.Utils;
using SRM.Api.Utils.Extensions;
using System.Globalization;


namespace SRM.Api.Services
{
    public class ReservationService(
        AppDbContext _db,
        IBankService _bankService,
        IUserService _userService,
        IReservationRepository _reservationRepository,
        IMailService _mailService,
        IPriceCalculationService _priceCalculationService,
        IAdminFetcherService _adminFetcherService,
        IApartmentRepository _apartmentRepository
    ) : IReservationService
    {
        public async Task<Result<ReservationDetailDto>> GetReservationById(Guid reservationId, Guid userId)
        {
            ReservationDetailDto returnedReservation;
            var reservation = await _db.Reservations
                .AsNoTracking()
                .Where(r => r.Id == reservationId)
                .Select(r => new ReservationDetailDto
                {
                    ReservationId = r.Id,
                    CheckInDate = r.CheckInDate,
                    CheckOutDate = r.CheckOutDate,
                    ApartmentId = r.ApartmentId,
                    State = r.State,
                    CreatedAt = r.CreatedAt,
                    UpdatedAt = r.UpdatedAt,
                    HasConflict = r.HasConflict,
                    ConflictId = r.ConflictId,
                    AppUserId = r.AppUserId,
                    AppUser = r.AppUser.ToListingDto(),
                    Payments = r.Payments.Select(p => p.ToDto()).ToList(),
                    Apartment = new ApartmentListingDto(r.ApartmentId, r.Apartment.Name, r.Apartment.CoverImgUrl, r.Apartment.Location, r.Apartment.Price, r.IsDeleted, r.Apartment.IsDisabled)
                })
                .FirstOrDefaultAsync();

            if (reservation == null)
                return Result<ReservationDetailDto>.Fail("No existe la reserva", 404);

            if (reservation.AppUserId != userId)
                return Result<ReservationDetailDto>.Fail("No existe la reserva", 403);


            returnedReservation = reservation;

            decimal apartmentCost = await _db.Apartments
                .Where(a => a.Id == reservation.ApartmentId)
                .Select(a => a.Price)
                .FirstOrDefaultAsync();

            if (apartmentCost == 0) // no se encontro el departamento
                return Result<ReservationDetailDto>.Fail("El departamento no existe.");

            var diff = reservation.CheckOutDate.DayNumber - reservation.CheckInDate.DayNumber;
            var nights = Math.Max(diff, 1);
            var fullCost = nights * apartmentCost;

            returnedReservation.FullCost = fullCost;


            return Result<ReservationDetailDto>.Ok(returnedReservation);

        }


        public async Task<Result<List<ReservationListingDto>>> GetAllByApartmentId(Guid id)
        {
            // Start of today in UTC (00:00:00)
            var today = ArgentinaDate.Today();
            var maxDate = today.AddMonths(2);

            var reservations = await _db.Reservations
                .AsNoTracking()
                .Where(r => r.ApartmentId == id
                    && (r.State == ReservationState.ConfirmedPaymentComplete
                        || r.State == ReservationState.ConfirmedPaymentIncomplete
                        || r.State == ReservationState.PaymentPending)
                    // Includes today's check-ins AND ongoing stays checking out today or later
                    && r.CheckOutDate >= today
                    && r.CheckInDate <= maxDate)
                .Select(r => new ReservationListingDto
                {
                    Id = r.Id,
                    CheckInDate = r.CheckInDate,
                    CheckOutDate = r.CheckOutDate,
                    ApartmentId = r.ApartmentId,
                    IsApartmentDisabled = r.Apartment.IsDisabled,
                    ReservationState = r.State,
                    HasConflict = r.HasConflict,
                    ConflictId = r.ConflictId,
                })
                .ToListAsync();

            return Result<List<ReservationListingDto>>.Ok(reservations);
        }




        public async Task<Result<PagedResponse<ReservationListingDto>>> GetByUserId(Guid userId, PaginationParameters filter)
        {
            var today = ArgentinaDate.Today();

            var query = _db.Reservations
                .AsNoTracking()
                // por alguna razon, el .ToPagedResponseAsync cuenta entidades eliminadas, asi que hay que excluirlas manualmente
                .Where(r => r.AppUserId == userId && r.CheckOutDate >= today && !r.IsDeleted && !r.Apartment.IsDeleted)
                .Select(r => new ReservationListingDto
                {
                    Id = r.Id,
                    CheckInDate = r.CheckInDate,
                    CheckOutDate = r.CheckOutDate,
                    ApartmentId = r.ApartmentId,
                    ReservationState = r.State,
                    ApartmentName = r.Apartment.Name,
                    IsApartmentDisabled = r.Apartment.IsDisabled,
                    HasConflict = r.HasConflict,
                    ConflictId = r.ConflictId,
                })
                .OrderByDescending(r => r.CheckInDate).ThenBy(r => r.Id);

            var response = await query.ToPagedResponseAsync(filter.PageNumber, filter.PageSize);
            return Result<PagedResponse<ReservationListingDto>>.Ok(response);
        }

        public async Task<Result<PagedResponse<ReservationListingDto>>> GetByUserIdFuture(Guid userId, UserReservationsQueryParameters filter)
        {
            var today = ArgentinaDate.Today();
            var query = _db.Reservations
                .AsNoTracking()
                .IgnoreQueryFilters()
                .Where(r => r.AppUserId == userId && r.CheckOutDate >= today);

            if (filter.State != 0 && filter.State != ReservationState.PaymentPending)
                query = query.Where(r => r.State == filter.State);


            var dtoQuery = query.Select(r => new ReservationListingDto
            {
                Id = r.Id,
                CheckInDate = r.CheckInDate,
                CheckOutDate = r.CheckOutDate,
                ApartmentId = r.ApartmentId,
                ReservationState = r.State,
                ApartmentName = r.Apartment.Name,
                IsApartmentDisabled = r.Apartment.IsDisabled,
                IsDeleted = r.IsDeleted || r.Apartment.IsDeleted,
                HasConflict = r.HasConflict,
                ConflictId = r.ConflictId,
            }).OrderByDescending(r => r.CheckInDate).ThenBy(r => r.Id);

            var response = await dtoQuery.ToPagedResponseAsync(filter.PageNumber, filter.PageSize);
            return Result<PagedResponse<ReservationListingDto>>.Ok(response);
        }

        public async Task<Result<PagedResponse<ReservationListingDto>>> GetByUserIdPast(Guid userId, UserReservationsQueryParameters filter)
        {
            var today = ArgentinaDate.Today();
            var query = _db.Reservations
                .AsNoTracking()
                .IgnoreQueryFilters()
                .Where(r => r.AppUserId == userId && r.CheckOutDate <= today);

            if (filter.State != 0 && filter.State != ReservationState.PaymentPending)
                query = query.Where(r => r.State == filter.State);

            var dtoQuery = query.Select(r => new ReservationListingDto
            {
                Id = r.Id,
                CheckInDate = r.CheckInDate,
                CheckOutDate = r.CheckOutDate,
                ApartmentId = r.ApartmentId,
                ReservationState = r.State,
                ApartmentName = r.Apartment.Name,
                IsApartmentDisabled = r.Apartment.IsDisabled,
                IsDeleted = r.IsDeleted || r.Apartment.IsDeleted,
                HasConflict = r.HasConflict,
                ConflictId = r.ConflictId,
            }).OrderByDescending(r => r.CheckInDate).ThenBy(r => r.Id);


            var response = await dtoQuery.ToPagedResponseAsync(filter.PageNumber, filter.PageSize);
            return Result<PagedResponse<ReservationListingDto>>.Ok(response);
        }




        public async Task<Result<PagedResponse<ReservationDetailDto>>> GetAllForAdmin(AdminReservationParameterQuery filter)
        {
            var today = ArgentinaDate.Today();

            IQueryable<Reservation> query = _db.Reservations
                .AsNoTracking();

            query = filter.DateFilter switch
            {
                FilterType.Future => query.Where(r => r.CheckOutDate >= today),
                FilterType.Past => query.Where(r => r.CheckOutDate < today),
                _ => query
            };

            if (filter.State != 0)
                query = query.Where(r => r.State == filter.State);

            if (filter.IncludeDeleted)
                query = query.IgnoreQueryFilters();
            else query = query.Where(r => !r.IsDeleted && !r.Apartment.IsDeleted && !r.AppUser.IsDeleted);

            var response = await query
                .Include(r => r.Apartment)
                .Include(r => r.AppUser)
                .Include(r => r.Payments)
                .OrderByDescending(r => r.CheckInDate)
                .ThenBy(r => r.Id)
                .Select(r => r.ToReservationDetailDto())
                .ToPagedResponseAsync(filter.PageNumber, filter.PageSize);

            return Result<PagedResponse<ReservationDetailDto>>.Ok(response);
        }

        public async Task<bool> DatesAreInvalid(DateOnly checkOutDate, DateOnly checkInDate, Guid apartmentId, Guid? excludeReservationId = null)
        {
            /*
                excludeReservationId
                Es para el momento de editar reserva propia. Si queremos buscar reservas ya confirmadas en las nuevas fechas seleccionadas, hay que exlcuir 
                la reserva actual.
             */
            var checkIn = checkInDate;
            var checkOut = checkOutDate;

            if (checkOut <= checkIn)
                return true;

            return await _db.Reservations.AnyAsync(r =>
                r.ApartmentId == apartmentId &&
                (excludeReservationId == null || r.Id != excludeReservationId) &&
                (r.State == ReservationState.ConfirmedPaymentComplete ||
                 r.State == ReservationState.ConfirmedPaymentIncomplete ||
                 r.State == ReservationState.PaymentPending) &&
                r.CheckInDate < checkOut && r.CheckOutDate > checkIn
            );
        }

        public async Task<Result<Reservation>> CreateReservation(DateOnly checkInDate, DateOnly checkOutDate, Guid apartmentId, Guid userId)
        {
            var apartmentIsDisabled = await _apartmentRepository.ApartmentIsDisabled(apartmentId);
            if (apartmentIsDisabled) return Result<Reservation>.Fail("No se puede efectuar un pago sobre un departmento deshabilitado.");


            var datesInvalid = await DatesAreInvalid(checkOutDate, checkInDate, apartmentId);
            if (datesInvalid) return Result<Reservation>.Fail("Las fechas son inválidas, o alguien ya confirmó una reserva en el plazo que quiere reservar.");

            //var reservation = new Reservation
            //{
            //    Id = Guid.NewGuid(),
            //    CheckInDate = checkInDate,
            //    CheckOutDate = checkOutDate,
            //    State = ReservationState.PaymentPending,
            //    CreatedAt = DateTime.UtcNow,
            //    UpdatedAt = DateTime.UtcNow,
            //    ApartmentId = apartmentId,
            //    AppUserId = userId
            //};

            //_db.Reservations.Add(reservation);

            //try { await _db.SaveChangesAsync(); }
            //catch (DbUpdateException ex) when (ex.IsOverlap())
            //{
            //    _db.ChangeTracker.Clear();
            //    return Result<Reservation>.Fail("Ya hay una reserva con estas fechas");
            //}
            var creationResult = await _reservationRepository.CreateReservation(Guid.NewGuid(), ReservationState.PaymentPending, checkInDate, checkOutDate, apartmentId, userId);
            if (!creationResult.Success) return creationResult; // -> retorna un tipo Result<Reservation>

            return Result<Reservation>.Ok(creationResult.Value!);
        }

        public async Task<Result<Reservation>> CreateAuthReservation(DateOnly checkInDate, DateOnly checkOutDate, Guid apartmentId, Guid userId)
        {
            var datesInvalid = await DatesAreInvalid(checkOutDate, checkInDate, apartmentId);
            if (datesInvalid) return Result<Reservation>.Fail("Las fechas son inválidas, o alguien ya confirmó una reserva en el plazo que quiere reservar.");


            //var reservation = new Reservation
            //{
            //    Id = Guid.NewGuid(),
            //    CheckInDate = checkInDate,
            //    CheckOutDate = checkOutDate,
            //    State = ReservationState.NotConfirmed,
            //    CreatedAt = DateTime.UtcNow,
            //    UpdatedAt = DateTime.UtcNow,
            //    ApartmentId = apartmentId,
            //    AppUserId = userId
            //};

            //_db.Reservations.Add(reservation);
            //await _db.SaveChangesAsync();

            var creationResult = await _reservationRepository.CreateReservation(Guid.NewGuid(), ReservationState.NotConfirmed, checkInDate, checkOutDate, apartmentId, userId);
            if (!creationResult.Success) return creationResult; // -> retorna un tipo Result<Reservation>

            return Result<Reservation>.Ok(creationResult.Value!);
        }

        public async Task<Result<ReservationListingDto>> AdminCreateReservationAsync(AdminCreateReservationDto request)
        {
            var apartmentExists = await _db.Apartments.AnyAsync(a => a.Id == request.ApartmentId);
            if (!apartmentExists)
                return Result<ReservationListingDto>.Fail("El departamento no existe.", 404);

            if (request.EndDate <= request.StartDate)
                return Result<ReservationListingDto>.Fail("La fecha de salida no puede ser anterior a la de entrada.");

            var datesInvalid = await DatesAreInvalid(request.EndDate, request.StartDate, request.ApartmentId);
            if (datesInvalid)
                return Result<ReservationListingDto>.Fail("Ya hay una reserva con estas fechas.");

            Guid userId;

            if (request.IsRegisteredUser)
            {
                if (request.UserId == null)
                    return Result<ReservationListingDto>.Fail("El usuario registrado es obligatorio.");

                var registeredUserExists = await _db.AppUsers.AnyAsync(u => u.Id == request.UserId.Value);
                if (!registeredUserExists)
                    return Result<ReservationListingDto>.Fail("El usuario no existe.", 404);

                userId = request.UserId.Value;
            }
            else
            {
                if (request.GuestUserInfo == null)
                    return Result<ReservationListingDto>.Fail("La información del usuario Guest es obligatoria.");

                var guestInfo = request.GuestUserInfo;

                var guestUser = new AppUser
                {
                    Id = Guid.NewGuid(),
                    Name = guestInfo.FirstName,
                    LastName = guestInfo.LastName,
                    Telefono = guestInfo.Telefono,
                    Email = guestInfo.Email,
                    PwdHash = null,
                    Usertype = UserType.Guest
                };

                var validation = await _userService.ValidateUser(guestUser);
                if (!validation.Success)
                    return Result<ReservationListingDto>.Fail(validation.Error!);

                _db.AppUsers.Add(guestUser);
                userId = guestUser.Id;
            }

            var reservationId = Guid.NewGuid();
            var creationResult = await _reservationRepository.CreateReservation(reservationId, ReservationState.ConfirmedPaymentIncomplete, request.StartDate, request.EndDate, request.ApartmentId, userId);
            if (!creationResult.Success) return Result<ReservationListingDto>.Fail(creationResult.Error!); // -> se llama db.SaveChanges asi que se guarda cualquier cosa anterior

            await MarkConflictingRange(request.StartDate, request.EndDate, reservationId, creationResult.Value!.ApartmentId);

            return Result<ReservationListingDto>.Ok(creationResult.Value!.ToListingDto()!);

            //var reservation = new Reservation
            //{
            //    Id = Guid.NewGuid(),
            //    CheckInDate = request.StartDate,
            //    CheckOutDate = request.EndDate,
            //    State = ReservationState.ConfirmedPaymentIncomplete,
            //    CreatedAt = DateTime.UtcNow,
            //    UpdatedAt = DateTime.UtcNow,
            //    ApartmentId = request.ApartmentId,
            //    AppUserId = userId
            //};

            //_db.Reservations.Add(reservation);

            //try
            //{
            //    await _db.SaveChangesAsync();
            //}
            //catch (DbUpdateException ex) when (ex.IsOverlap())
            //{
            //    _db.ChangeTracker.Clear();
            //    return Result<Reservation>.Fail("Ya hay una reserva con estas fechas.");
            //}

            //return Result<Reservation>.Ok(reservation);
        }


        /* USED ON EDITING OWN RESERVATION METHODS */
        public async Task<Result<Reservation>> ValidateReservation(DateOnly newEndDate, DateOnly newStartDate, Guid reservationId, Guid userId)
        {
            var reservation = await _db.Reservations
                .Include(r => r.Apartment)
                .Include(r => r.AppUser)
                .FirstOrDefaultAsync(r => r.Id == reservationId);
            if (reservation == null) return Result<Reservation>.Fail("La reserva no existe", 404);


            var apartmentIsDisabled = await _apartmentRepository.ApartmentIsDisabled(reservation.ApartmentId);
            if (apartmentIsDisabled) return Result<Reservation>.Fail("No se puede efectuar un pago sobre un departmento deshabilitado.");

            if (newEndDate <= newStartDate)
                return Result<Reservation>.Fail("La fecha de salida no puede ser anterior a la de entrada.");

            if (newStartDate < ArgentinaDate.Today())
                return Result<Reservation>.Fail("La nueva fecha de entrada no puede estar en el pasado.");

            if (reservation.AppUserId != userId) return Result<Reservation>.Fail("Esta reserva no le pertenece.", 403);

            if (reservation.State == ReservationState.Cancelled || reservation.State == ReservationState.PaymentPending)
                return Result<Reservation>.Fail("Esta reserva no se puede modificar. Hay un pago pendiente o esta cancelada.");

            // la reserva solo se puede modificar hasta 24 horas antes de que entre?
            if (ArgentinaDate.IsWithin24HoursOfCheckIn(reservation.CheckInDate))
                return Result<Reservation>.Fail("No puede modificar su reserva cuando faltan menos de 24 horas para que comience.");

            // checkear fechas
            var datesInvalid = await DatesAreInvalid(newEndDate, newStartDate, reservation.ApartmentId, reservation.Id);
            if (datesInvalid) return Result<Reservation>.Fail("Las fechas son inválidas, o alguien ya confirmó una reserva en el plazo que quiere reservar.");

            return Result<Reservation>.Ok(reservation);
        }


        public async Task<Result<ReservationDetailDto>> EditOwnReservation(EditOwnReservationRequestNoPaymentDto request, Reservation reservation, Guid userId)
        {

            if (reservation.State == ReservationState.ConfirmedPaymentComplete)
            {
                var adminMail = await _adminFetcherService.GetAdminEmail();
                var totalPayed = await _db.Payments
                    .Where(p => p.ReservationId == reservation.Id && p.PaymentStatus == Models.Enums.PaymentStatus.Approved)
                    .SumAsync(p => p.Amount);
                var newTotal = (request.NewEndDate.DayNumber - request.NewStartDate.DayNumber) * reservation.Apartment.Price;

                var owed = totalPayed - newTotal;

                if (owed > 0)
                {
                    // registrar el cambio en la db
                    var newPayment = new Payment
                    {
                        Amount = -owed,
                        IsManual = true,
                        IsSign = false,
                        IsRefund = true,
                        PaymentDate = DateTime.UtcNow,
                        PaymentStatus = PaymentStatus.Approved,
                        ReservationId = reservation.Id,
                        AppUserId = userId
                    };
                    _db.Payments.Add(newPayment);
                    await _db.SaveChangesAsync();
                }

                if (owed > 0)
                {
                    // notificar al administrador y usuario
                    var culture = CultureInfo.GetCultureInfo("es-AR");
                    await _mailService.SendMail(
                        MailMessageFormatter.Create(
                            "Revisar devolución por cambio de reserva",
                            "El cliente acortó una reserva que ya estaba pagada. Revisá la diferencia entre el importe abonado y el nuevo costo, y coordiná la devolución correspondiente.",
                            ("Reserva", reservation.Id.ToString()),
                            ("Cliente", $"{reservation.AppUser.Name} {reservation.AppUser.LastName} ({reservation.AppUser.Email})"),
                            ("Fechas anteriores", $"{reservation.CheckInDate.ToString("dd 'de' MMMM 'de' yyyy", culture)} al {reservation.CheckOutDate.ToString("dd 'de' MMMM 'de' yyyy", culture)}"),
                            ("Nuevas fechas", $"{request.NewStartDate.ToString("dd 'de' MMMM 'de' yyyy", culture)} al {request.NewEndDate.ToString("dd 'de' MMMM 'de' yyyy", culture)}"),
                            ("Diferencia calculada", owed.ToString("C", culture))),
                        "Revisar devolución: reserva modificada",
                        adminMail,
                        "Administrador");

                    await _mailService.SendMail(
                        MailMessageFormatter.Create(
                            "Actualizamos tu reserva",
                            "Acortaste una estadía que ya estaba pagada. La diferencia entre lo abonado y el nuevo costo corresponde a una devolución; nuestro equipo se encargará de coordinarla.",
                            ("Reserva", reservation.Id.ToString()),
                            ("Nuevas fechas", $"{request.NewStartDate.ToString("dd 'de' MMMM 'de' yyyy", culture)} al {request.NewEndDate.ToString("dd 'de' MMMM 'de' yyyy", culture)}"),
                            ("Importe de la diferencia", owed.ToString("C", culture))),
                        "Actualización de tu reserva y devolución",
                        reservation.AppUser.Email,
                        $"{reservation.AppUser.Name} {reservation.AppUser.LastName}");
                }
            }


            reservation.CheckInDate = request.NewStartDate;
            reservation.CheckOutDate = request.NewEndDate;
            reservation.UpdatedAt = DateTime.UtcNow;
            await _db.SaveChangesAsync();

            return Result<ReservationDetailDto>.Ok(reservation.ToReservationDetailDto());
        }

        public async Task<Result<ReservationDetailDto>> EditOwnReservationFull(EditOwnReservationRequestPaymentDto request, Reservation reservation, Guid userId)
        {
            // esta confirmado por el controlador que el estado de la reserva es o confirmedpaymentincomplete o confirmedpaymentcomplete, y que las fechas de la reserva son validas
            var totalPayed = await _db.Payments
                .Where(p => p.ReservationId == reservation.Id && p.PaymentStatus == Models.Enums.PaymentStatus.Approved)
                .SumAsync(p => p.Amount);


            /*
             Conseguir nuevo costo total
             */
            decimal apartmentCost = await _db.Apartments
                .Where(a => a.Id == reservation.ApartmentId)
                .Select(a => a.Price)
                .FirstOrDefaultAsync();

            if (apartmentCost == 0) // no se encontro el departamento
                return Result<ReservationDetailDto>.Fail("El departamento para los pagos no existe.");

            var nights = request.NewEndDate.DayNumber - request.NewStartDate.DayNumber;
            var fullCost = nights * apartmentCost;
            var amount = fullCost - totalPayed; // diferencia entre lo pagado y el nuevo total

            if (amount <= 0)
                return Result<ReservationDetailDto>.Fail("No hay nada para cobrar con estas fechas.");

            /*
                Pagar
             */
            CreatePaymentRequest paymentRequest = new()
            {
                TransactionAmount = amount,
                Token = request.Token,
                Installments = request.Installments,
                Payment_Method_Id = request.Payment_Method_Id,
                Payer = request.Payer,
                ReservationId = reservation.Id,
                CheckInDate = request.NewStartDate,
                CheckOutDate = request.NewEndDate
            };
            var paymentResult = await _bankService.CreatePayment(paymentRequest, amount, userId, reservation.Id, isSign: false); // TODO: resolver idempotency (later)
            if (!paymentResult.Success) return Result<ReservationDetailDto>.Fail(paymentResult.Error!);
            var payment = paymentResult.Value!;

            switch (payment.PaymentStatus)
            {
                case Models.Enums.PaymentStatus.Approved:
                    reservation.CheckInDate = request.NewStartDate;
                    reservation.CheckOutDate = request.NewEndDate;
                    reservation.State = ReservationState.ConfirmedPaymentComplete;
                    reservation.UpdatedAt = DateTime.UtcNow;
                    await _db.SaveChangesAsync();

                    var culture = new CultureInfo("es-AR");

                    await _mailService.SendMail(
                        MailMessageFormatter.Create(
                            "¡Tu reserva fue actualizada!",
                            "El pago fue aprobado y aplicamos las nuevas fechas a tu reserva.",
                            ("Reserva", reservation.Id.ToString()),
                            ("Fechas", $"{reservation.CheckInDate.ToString("dd 'de' MMMM 'de' yyyy", culture)} al {reservation.CheckOutDate.ToString("dd 'de' MMMM 'de' yyyy", culture)}"),
                            ("Ingreso", $"{reservation.CheckInDate.ToString("dd 'de' MMMM 'de' yyyy", culture)}, por la tarde"),
                            ("Salida", $"{reservation.CheckOutDate.ToString("dd 'de' MMMM 'de' yyyy", culture)}, por la mañana"),
                            ("Importe aprobado", payment.Amount.ToString("C", culture))),
                        "Reserva actualizada: fechas y pago confirmados",
                        request.Payer.Email,
                        null
                    );

                    var adminMail = await _adminFetcherService.GetAdminEmail();
                    await _mailService.SendMail(
                        MailMessageFormatter.Create(
                            "Se actualizaron las fechas de una reserva",
                            "El cliente pagó el importe correspondiente y se aplicaron las nuevas fechas.",
                            ("Reserva", reservation.Id.ToString()),
                            ("Usuario", userId.ToString()),
                            ("Correo del cliente", request.Payer.Email),
                            ("Nuevas fechas", $"{reservation.CheckInDate.ToString("dd 'de' MMMM 'de' yyyy", culture)} al {reservation.CheckOutDate.ToString("dd 'de' MMMM 'de' yyyy", culture)}"),
                            ("Ingreso", $"{reservation.CheckInDate.ToString("dd 'de' MMMM 'de' yyyy", culture)}, por la tarde"),
                            ("Salida", $"{reservation.CheckOutDate.ToString("dd 'de' MMMM 'de' yyyy", culture)}, por la mañana"),
                            ("Importe aprobado", payment.Amount.ToString("C", culture))),
                        "Reserva modificada: pago aprobado",
                        adminMail,
                        "Administrador"
                    );

                    await MarkConflictingRange(request.NewStartDate, request.NewEndDate, reservation.Id, reservation.ApartmentId);


                    return Result<ReservationDetailDto>.Ok(reservation.ToReservationDetailDto());

                case Models.Enums.PaymentStatus.Rejected or Models.Enums.PaymentStatus.Cancelled:
                    await _db.SaveChangesAsync(); // registra el intento fallido
                    return Result<ReservationDetailDto>.Fail("El pago fue rechazado. Sus fechas no fueron modificadas.");

                default: // Pending, in_process, authorized
                    payment.PendingCheckInDate = request.NewStartDate;
                    payment.PendingCheckOutDate = request.NewEndDate;
                    payment.PreviousReservationState = reservation.State;
                    reservation.State = ReservationState.PaymentPending;
                    reservation.UpdatedAt = DateTime.UtcNow;
                    await _db.SaveChangesAsync();
                    // la reserva queda con las fechas viejas; el webhook las aplica si el pago se aprueba
                    return Result<ReservationDetailDto>.Ok(reservation.ToReservationDetailDto());
            }
        }


        public async Task<Result<ReservationDetailDto>> CancelReservation(Guid reservationId, Guid userId)
        {
            var user = await _db.AppUsers.FirstOrDefaultAsync(u => u.Id == userId);
            if (user == null)
                return Result<ReservationDetailDto>.Fail("Usuario no encontrado.", 401);

            var reservation = await _db.Reservations
                .Include(r => r.Payments)
                .FirstOrDefaultAsync(r => r.Id == reservationId);
            if (reservation == null)
                return Result<ReservationDetailDto>.Fail("No se encontró la reserva.", 404);

            // dueño o el que hizo la reserva puede cancelarla
            if (user.Usertype != UserType.Admin && reservation.AppUserId != userId)
                return Result<ReservationDetailDto>.Fail("No tenés permiso para cancelar esta reserva.", 403);

            if (reservation.State == ReservationState.Cancelled)
                return Result<ReservationDetailDto>.Fail("La reserva ya está cancelada.", 400);

            if (ArgentinaDate.IsWithin24HoursOfCheckIn(reservation.CheckInDate))
                return Result<ReservationDetailDto>.Fail(
                    $"No se puede cancelar: faltan menos de 24 hs para el check-in ({reservation.CheckInDate:dd/MM/yyyy}).",
                    400);

            var pagosAprobados = reservation.Payments
                .Where(p => p.PaymentStatus == Models.Enums.PaymentStatus.Approved)
                .ToList();

            var senaRetenida = pagosAprobados.Where(p => p.IsSign).Sum(p => p.Amount);
            var montoADevolver = pagosAprobados.Where(p => !p.IsSign).Sum(p => p.Amount);

            //    Ejemplo para notificacion:
            //    if (montoADevolver > 0)
            //        await _notificationService.NotifyAdminRefundAsync(reservationId, montoADevolver);

            // (soft delete)
            reservation.State = ReservationState.Cancelled;
            reservation.UpdatedAt = DateTime.UtcNow;

            await UnmarkConflictingRange(reservation.CheckInDate, reservation.CheckOutDate, reservation.Id);


            await _db.SaveChangesAsync();

            return Result<ReservationDetailDto>.Ok(reservation.ToReservationDetailDto());
        }

        public async Task<Result<ReservationDetailDto>> AdminCancelReservationAsync(Guid reservationId)
        {
            var reservation = await _db.Reservations
                .Include(r => r.Payments)
                .FirstOrDefaultAsync(r => r.Id == reservationId);
            if (reservation == null)
                return Result<ReservationDetailDto>.Fail("No se encontró la reserva.", 404);

            if (reservation.State == ReservationState.Cancelled)
                return Result<ReservationDetailDto>.Fail("La reserva ya está cancelada.", 400);

            if (ArgentinaDate.IsPast(reservation.CheckOutDate))
                return Result<ReservationDetailDto>.Fail("No se pueden cancelar reservas pasadas.");

            if (ArgentinaDate.IsAfterCheckInStart(reservation.CheckInDate))
                return Result<ReservationDetailDto>.Fail($"No se puede cancelar: la reserva ya comenzó ({reservation.CheckInDate:dd/MM/yyyy}).");

            reservation.State = ReservationState.Cancelled;
            reservation.UpdatedAt = DateTime.UtcNow;

            await UnmarkConflictingRange(reservation.CheckInDate, reservation.CheckOutDate, reservation.Id);


            await _db.SaveChangesAsync();

            return Result<ReservationDetailDto>.Ok(reservation.ToReservationDetailDto());
        }

        public async Task<Result<PagedResponse<ReservationDetailDto>>> ListReservationsByApartmentAdmin(Guid apartmentId, AdminReservationParameterQuery filter)
        {
            var today = ArgentinaDate.Today();
            IQueryable<Reservation> query = _db.Reservations
                .Where(r => r.ApartmentId == apartmentId)
                .AsNoTracking()
                .IgnoreQueryFilters();

            query = filter.DateFilter switch
            {
                FilterType.Future => query.Where(r => r.CheckOutDate >= today),
                FilterType.Past => query.Where(r => r.CheckOutDate < today),
                _ => query
            };

            if (filter.State != 0)
                query = query.Where(r => r.State == filter.State);

            if (filter.IncludeDeleted)
                query = query.IgnoreQueryFilters();
            else query = query.Where(r => !r.IsDeleted && !r.Apartment.IsDeleted && !r.AppUser.IsDeleted);

            var response = await query
                .Include(r => r.Apartment)
                .Include(r => r.AppUser)
                .Include(r => r.Payments)
                .OrderByDescending(r => r.CheckInDate).ThenBy(r => r.Id)
                .IgnoreQueryFilters()
                .Select(r => r.ToReservationDetailDto())
                .ToPagedResponseAsync(filter.PageNumber, filter.PageSize);


            return Result<PagedResponse<ReservationDetailDto>>.Ok(response);
        }

        public async Task<Result<PagedResponse<ReservationDetailDto>>> ListReservationsByUserAdmin(Guid userId, AdminReservationParameterQuery filter)
        {
            var today = ArgentinaDate.Today();
            IQueryable<Reservation> query = _db.Reservations
                .Where(r => r.AppUserId == userId)
                .AsNoTracking()
                .IgnoreQueryFilters();

            query = filter.DateFilter switch
            {
                FilterType.Future => query.Where(r => r.CheckOutDate >= today),
                FilterType.Past => query.Where(r => r.CheckOutDate < today),
                _ => query
            };

            if (filter.State != 0)
                query = query.Where(r => r.State == filter.State);

            if (filter.ApartmentId.HasValue)
                query = query.Where(r => r.ApartmentId == filter.ApartmentId.Value);

            if (filter.IncludeDeleted)
                query = query.IgnoreQueryFilters();
            else query = query.Where(r => !r.IsDeleted && !r.Apartment.IsDeleted && !r.AppUser.IsDeleted);

            var response = await query
                .Include(r => r.Apartment)
                .Include(r => r.AppUser)
                .Include(r => r.Payments)
                .OrderByDescending(r => r.CheckInDate).ThenBy(r => r.Id)
                .IgnoreQueryFilters()
                .Select(r => r.ToReservationDetailDto())
                .ToPagedResponseAsync(filter.PageNumber, filter.PageSize);

            return Result<PagedResponse<ReservationDetailDto>>.Ok(response);
        }

        public async Task MarkConflictingRange(DateOnly checkInDate, DateOnly checkOutDate, Guid reservationId, Guid apartmentId)
        {
            await _db.Reservations
                .Where(r =>
                    r.ApartmentId == apartmentId &&
                    r.State == ReservationState.NotConfirmed &&
                    r.CheckOutDate > checkInDate &&
                    r.CheckInDate < checkOutDate &&
                    r.Id != reservationId) // no incluir a la reserva actual (que no conflictue con si misma)
                .ExecuteUpdateAsync(setters => setters
                    .SetProperty(r => r.HasConflict, true)
                    .SetProperty(r => r.ConflictId, reservationId)
                );
        }

        public async Task UnmarkConflictingRange(DateOnly checkInDate, DateOnly checkOutDate, Guid reservationId)
        {
            await _db.Reservations
                .Where(r => r.ConflictId == reservationId)
                .ExecuteUpdateAsync(setters => setters
                    .SetProperty(r => r.HasConflict, false)
                    .SetProperty(r => r.ConflictId, (Guid?)null)
                );
        }

        public async Task<Result<ReservationDetailDto>> UncancelReservationAdmin(Guid reservationId)
        {
            var reservation = await _db.Reservations.FindAsync(reservationId);
            if (reservation == null) return Result<ReservationDetailDto>.Fail("No se encontro la reserva");

            if (reservation.State != ReservationState.Cancelled)
                return Result<ReservationDetailDto>.Fail("La reserva no se encuentra cancelada");

            if (ArgentinaDate.IsAfterCheckInStart(reservation.CheckInDate))
                return Result<ReservationDetailDto>.Fail("No puede descancelar una reserva después de que comienze.");

            var datesAreInvalid = await DatesAreInvalid(reservation.CheckOutDate, reservation.CheckInDate, reservation.ApartmentId, reservation.Id);
            if (datesAreInvalid)
            {
                // mark as conflicting so the frontend user can get a more descriptive error message
                // get the offending reservation
                var conflictingReservation = await _db.Reservations
                   .Where(r =>
                       r.ApartmentId == reservation.ApartmentId &&
                       (r.State == ReservationState.ConfirmedPaymentComplete ||
                       r.State == ReservationState.ConfirmedPaymentIncomplete ||
                       r.State == ReservationState.PaymentPending) &&
                       r.CheckOutDate > reservation.CheckInDate &&
                       r.CheckInDate < reservation.CheckOutDate &&
                       r.Id != reservationId) // no incluir a la reserva actual (que no conflictue con si misma)
                   .Select(r => r.Id)
                   .FirstOrDefaultAsync();

                reservation.HasConflict = true;
                reservation.ConflictId = conflictingReservation == Guid.Empty ? null : conflictingReservation;
                await _db.SaveChangesAsync();

                return Result<ReservationDetailDto>.Fail("Alguien ya reservo el departamento de la reserva en sus fechas de entrada y salida");
            }

            // change the state
            // get payments
            var payments = await _db.Payments
                .Where(p => p.ReservationId == reservation.Id)
                .Select(p => new { p.ReservationId, p.IsSign, p.Amount, p.PaymentStatus })
                .ToListAsync();

            var successfulPayments = payments
                .Where(p => p.PaymentStatus == PaymentStatus.Approved)
                .ToList();

            var onlyPayedSign = successfulPayments.Any(p => p.IsSign) && successfulPayments.Count == 1;
            var hasPendingPayment = payments.Any(p => p.PaymentStatus == PaymentStatus.Pending);

            var fullCost = await _priceCalculationService.GetFullPrice(reservation.ApartmentId, reservation.CheckInDate, reservation.CheckOutDate);
            if (!fullCost.Success) return Result<ReservationDetailDto>.Fail(fullCost.Error!);
            var paymentSum = successfulPayments.Sum(p => p.Amount);

            // TODO: TRANSACTION

            // checks
            if (payments.Count == 0) reservation.State = ReservationState.NotConfirmed;
            else if (hasPendingPayment) reservation.State = ReservationState.PaymentPending;
            else if (onlyPayedSign) reservation.State = ReservationState.ConfirmedPaymentIncomplete;
            else if (paymentSum == fullCost.Value) reservation.State = ReservationState.ConfirmedPaymentComplete;
            else return Result<ReservationDetailDto>.Fail("Los pagos no tienen un formato correcto. Esta reserva no se puede descancelar");

            // marcar como reservado todo este espacio
            if (reservation.State != ReservationState.NotConfirmed)
                await MarkConflictingRange(reservation.CheckInDate, reservation.CheckOutDate, reservation.Id, reservation.ApartmentId);

            // como se confirmo que la reserva tiene fechas validas, podemos actualizar los campos de conflicto
            if (reservation.HasConflict)
            {
                reservation.HasConflict = false;
                reservation.ConflictId = null;
            }

            try { await _db.SaveChangesAsync(); }
            catch (DbUpdateException ex) when (ex.IsOverlap())
            {
                _db.ChangeTracker.Clear();
                return Result<ReservationDetailDto>.Fail("Ya hay una reserva con estas fechas");
            }

            return Result<ReservationDetailDto>.Ok(reservation.ToReservationDetailDto());
        }

        public async Task SendReminderMails()
        {
            var today = ArgentinaDate.Today();
            var reservations = await _db.Reservations
                .Include(r => r.AppUser)
                .Where(r =>
                    !r.ReminderSent &&
                    (r.State == ReservationState.ConfirmedPaymentComplete ||
                     r.State == ReservationState.ConfirmedPaymentIncomplete) &&
                    r.CheckInDate >= today &&
                    r.CheckInDate <= today.AddDays(1))
                .ToListAsync();

            foreach (var reservation in reservations)
            {
                if (!ArgentinaDate.IsWithin24HoursOfCheckIn(reservation.CheckInDate))
                    continue;

                var culture = CultureInfo.GetCultureInfo("es-AR");
                var checkIn = reservation.CheckInDate.ToString("dd 'de' MMMM 'de' yyyy", culture);

                await _mailService.SendMail(
                    MailMessageFormatter.Create(
                        "Faltan menos de 24 horas para tu check-in",
                        $"Te recordamos que faltan menos de 24 horas para el ingreso a tu reserva. Te esperamos el {checkIn} a partir de las 15:00.",
                        ("Reserva", reservation.Id.ToString()),
                        ("Check-in", $"{checkIn} a partir de las 15:00")),
                    "Recordatorio: tu check-in es en menos de 24 horas",
                    reservation.AppUser.Email,
                    reservation.AppUser.Name);

                reservation.ReminderSent = true;
            }

            await _db.SaveChangesAsync();
        }

    }
}

