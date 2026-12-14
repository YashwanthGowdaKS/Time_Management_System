
using System;
using System.Linq;
using System.Net;
using System.Net.Mail;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;

namespace TimeManagementSystem.Services
{
    public class EmailService
    {
        private readonly IConfiguration _configuration;
        private readonly ILogger<EmailService> _logger;

        public EmailService(
            IConfiguration configuration,
            ILogger<EmailService> logger)
        {
            _configuration = configuration;
            _logger = logger;
        }

        public async Task SendEmailAsync(
            string recipientEmail,
            string subject,
            string body)
        {
            if (string.IsNullOrWhiteSpace(recipientEmail))
                throw new ArgumentException("Recipient email is missing.");

            if (!MailAddress.TryCreate(recipientEmail.Trim(), out _))
                throw new ArgumentException("Invalid recipient email address.");

            string host = _configuration["EmailSettings:Host"]
                ?? throw new InvalidOperationException("SMTP host is missing.");

            int port = int.Parse(
                _configuration["EmailSettings:Port"] ?? "587");

            string username = _configuration["EmailSettings:Username"]?.Trim()
                ?? throw new InvalidOperationException("SMTP username is missing.");

            string password = _configuration["EmailSettings:Password"]
                ?? throw new InvalidOperationException("SMTP password is missing.");

            password = string.Concat(
                password.Where(c => !char.IsWhiteSpace(c)));

            string senderEmail =
                _configuration["EmailSettings:SenderEmail"]?.Trim()
                ?? username;

            string senderName =
                _configuration["EmailSettings:SenderName"]
                ?? "WorkTrack Admin";

            bool enableSsl = bool.Parse(
                _configuration["EmailSettings:EnableSsl"] ?? "true");

            if (string.IsNullOrWhiteSpace(password))
                throw new InvalidOperationException("SMTP password is empty.");

            if (!string.Equals(
                username,
                senderEmail,
                StringComparison.OrdinalIgnoreCase))
            {
                throw new InvalidOperationException(
                    "SenderEmail must match the authenticated Gmail Username.");
            }

            try
            {
                using var message = new MailMessage();

                message.From = new MailAddress(senderEmail, senderName);
                message.To.Add(recipientEmail.Trim());
                message.Subject = subject;
                message.Body = body;
                message.IsBodyHtml = true;

                message.SubjectEncoding = System.Text.Encoding.UTF8;
                message.BodyEncoding = System.Text.Encoding.UTF8;

                using var smtp = new SmtpClient(host, port)
                {
                    Credentials = new NetworkCredential(username, password),
                    EnableSsl = enableSsl,
                    DeliveryMethod = SmtpDeliveryMethod.Network,
                    UseDefaultCredentials = false,
                    Timeout = 30000
                };

                _logger.LogInformation(
                    "Sending WorkTrack email from {Sender} to {Recipient}",
                    senderEmail,
                    recipientEmail);

                await smtp.SendMailAsync(message);

                _logger.LogInformation(
                    "Gmail SMTP accepted the email for {Recipient}",
                    recipientEmail);
            }
            catch (SmtpException ex)
            {
                _logger.LogError(
                    ex,
                    "Gmail SMTP rejected or failed to send email to {Recipient}. Status: {Status}",
                    recipientEmail,
                    ex.StatusCode);

                throw;
            }
            catch (Exception ex)
            {
                _logger.LogError(
                    ex,
                    "Email sending failed for {Recipient}",
                    recipientEmail);

                throw;
            }
        }
    }
}
