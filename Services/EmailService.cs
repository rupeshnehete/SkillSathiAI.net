using MailKit.Net.Smtp;
using MailKit.Security;
using MimeKit;

namespace SkillSathiAPI.Services
{
    public class EmailService
    {
        private readonly IConfiguration _configuration;

        public EmailService(IConfiguration configuration)
        {
            _configuration = configuration;
        }

        public async Task SendOtpEmailAsync(string toEmail, string otp)
        {
            var email = new MimeMessage();

            email.From.Add(MailboxAddress.Parse(_configuration["EmailSettings:From"]));
            email.To.Add(MailboxAddress.Parse(toEmail));

            email.Subject = "SkillSathi AI - Password Reset OTP";

            email.Body = new TextPart("html")
            {
                Text = $@"
                    <h2>Password Reset</h2>

                    <p>Your OTP is:</p>

                    <h1 style='color:#2563eb'>{otp}</h1>

                    <p>This OTP will expire in 10 minutes.</p>

                    <br/>

                    <p>SkillSathi AI Team</p>"
            };

            using var smtp = new SmtpClient();

            await smtp.ConnectAsync(
                _configuration["EmailSettings:SmtpServer"],
                int.Parse(_configuration["EmailSettings:Port"]!),
                SecureSocketOptions.StartTls);

            await smtp.AuthenticateAsync(
                _configuration["EmailSettings:Username"],
                _configuration["EmailSettings:Password"]);

            await smtp.SendAsync(email);

            await smtp.DisconnectAsync(true);
        }
    }
}