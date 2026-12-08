using Api.Utilities;
using Api.Filters;
using FluentValidation;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Options;
using Api.Configuration;
using System.Net;
using YorubaOrganization.Application.Services;
using YorubaOrganization.Core.Dto.Request;
using YorubaOrganization.Core.Dto.Response;

namespace Api.Controllers.Names
{
    [Route("api/v1/[controller]")]
    [ApiController]
    [SkipInvalidModelStateLogging]
    [Authorize(Policy = "AdminAndLexicographers")]
    public class AuthController : ControllerBase
    {
        private readonly UserService _userService;
        private readonly IValidator<CreateUserDto> _userValidator;
        private readonly IValidator<UpdateUserDto> _updateUserValidator;
        private readonly InactiveUsersConfig _inactiveUsersConfig;

        public AuthController(
            UserService userService, 
            IValidator<CreateUserDto> userValidator,
            IValidator<UpdateUserDto> updateUserValidator,
            IOptions<InactiveUsersConfig> inactiveUsersConfig)
        {
            _inactiveUsersConfig = inactiveUsersConfig.Value;
            _userService = userService;
            _userValidator = userValidator;
            _updateUserValidator = updateUserValidator;
        }

        [HttpGet("meta")]
        [ProducesResponseType(typeof(Dictionary<string, int>), (int)HttpStatusCode.OK)]
        public async Task<IActionResult> CountUsers()
        {
            Dictionary<string, int> result = new()
            {
                { "totalUsers", await _userService.CountUsers() },
                { "disableAfterDays", _inactiveUsersConfig.DisableAfterDays }
            };
            return Ok(result);
        }

        [HttpPost("login")]
        [ProducesResponseType(typeof(UserDto), (int)HttpStatusCode.OK)]
        public async Task<IActionResult> Login()
        {
            var theUser = await _userService.GetUserByEmail(User.Identity!.Name!);
            var userDetails = new UserDto(theUser.Email!, theUser.Email, [.. theUser.Roles]);

            return Ok(userDetails);
        }

        [HttpPost("create")]
        [ProducesResponseType(typeof(Dictionary<string, string>), (int)HttpStatusCode.Created)]
        [Authorize(Policy = "AdminOnly")]
        public async Task<IActionResult> Create([FromBody] CreateUserDto createUserDto)
        {
            var result = await _userValidator.ValidateAsync(createUserDto);
            if (!result.IsValid)
            {
                result.AddToModelState(ModelState);
                return BadRequest(ModelState);
            }

            var existingUser = await _userService.GetUserByEmail(createUserDto.Email!);

            if (existingUser != null)
            {
                return BadRequest(ResponseHelper.GetResponseDict("This user already exists"));
            }

            _ = await _userService.CreateUser(createUserDto);

            return Ok(ResponseHelper.GetResponseDict("success"));
        }

        [HttpDelete("users/{email}")]
        [ProducesResponseType(typeof(Dictionary<string, string>), (int)HttpStatusCode.OK)]
        [Authorize(Policy = "AdminOnly")]
        public async Task<IActionResult> Delete(string email)
        {
            bool isDeleted = await _userService.DeleteBy(email);

            if (isDeleted)
            {
                return Ok(ResponseHelper.GetResponseDict("Name deleted successfully."));
            }

            return BadRequest(ResponseHelper.GetResponseDict("Delete failed: User not found."));
        }

        [HttpPatch("users/{email}")]
        [ProducesResponseType(typeof(Dictionary<string, string>), (int)HttpStatusCode.OK)]
        [Authorize(Policy = "AdminOnly")]
        public async Task<IActionResult> Update(string email, [FromBody] UpdateUserDto update)
        {
            var result = await _updateUserValidator.ValidateAsync(update);
            if (!result.IsValid)
            {
                result.AddToModelState(ModelState);
                return BadRequest(ModelState);
            }

            bool isUpdated = await _userService.Update(email, update);

            if (isUpdated)
            {
                return Ok(ResponseHelper.GetResponseDict("Name updated successfully."));
            }

            return BadRequest(ResponseHelper.GetResponseDict("Update failed: User not found."));
        }

        [HttpPost("users/disable")]
        [ProducesResponseType(typeof(Dictionary<string, string>), (int)HttpStatusCode.OK)]
        [ProducesResponseType(typeof(Dictionary<string, string>), (int)HttpStatusCode.BadRequest)]
        [Authorize(Policy = "AdminOnly")]
        public async Task<IActionResult> Disable([FromBody] UserEmailsDto request)
        {
            if (request?.Emails == null || request.Emails.Length == 0)
            {
                return BadRequest(ResponseHelper.GetResponseDict("No users selected."));
            }

            var result = await _userService.Disable(request.Emails, User.Identity!.Name!);
            return result.Ok
                ? Ok(ResponseHelper.GetResponseDict($"{result.Changed} user(s) disabled."))
                : BadRequest(ResponseHelper.GetResponseDict(result.Error!));
        }

        [HttpPost("users/enable")]
        [ProducesResponseType(typeof(Dictionary<string, string>), (int)HttpStatusCode.OK)]
        [ProducesResponseType(typeof(Dictionary<string, string>), (int)HttpStatusCode.BadRequest)]
        [Authorize(Policy = "AdminOnly")]
        public async Task<IActionResult> Enable([FromBody] UserEmailsDto request)
        {
            if (request?.Emails == null || request.Emails.Length == 0)
            {
                return BadRequest(ResponseHelper.GetResponseDict("No users selected."));
            }

            var result = await _userService.Enable(request.Emails, User.Identity!.Name!);
            return Ok(ResponseHelper.GetResponseDict($"{result.Changed} user(s) enabled."));
        }

        [HttpGet("users")]
        [ProducesResponseType(typeof(IEnumerable<UserDto>), (int)HttpStatusCode.OK)]
        public async Task<IActionResult> Get()
        {
            IEnumerable<UserDto> allUsers = await _userService.List();
            return Ok(allUsers);
        }

        [HttpGet("users/{email}")]
        [ProducesResponseType(typeof(UserDto), (int)HttpStatusCode.OK)]
        public async Task<IActionResult> Get(string email)
        {
            var theUser = await _userService.GetUserByEmail(email);
            return theUser == null ?
                NotFound(ResponseHelper.GetResponseDict("User was not found.")) :
                Ok(new UserDto(theUser.Email!, theUser.Username, theUser.Roles.ToArray()) { Disabled = theUser.Disabled, DisabledAt = theUser.DisabledAt });
        }
    }
}
