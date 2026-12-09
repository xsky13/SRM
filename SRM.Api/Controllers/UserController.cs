using MercadoPago.Resource.User;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using SRM.Api.Models.Dto.Code;
using SRM.Api.Models.Dto.User;
using SRM.Api.Models.Entities;
using SRM.Api.Models.Enums;
using SRM.Api.Models.Pagination;
using SRM.Api.Services.Interfaces;
using SRM.Api.Utils.Extensions;
using System.Security.Claims;

namespace SRM.Api.Controllers
{
    // quick for getting more than just email
    public record UserReservationsQuery(string Email, bool SearchAccounts = false);


    [ApiController]
    [Route("api/[controller]")]
    public class UserController(IAuthService _authService, IUserService _userService, IAdminFetcherService _admin, IVerificationCodeService _verificationCodeService) : ControllerBase
    {
        [Authorize]
        [HttpGet("me")]
        public async Task<ActionResult<UserListingDto>> GetUser()
        {
            var userIdClaim = User.FindFirst(ClaimTypes.NameIdentifier)?.Value;
            Guid? userId = Guid.TryParse(userIdClaim, out var parsedUserId)
                ? parsedUserId
                : null;

            var response = await _userService.GetUser(parsedUserId);

            return response.ToActionResult();
        }

        [Authorize]
        [HttpGet("{id}")]
        public async Task<ActionResult<UserListingDto>> GetUserById(string id)
        {
            if (!Guid.TryParse(id, out var userId))
                return BadRequest(new { Error = "El ID del usuario no es válido."});

            var response = await _userService.GetUserById(userId);
            return response.ToActionResult();
        }

        [Authorize]
        [HttpGet("list")]
        public async Task<ActionResult<PagedResponse<UserListingDto>>> ListUsers([FromQuery] UserQueryParams filter)
        {
            if (!User.IsInRole(UserType.Admin.ToString()))
                return Forbid();

            var response = await _userService.ListUsers(filter);
            return Ok(response);
        }

        [Authorize]
        [HttpGet("search")]
        public async Task<ActionResult<PagedResponse<UserSearchDto>>> SearchUsers([FromQuery] UserQueryParams filter, string? query)
        {
            if (!User.IsInRole(UserType.Admin.ToString()))
                return Forbid();

            var response = await _userService.SearchUsersAsync(query, filter);
            return response.ToActionResult();
        }


        /* CHECK IF A USER HAS RESERVATIONS. used when registering, and informing the user that the accounts will connect*/
        [HttpGet("has-reservations")]
        public async Task<ActionResult<bool>> CheckUserReservations([FromQuery] UserReservationsQuery query)
        {
            var userHasReservations = await _userService.UserWithEmailHasReservations(query.Email, query.SearchAccounts ? UserType.User : UserType.Guest);
            return Ok(userHasReservations);
        }

        [HttpPost("register/send-code")]
        [EnableRateLimiting("send-code")]
        public async Task<ActionResult<VerificationCode>> SendCode([FromBody] SendCodeRequest request) =>
            (await _verificationCodeService.SendCode(request.Email, request.CheckEmailFirst)).ToActionResult();

        [HttpPost("password/forgot")]
        [EnableRateLimiting("send-code")]
        public async Task<ActionResult> SendPasswordResetCode([FromBody] SendCodeRequest request)
        {
            var result = await _authService.SendPasswordResetCode(request.Email);
            if (!result.Success) return BadRequest(new { Error = result.Error });

            return Ok(new { Message = "Si existe una cuenta asociada a ese email, recibirás un código para restablecer tu contraseña." });
        }

        [HttpPost("password/validate-code")]
        [EnableRateLimiting("send-code")]
        public async Task<ActionResult<bool>> ValidatePasswordResetCode([FromBody] VerifyPasswordResetCodeRequestDto request)
        {
            var result = await _authService.ValidatePasswordResetCode(request.Email, request.Code);
            return result.ToActionResult();
        }

        [HttpPost("password/reset")]
        [EnableRateLimiting("send-code")]
        public async Task<ActionResult<bool>> ResetPassword([FromBody] ResetPasswordRequestDto request)
        {
            var result = await _authService.ResetPassword(request.Email, request.Code, request.NewPwd);
            return result.ToActionResult();
        }

        [HttpPost("register")]
        public async Task<ActionResult<string>> RegisterUser([FromBody] CreateUserRequestDto request)
        {
            // retorna el token
            var result = await _authService.RegisterUser(request.FirstName, request.LastName, request.Telefono, request.Email, request.Pwd, request.Code);
            if (!result.Success) return BadRequest(new { Error = result.Error });

            Response.Cookies.Append("X-Access-Token", result.Value!, new CookieOptions
            {
                HttpOnly = true,
                Secure = true,
                SameSite = SameSiteMode.None,
                Path = "/",
                Expires = DateTimeOffset.UtcNow.AddDays(7)
            });

        #if DEBUG
            return Ok(new { Token = result.Value });
        #else
            return Ok();
        #endif
        }

        [HttpPost("login")]
        public async Task<ActionResult<string>> LoginUser([FromBody] LoginUserRequestDto request)
        {
            // retorna el token
            var result = await _authService.LoginUser(request.Email, request.Pwd);
            if (!result.Success) return BadRequest(new { Error = result.Error });

            Response.Cookies.Append("X-Access-Token", result.Value!, new CookieOptions
            {
                HttpOnly = true,
                Secure = true,
                SameSite = SameSiteMode.None,
                Path = "/",
                Expires = DateTimeOffset.UtcNow.AddDays(7)
            });

            #if DEBUG
                return Ok(new { Token = result.Value });
            #else
                return Ok();
            #endif
        }


        [Authorize]
        [HttpPut("email/send-code")]
        public async Task<ActionResult<bool>> SendCodeForEmailReset([FromBody] ChangeEmailRequestDto request)
        {
            var userId = User.GetUserId();
            if (userId == null) return Unauthorized();

            var result = await _userService.SendCodeForEmailUpdate(userId.Value, request.Email);
            return result.ToActionResult();
        }

        [Authorize]
        [HttpPut("email/change")]
        public async Task<ActionResult<bool>> ChangeEmail([FromBody] ChangeEmailWithCodeRequest request)
        {
            var userId = User.GetUserId();
            if (userId == null) return Unauthorized();

            var result = await _userService.UpdateEmail(userId.Value, request.Email, request.Code);
            return result.ToActionResult();
        }

        [Authorize]
        [HttpPut]
        public async Task<ActionResult<UserListingDto>> UpdateUser([FromBody] UserUpdateOwnAccountRequestDto request)
        {
            var userId = User.GetUserId();
            if (userId == null) return Unauthorized();

            var response = await _userService.UpdateUserExcludingEmail(userId.Value, request);
            return response.ToActionResult();
        }

        [Authorize(Roles = "Admin")]
        [HttpPut("{id:guid}")]
        public async Task<ActionResult<UserListingDto>> AdminUpdateUser([FromBody] UpdateUserRequestDto request, Guid id)
        {
            if (!User.IsInRole(UserType.Admin.ToString()))
                return Forbid();

            var response = await _userService.UpdateUser(id, request);
            return response.ToActionResult();
        }

        [Authorize(Roles = "Admin")]
        [HttpPut("admin/password/{id:guid}")]
        public async Task<ActionResult<bool>> AdminUpdateUserPassword([FromBody] UpdateUserPasswordRequestAdminDto request, Guid id)
        {
            if (!User.IsInRole(UserType.Admin.ToString()))
                return Forbid();

            var response = await _userService.UpdatePasswordAdmin(request.NewPwd, id);
            return response.ToActionResult();
        }

        [Authorize]
        [HttpPut("password")]
        public async Task<ActionResult<bool>> UpdateUserPassword([FromBody] UpdateUserPasswordRequestDto request)
        {
            var userId = User.GetUserId();
            if (userId == null) return Unauthorized();

            var response = await _userService.UpdatePassword(request.NewPwd, request.OldPwd, userId.Value);
            return response.ToActionResult();
        }

        [Authorize]
        [HttpDelete]
        public async Task<ActionResult> DeleteUser()
        {
            var userId = User.GetUserId();
            if (userId == null) return BadRequest(new { Error = "Id de usuario nulo." });

            if (User.IsInRole(UserType.Admin.ToString()))
                return BadRequest(new { Error = "Como administrador, no puede eliminar su cuenta." });

            var userCanDeleteAccount = await _userService.UserCanDeleteAccount(userId.Value);
            if (!userCanDeleteAccount.Success) return BadRequest(new { Error = userCanDeleteAccount.Error });

            await _userService.DeleteUser(userId.Value);
            return Ok(new { Success = true });
        }

        [Authorize]
        [HttpPost("logout")]
        public async Task<ActionResult> Logout()
        {
            //Response.Cookies.Delete("X-Access-Token");
            Response.Cookies.Delete("X-Access-Token", new CookieOptions
            {
                HttpOnly = true,
                Secure = true,
                SameSite = SameSiteMode.None,
                Path = "/api/user"
            });
            Response.Cookies.Delete("X-Access-Token", new CookieOptions
            {
                HttpOnly = true,
                Secure = true,
                SameSite = SameSiteMode.None,
                Path = "/"
            });
            return Ok();
        }


        [HttpGet("admin_email")]
        public async Task<ActionResult<string>> GetAdminMail()
        {
            var response = await _admin.GetAdminEmail();
            return Ok(response);
        }

        [HttpGet("admin_telefono")]
        public async Task<ActionResult<string>> GetAdminTelefono()
        {
            var response = await _admin.GetAdminTelephone();
            return response.ToActionResult();
        }

    }
}
