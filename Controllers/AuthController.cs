using SkillSathiAPI.Services;
using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Text;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.IdentityModel.Tokens;
using SkillSathiAPI.DTOs;
using SkillSathiAPI.Entities;

namespace SkillSathiAPI.Controllers
{
    [Route("api/[controller]"), ApiController]
    public class AuthController : ControllerBase
    {
        private readonly UserManager<ApplicationUser> _userManager;
        private readonly IConfiguration _configuration;
        private readonly EmailService _emailService;

    public AuthController(
        UserManager<ApplicationUser> userManager,
        IConfiguration configuration,
        EmailService emailService)
        {
            _userManager = userManager;
            _configuration = configuration;
            _emailService = emailService;
        }

        [HttpPost("register")]
        public async Task<IActionResult> Register([FromBody] RegisterRequest request)
        {
            if (await _userManager.FindByEmailAsync(request.Email) != null) return BadRequest(new { Message = "Email exists." });
            var user = new ApplicationUser { UserName = request.Email, Email = request.Email, FullName = request.FullName, UserType = request.UserType };
            var res = await _userManager.CreateAsync(user, request.Password);
            if (!res.Succeeded) return BadRequest(new { Message = "Failed.", Errors = res.Errors.Select(e => e.Description) });
            return Ok(new { Message = "Success." });
        }

        [HttpPost("login")]
        public async Task<IActionResult> Login([FromBody] LoginRequest request)
        {
            var user = await _userManager.FindByEmailAsync(request.Email);
            if (user == null || !await _userManager.CheckPasswordAsync(user, request.Password)) return Unauthorized(new { Message = "Invalid credentials." });
            if (!user.IsActive) return BadRequest(new { Message = "Suspended." });
            return Ok(GenerateJwtToken(user));
        }

        [HttpGet("me"), Authorize]
        public async Task<IActionResult> GetCurrentUser()
        {
            var uid = User.FindFirstValue(ClaimTypes.NameIdentifier);
            if (string.IsNullOrEmpty(uid)) return Unauthorized(new { Message = "Invalid token." });
            var user = await _userManager.FindByIdAsync(uid ?? "");
            if (user == null) return NotFound();
            return Ok(new { Id = user.Id, Email = user.Email, FullName = user.FullName, UserType = user.UserType, CreatedAt = user.CreatedAt });
        }

        [HttpPost("forgot-password")]
        public async Task<IActionResult> ForgotPassword(ForgotPasswordRequest request)
        {
            var user = await _userManager.FindByEmailAsync(request.Email);

            if (user == null)
                return BadRequest(new { Message = "Email not found." });

            var otp = new Random().Next(100000, 999999).ToString();

            user.ResetOtp = otp;
            user.ResetOtpExpiry = DateTime.UtcNow.AddMinutes(10);

            await _userManager.UpdateAsync(user);

            string emailToSend = user.Email == "admin@skillsathi.com"
    ? "samarth.bagul.cmfeb26@gmail.com"
    : user.Email;

            Console.WriteLine($"Sending OTP to: {emailToSend}");

            await _emailService.SendOtpEmailAsync(emailToSend, otp);

            return Ok(new
            {
                Message = "OTP sent successfully to your email."
            });
        }

        [HttpPost("reset-password")]
        public async Task<IActionResult> ResetPassword(ResetPasswordRequest request)
        {
            var user = await _userManager.FindByEmailAsync(request.Email);

            if (user == null)
                return BadRequest(new { Message = "User not found." });

            if (user.ResetOtp != request.Code)
                return BadRequest(new { Message = "Invalid OTP." });

            if (user.ResetOtpExpiry < DateTime.UtcNow)
                return BadRequest(new { Message = "OTP expired." });

            var token = await _userManager.GeneratePasswordResetTokenAsync(user);

            var result = await _userManager.ResetPasswordAsync(
                user,
                token,
                request.NewPassword);

            if (!result.Succeeded)
                return BadRequest(result.Errors);

            user.ResetOtp = null;
            user.ResetOtpExpiry = null;

            await _userManager.UpdateAsync(user);

            return Ok(new
            {
                Message = "Password reset successful."
            });
        }

        private AuthResponse GenerateJwtToken(ApplicationUser user)
        {
            var s = _configuration.GetSection("Jwt");
            var key = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(s["Key"] ?? "SkillSathiAISecretSuperSecureKey1234567890!"));
            var exp = DateTime.UtcNow.AddMinutes(double.Parse(s["DurationInMinutes"] ?? "120"));
            var claims = new List<Claim> {
                new Claim(ClaimTypes.NameIdentifier, user.Id), new Claim(ClaimTypes.Email, user.Email ?? ""),
                new Claim(ClaimTypes.Name, user.FullName), new Claim(ClaimTypes.Role, user.UserType)
            };
            var token = new JwtSecurityToken(s["Issuer"] ?? "SkillSathiAPI", s["Audience"] ?? "SkillSathiClient", claims, expires: exp, signingCredentials: new SigningCredentials(key, SecurityAlgorithms.HmacSha256));
            return new AuthResponse { Token = new JwtSecurityTokenHandler().WriteToken(token), Expiration = exp.ToString("o"), FullName = user.FullName, Email = user.Email ?? "", UserType = user.UserType };
        }
    }
}
