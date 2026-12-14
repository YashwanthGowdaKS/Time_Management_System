
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.IdentityModel.Tokens;
using MySqlConnector;
using OtpNet;
using System.ComponentModel.DataAnnotations;
using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using TimeManagementSystem.Services;

namespace TimeManagementSystem.Controllers
{
    [Route("api/[controller]")]
    [ApiController]
    public class AuthController : ControllerBase
    {
        private readonly IConfiguration _configuration;
        private readonly EmailService _emailService;
        private readonly ILogger<AuthController> _logger;
        private readonly IDataProtector _totpProtector;

        private const string ChallengeTokenUse = "2fa_challenge";
        private const int ChallengeLifetimeMinutes = 5;
        private const int MaximumTotpAttempts = 5;
        private const string TotpIssuer = "WorkTrack";

        public AuthController(
            IConfiguration configuration,
            EmailService emailService,
            ILogger<AuthController> logger,
            IDataProtectionProvider dataProtectionProvider)
        {
            _configuration = configuration;
            _emailService = emailService;
            _logger = logger;

            _totpProtector = dataProtectionProvider.CreateProtector(
                "WorkTrack.TOTP.Secret.v1");
        }

        private MySqlConnection GetConnection()
        {
            return new MySqlConnection(
                _configuration.GetConnectionString("DefaultConnection"));
        }

        // PASSWORD RESET HASHING
        private string CreateHash(string value)
        {
            string key = _configuration["Jwt:Key"]
                ?? throw new InvalidOperationException("JWT key is missing.");

            using var hmac = new HMACSHA256(
                Encoding.UTF8.GetBytes(key));

            return Convert.ToHexString(
                hmac.ComputeHash(Encoding.UTF8.GetBytes(value)));
        }

        private bool HashMatches(string value, string storedHash)
        {
            try
            {
                byte[] actual = Convert.FromHexString(CreateHash(value));
                byte[] expected = Convert.FromHexString(storedHash);

                return actual.Length == expected.Length &&
                    CryptographicOperations.FixedTimeEquals(
                        actual, expected);
            }
            catch (FormatException)
            {
                return false;
            }
        }

        // CREATE TEMPORARY 2FA CHALLENGE TOKEN
        private string CreateChallengeToken(int userId, string purpose)
        {
            string jwtKey = _configuration["Jwt:Key"]
                ?? throw new InvalidOperationException("JWT key is missing.");

            string issuer = _configuration["Jwt:Issuer"]
                ?? "TimeManagementSystem";

            string audience = _configuration["Jwt:Audience"]
                ?? "TimeManagementSystemUsers";

            var key = new SymmetricSecurityKey(
                Encoding.UTF8.GetBytes(jwtKey));

            var credentials = new SigningCredentials(
                key,
                SecurityAlgorithms.HmacSha256);

            var claims = new List<Claim>
            {
                new Claim(
                    ClaimTypes.NameIdentifier,
                    userId.ToString()),

                new Claim("token_use", ChallengeTokenUse),

                new Claim("purpose", purpose)
            };

            var token = new JwtSecurityToken(
                issuer: issuer,
                audience: audience,
                claims: claims,
                notBefore: DateTime.UtcNow,
                expires: DateTime.UtcNow.AddMinutes(
                    ChallengeLifetimeMinutes),
                signingCredentials: credentials);

            return new JwtSecurityTokenHandler().WriteToken(token);
        }

        // VALIDATE TEMPORARY 2FA CHALLENGE TOKEN
        private bool TryValidateChallengeToken(
            string challengeToken,
            string expectedPurpose,
            out int userId)
        {
            userId = 0;

            try
            {
                if (string.IsNullOrWhiteSpace(challengeToken))
                {
                    _logger.LogWarning(
                        "2FA challenge validation failed: token is empty.");

                    return false;
                }

                challengeToken = challengeToken.Trim();

                // Remove Bearer prefix if accidentally included.
                if (challengeToken.StartsWith(
                    "Bearer ",
                    StringComparison.OrdinalIgnoreCase))
                {
                    challengeToken = challengeToken.Substring(7).Trim();
                }

                string jwtKey = _configuration["Jwt:Key"]
                    ?? throw new InvalidOperationException(
                        "JWT key is missing.");

                string issuer = _configuration["Jwt:Issuer"]
                    ?? "TimeManagementSystem";

                string audience = _configuration["Jwt:Audience"]
                    ?? "TimeManagementSystemUsers";

                var validationParameters = new TokenValidationParameters
                {
                    ValidateIssuer = true,
                    ValidIssuer = issuer,

                    ValidateAudience = true,
                    ValidAudience = audience,

                    ValidateLifetime = true,
                    RequireExpirationTime = true,

                    ValidateIssuerSigningKey = true,

                    IssuerSigningKey = new SymmetricSecurityKey(
                        Encoding.UTF8.GetBytes(jwtKey)),

                    ClockSkew = TimeSpan.FromMinutes(1)
                };

                var handler = new JwtSecurityTokenHandler();

                var principal = handler.ValidateToken(
                    challengeToken,
                    validationParameters,
                    out var validatedToken);

                // Confirm token type and signing algorithm.
                if (validatedToken is not JwtSecurityToken jwtToken ||
                    !string.Equals(
                        jwtToken.Header.Alg,
                        SecurityAlgorithms.HmacSha256,
                        StringComparison.Ordinal))
                {
                    _logger.LogWarning(
                        "2FA challenge rejected: unexpected token type or algorithm.");

                    return false;
                }

                string? tokenUse =
                    principal.FindFirst("token_use")?.Value;

                string? purpose =
                    principal.FindFirst("purpose")?.Value;

                string? id =
                    principal.FindFirst(ClaimTypes.NameIdentifier)?.Value
                    ?? principal.FindFirst("nameid")?.Value
                    ?? principal.FindFirst("sub")?.Value;

                if (tokenUse != ChallengeTokenUse ||
                    purpose != expectedPurpose ||
                    !int.TryParse(id, out userId) ||
                    userId <= 0)
                {
                    _logger.LogWarning(
                        "2FA challenge claims mismatch. " +
                        "TokenUse={TokenUse}, " +
                        "ExpectedTokenUse={ExpectedTokenUse}, " +
                        "Purpose={Purpose}, " +
                        "ExpectedPurpose={ExpectedPurpose}, " +
                        "UserIdPresent={UserIdPresent}",
                        tokenUse,
                        ChallengeTokenUse,
                        purpose,
                        expectedPurpose,
                        !string.IsNullOrWhiteSpace(id));

                    userId = 0;
                    return false;
                }

                _logger.LogInformation(
                    "2FA challenge validated successfully for user {UserId}.",
                    userId);

                return true;
            }
            catch (Exception ex)
            {
                _logger.LogError(
                    ex,
                    "2FA challenge validation failed. Expected purpose: {Purpose}",
                    expectedPurpose);

                userId = 0;
                return false;
            }
        }

        // PROTECT AND UNPROTECT TOTP SECRET
        private string ProtectTotpSecret(string secret)
        {
            return _totpProtector.Protect(secret);
        }

        private string UnprotectTotpSecret(string protectedSecret)
        {
            return _totpProtector.Unprotect(protectedSecret);
        }

        // CREATE AUTHENTICATOR URI
        private static string CreateOtpAuthUri(
            string email,
            string base32Secret)
        {
            string label = Uri.EscapeDataString(
                $"{TotpIssuer}:{email}");

            string issuer = Uri.EscapeDataString(TotpIssuer);

            return $"otpauth://totp/{label}?secret={base32Secret}" +
                   $"&issuer={issuer}&algorithm=SHA1&digits=6&period=30";
        }

        // VERIFY AUTHENTICATOR CODE
        private static bool TryVerifyTotp(
            string base32Secret,
            string code,
            out long matchedTimeStep)
        {
            matchedTimeStep = 0;

            if (string.IsNullOrWhiteSpace(code) ||
                code.Length != 6 ||
                !code.All(char.IsDigit))
            {
                return false;
            }

            try
            {
                byte[] secretBytes = Base32Encoding.ToBytes(
                    base32Secret);

                var totp = new Totp(secretBytes);

                return totp.VerifyTotp(
                    code,
                    out matchedTimeStep,
                    VerificationWindow.RfcSpecifiedNetworkDelay);
            }
            catch (FormatException)
            {
                return false;
            }
        }

        // REGISTER FAILED AUTHENTICATOR ATTEMPT
        private async Task RegisterFailedTotpAttemptAsync(
            MySqlConnection connection,
            int userId)
        {
            const string sql = @"
                UPDATE users
                SET two_factor_locked_until = CASE
                        WHEN two_factor_failed_attempts + 1 >= @MaxAttempts
                        THEN DATE_ADD(UTC_TIMESTAMP(), INTERVAL 10 MINUTE)
                        ELSE two_factor_locked_until
                    END,
                    two_factor_failed_attempts =
                        two_factor_failed_attempts + 1
                WHERE user_id = @UserId";

            using var command = new MySqlCommand(sql, connection);

            command.Parameters.AddWithValue(
                "@MaxAttempts", MaximumTotpAttempts);

            command.Parameters.AddWithValue(
                "@UserId", userId);

            await command.ExecuteNonQueryAsync();
        }

        // CHECK AUTHENTICATOR LOCKOUT
        private async Task<bool> IsTotpLockedAsync(
            MySqlConnection connection,
            int userId)
        {
            const string sql = @"
                SELECT two_factor_locked_until
                FROM users
                WHERE user_id = @UserId
                LIMIT 1";

            using var command = new MySqlCommand(sql, connection);

            command.Parameters.AddWithValue("@UserId", userId);

            object? result = await command.ExecuteScalarAsync();

            return result != null &&
                result != DBNull.Value &&
                Convert.ToDateTime(result) > DateTime.UtcNow;
        }

        // GENERATE FINAL ACCESS TOKEN AFTER 2FA
        private async Task<IActionResult> CreateAccessTokenResponseAsync(
            int userId)
        {
            using var connection = GetConnection();
            await connection.OpenAsync();

            const string sql = @"
                SELECT user_id, full_name, email, role,
                       department_id, manager_id,
                       is_active, two_factor_enabled
                FROM users
                WHERE user_id = @UserId
                LIMIT 1";

            using var command = new MySqlCommand(sql, connection);

            command.Parameters.AddWithValue("@UserId", userId);

            using var reader = await command.ExecuteReaderAsync();

            if (!await reader.ReadAsync())
            {
                return Unauthorized(new
                {
                    message = "User account was not found."
                });
            }

            if (!reader.GetBoolean("is_active"))
            {
                return Unauthorized(new
                {
                    message = "Your account is inactive. Contact the administrator."
                });
            }

            if (!reader.GetBoolean("two_factor_enabled"))
            {
                return Unauthorized(new
                {
                    message = "Two-factor authentication has not been activated."
                });
            }

            string fullName = reader.GetString("full_name");
            string email = reader.GetString("email");
            string role = reader.GetString("role");

            int? departmentId =
                reader.IsDBNull(reader.GetOrdinal("department_id"))
                ? null
                : reader.GetInt32("department_id");

            int? managerId =
                reader.IsDBNull(reader.GetOrdinal("manager_id"))
                ? null
                : reader.GetInt32("manager_id");

            await reader.CloseAsync();

            string jwtKey = _configuration["Jwt:Key"]
                ?? throw new InvalidOperationException(
                    "JWT key is missing.");

            string issuer = _configuration["Jwt:Issuer"]
                ?? "TimeManagementSystem";

            string audience = _configuration["Jwt:Audience"]
                ?? "TimeManagementSystemUsers";

            var key = new SymmetricSecurityKey(
                Encoding.UTF8.GetBytes(jwtKey));

            var credentials = new SigningCredentials(
                key,
                SecurityAlgorithms.HmacSha256);

            var claims = new List<Claim>
            {
                new Claim(
                    ClaimTypes.NameIdentifier,
                    userId.ToString()),

                new Claim(ClaimTypes.Name, fullName),

                new Claim(ClaimTypes.Email, email),

                new Claim(ClaimTypes.Role, role),

                new Claim("token_use", "access")
            };

            if (departmentId.HasValue)
            {
                claims.Add(new Claim(
                    "DepartmentId",
                    departmentId.Value.ToString()));
            }

            if (managerId.HasValue)
            {
                claims.Add(new Claim(
                    "ManagerId",
                    managerId.Value.ToString()));
            }

            var token = new JwtSecurityToken(
                issuer: issuer,
                audience: audience,
                claims: claims,
                expires: DateTime.UtcNow.AddHours(8),
                signingCredentials: credentials);

            string generatedToken =
                new JwtSecurityTokenHandler().WriteToken(token);

            string dashboard = role switch
            {
                "Admin" => "/admin/index.html",
                "Manager1" => "/manager1/index.html",
                "Manager2" => "/manager2/index.html",
                "Employee" => "/employee/index.html",
                _ => "/login.html"
            };

            return Ok(new
            {
                message = "Login successful. Two-factor authentication verified.",
                token = generatedToken,
                role,
                dashboard,
                userId,
                fullName,
                email,
                departmentId,
                managerId
            });
        }

        // STEP 1: LOGIN WITH EMAIL AND PASSWORD
        [HttpPost("login")]
        [AllowAnonymous]
        public async Task<IActionResult> Login(
            [FromBody] LoginModel model)
        {
            if (!ModelState.IsValid)
                return BadRequest(ModelState);

            using var connection = GetConnection();

            await connection.OpenAsync();

            const string query = @"
                SELECT user_id, password_hash,
                       is_active, two_factor_enabled
                FROM users
                WHERE email = @Email
                LIMIT 1";

            using var command = new MySqlCommand(query, connection);

            command.Parameters.AddWithValue("@Email", model.Email);

            int userId;
            string storedPassword;
            bool isActive;
            bool twoFactorEnabled;

            using (var reader = await command.ExecuteReaderAsync())
            {
                if (!await reader.ReadAsync())
                {
                    return Unauthorized(new
                    {
                        message = "Invalid email or password."
                    });
                }

                userId = reader.GetInt32("user_id");
                storedPassword = reader.GetString("password_hash");
                isActive = reader.GetBoolean("is_active");
                twoFactorEnabled = reader.GetBoolean("two_factor_enabled");
            }

            if (!isActive)
            {
                return Unauthorized(new
                {
                    message = "Your account is inactive. Contact the administrator."
                });
            }

            bool passwordValid;
            bool isLegacyPassword = false;

            try
            {
                passwordValid = BCrypt.Net.BCrypt.Verify(
                    model.Password,
                    storedPassword);
            }
            catch
            {
                passwordValid = model.Password == storedPassword;
                isLegacyPassword = passwordValid;
            }

            if (!passwordValid)
            {
                return Unauthorized(new
                {
                    message = "Invalid email or password."
                });
            }

            // Migrate legacy plain-text password to BCrypt.
            if (isLegacyPassword)
            {
                string newHash =
                    BCrypt.Net.BCrypt.HashPassword(model.Password);

                const string updatePassword = @"
                    UPDATE users
                    SET password_hash = @PasswordHash
                    WHERE user_id = @UserId";

                using var updateCommand = new MySqlCommand(
                    updatePassword, connection);

                updateCommand.Parameters.AddWithValue(
                    "@PasswordHash", newHash);

                updateCommand.Parameters.AddWithValue(
                    "@UserId", userId);

                await updateCommand.ExecuteNonQueryAsync();
            }

            string purpose = twoFactorEnabled
                ? "login"
                : "setup";

            string challengeToken = CreateChallengeToken(
                userId,
                purpose);

            return Ok(new
            {
                message = twoFactorEnabled
                    ? "Password verified. Enter your authenticator code to continue."
                    : "Password verified. Set up your authenticator app to continue.",

                requiresTwoFactor = twoFactorEnabled,

                requiresTwoFactorSetup = !twoFactorEnabled,

                challengeToken,

                expiresInSeconds = ChallengeLifetimeMinutes * 60
            });
        }

        // STEP 2A: START 2FA SETUP
        [HttpPost("2fa/setup")]
        [AllowAnonymous]
        public async Task<IActionResult> SetupTwoFactor(
            [FromBody] TwoFactorChallengeModel model)
        {
            if (!ModelState.IsValid)
                return BadRequest(ModelState);

            if (!TryValidateChallengeToken(
                model.ChallengeToken,
                "setup",
                out int userId))
            {
                return Unauthorized(new
                {
                    message = "The setup session is invalid or expired. Please log in again."
                });
            }

            using var connection = GetConnection();

            await connection.OpenAsync();

            const string userSql = @"
                SELECT email, is_active, two_factor_enabled
                FROM users
                WHERE user_id = @UserId
                LIMIT 1";

            string email;

            using (var command = new MySqlCommand(
                userSql, connection))
            {
                command.Parameters.AddWithValue("@UserId", userId);

                using var reader = await command.ExecuteReaderAsync();

                if (!await reader.ReadAsync())
                {
                    return Unauthorized(new
                    {
                        message = "User account was not found."
                    });
                }

                if (!reader.GetBoolean("is_active"))
                {
                    return Unauthorized(new
                    {
                        message = "Your account is inactive."
                    });
                }

                if (reader.GetBoolean("two_factor_enabled"))
                {
                    return BadRequest(new
                    {
                        message = "Two-factor authentication is already enabled."
                    });
                }

                email = reader.GetString("email");
            }

            byte[] secretBytes = KeyGeneration.GenerateRandomKey(20);

            string base32Secret =
                Base32Encoding.ToString(secretBytes);

            string protectedSecret =
                ProtectTotpSecret(base32Secret);

            const string updateSql = @"
                UPDATE users
                SET two_factor_pending_secret = @Secret,
                    two_factor_failed_attempts = 0,
                    two_factor_locked_until = NULL
                WHERE user_id = @UserId
                  AND is_active = 1
                  AND two_factor_enabled = 0";

            using (var command = new MySqlCommand(
                updateSql, connection))
            {
                command.Parameters.AddWithValue(
                    "@Secret", protectedSecret);

                command.Parameters.AddWithValue(
                    "@UserId", userId);

                if (await command.ExecuteNonQueryAsync() == 0)
                {
                    return BadRequest(new
                    {
                        message = "Unable to start 2FA setup. Please log in again."
                    });
                }
            }

            return Ok(new
            {
                message = "Scan the QR code with Google Authenticator or Microsoft Authenticator, then verify the six-digit code.",

                otpauthUri = CreateOtpAuthUri(
                    email,
                    base32Secret),

                manualEntryKey = base32Secret,

                account = email,

                issuer = TotpIssuer,

                digits = 6,

                periodSeconds = 30
            });
        }

        // STEP 2B: VERIFY FIRST AUTHENTICATOR CODE
        [HttpPost("2fa/verify-setup")]
        [AllowAnonymous]
        public async Task<IActionResult> VerifyTwoFactorSetup(
            [FromBody] TwoFactorVerifyModel model)
        {
            if (!ModelState.IsValid)
                return BadRequest(ModelState);

            if (!TryValidateChallengeToken(
                model.ChallengeToken,
                "setup",
                out int userId))
            {
                return Unauthorized(new
                {
                    message = "The setup session is invalid or expired. Please log in again."
                });
            }

            using var connection = GetConnection();

            await connection.OpenAsync();

            if (await IsTotpLockedAsync(connection, userId))
            {
                return StatusCode(429, new
                {
                    message = "Too many incorrect authenticator codes. Try again in 10 minutes."
                });
            }

            const string selectSql = @"
                SELECT two_factor_pending_secret,
                       two_factor_enabled
                FROM users
                WHERE user_id = @UserId
                LIMIT 1";

            string? protectedSecret;

            using (var command = new MySqlCommand(
                selectSql, connection))
            {
                command.Parameters.AddWithValue("@UserId", userId);

                using var reader = await command.ExecuteReaderAsync();

                if (!await reader.ReadAsync())
                {
                    return Unauthorized(new
                    {
                        message = "User account was not found."
                    });
                }

                if (reader.GetBoolean("two_factor_enabled"))
                {
                    return BadRequest(new
                    {
                        message = "Two-factor authentication is already enabled."
                    });
                }

                protectedSecret = reader.IsDBNull(
                    reader.GetOrdinal("two_factor_pending_secret"))
                    ? null
                    : reader.GetString("two_factor_pending_secret");
            }

            if (string.IsNullOrWhiteSpace(protectedSecret))
            {
                return BadRequest(new
                {
                    message = "No pending authenticator setup was found. Start setup again."
                });
            }

            string secret;

            try
            {
                secret = UnprotectTotpSecret(protectedSecret);
            }
            catch (CryptographicException)
            {
                _logger.LogError(
                    "Unable to decrypt pending TOTP secret for user {UserId}.",
                    userId);

                return StatusCode(500, new
                {
                    message = "Unable to read the authenticator setup. Please start again."
                });
            }

            if (!TryVerifyTotp(
                secret,
                model.Code,
                out long matchedTimeStep))
            {
                await RegisterFailedTotpAttemptAsync(
                    connection,
                    userId);

                return BadRequest(new
                {
                    message = "Incorrect authenticator code. Check the code and try again."
                });
            }

            const string activateSql = @"
                UPDATE users
                SET two_factor_secret = two_factor_pending_secret,
                    two_factor_pending_secret = NULL,
                    two_factor_enabled = 1,
                    two_factor_last_used_step = @MatchedStep,
                    two_factor_failed_attempts = 0,
                    two_factor_locked_until = NULL
                WHERE user_id = @UserId
                  AND two_factor_enabled = 0
                  AND two_factor_pending_secret IS NOT NULL";

            using (var command = new MySqlCommand(
                activateSql, connection))
            {
                command.Parameters.AddWithValue(
                    "@MatchedStep", matchedTimeStep);

                command.Parameters.AddWithValue(
                    "@UserId", userId);

                if (await command.ExecuteNonQueryAsync() == 0)
                {
                    return BadRequest(new
                    {
                        message = "2FA setup could not be completed. Please start again."
                    });
                }
            }

            return await CreateAccessTokenResponseAsync(userId);
        }

        // STEP 3: VERIFY AUTHENTICATOR CODE DURING LOGIN
        [HttpPost("2fa/verify-login")]
        [AllowAnonymous]
        public async Task<IActionResult> VerifyTwoFactorLogin(
            [FromBody] TwoFactorVerifyModel model)
        {
            if (!ModelState.IsValid)
                return BadRequest(ModelState);

            if (!TryValidateChallengeToken(
                model.ChallengeToken,
                "login",
                out int userId))
            {
                return Unauthorized(new
                {
                    message = "The login session is invalid or expired. Please log in again."
                });
            }

            using var connection = GetConnection();

            await connection.OpenAsync();

            if (await IsTotpLockedAsync(connection, userId))
            {
                return StatusCode(429, new
                {
                    message = "Too many incorrect authenticator codes. Try again in 10 minutes."
                });
            }

            const string selectSql = @"
                SELECT two_factor_secret, two_factor_enabled
                FROM users
                WHERE user_id = @UserId
                  AND is_active = 1
                LIMIT 1";

            string? protectedSecret;

            using (var command = new MySqlCommand(
                selectSql, connection))
            {
                command.Parameters.AddWithValue("@UserId", userId);

                using var reader = await command.ExecuteReaderAsync();

                if (!await reader.ReadAsync())
                {
                    return Unauthorized(new
                    {
                        message = "User account was not found or is inactive."
                    });
                }

                if (!reader.GetBoolean("two_factor_enabled"))
                {
                    return Unauthorized(new
                    {
                        message = "Two-factor authentication is not enabled. Please complete setup."
                    });
                }

                protectedSecret = reader.IsDBNull(
                    reader.GetOrdinal("two_factor_secret"))
                    ? null
                    : reader.GetString("two_factor_secret");
            }

            if (string.IsNullOrWhiteSpace(protectedSecret))
            {
                return StatusCode(500, new
                {
                    message = "The authenticator secret is missing. Contact the administrator."
                });
            }

            string secret;

            try
            {
                secret = UnprotectTotpSecret(protectedSecret);
            }
            catch (CryptographicException)
            {
                _logger.LogError(
                    "Unable to decrypt TOTP secret for user {UserId}.",
                    userId);

                return StatusCode(500, new
                {
                    message = "Unable to verify the authenticator. Contact the administrator."
                });
            }

            if (!TryVerifyTotp(
                secret,
                model.Code,
                out long matchedTimeStep))
            {
                await RegisterFailedTotpAttemptAsync(
                    connection,
                    userId);

                return BadRequest(new
                {
                    message = "Incorrect authenticator code. Please try again."
                });
            }

            // Reject authenticator codes that have already been used.
            const string consumeSql = @"
                UPDATE users
                SET two_factor_last_used_step = @MatchedStep,
                    two_factor_failed_attempts = 0,
                    two_factor_locked_until = NULL
                WHERE user_id = @UserId
                  AND two_factor_enabled = 1
                  AND is_active = 1
                  AND (
                      two_factor_last_used_step IS NULL
                      OR two_factor_last_used_step < @MatchedStep
                  )";

            using (var command = new MySqlCommand(
                consumeSql, connection))
            {
                command.Parameters.AddWithValue(
                    "@MatchedStep", matchedTimeStep);

                command.Parameters.AddWithValue(
                    "@UserId", userId);

                if (await command.ExecuteNonQueryAsync() == 0)
                {
                    return BadRequest(new
                    {
                        message = "This authenticator code has already been used. Wait for the next code."
                    });
                }
            }

            return await CreateAccessTokenResponseAsync(userId);
        }

        // FORGOT PASSWORD: SEND OTP
        [HttpPost("forgot-password/request")]
        [AllowAnonymous]
        public async Task<IActionResult> RequestPasswordReset(
            [FromBody] ForgotPasswordRequestModel model)
        {
            if (!ModelState.IsValid)
                return BadRequest(ModelState);

            using var connection = GetConnection();

            await connection.OpenAsync();

            string findUserSql = @"
                SELECT user_id
                FROM users
                WHERE email = @Email
                  AND is_active = 1
                LIMIT 1";

            int? userId = null;

            using (var command = new MySqlCommand(
                findUserSql, connection))
            {
                command.Parameters.AddWithValue("@Email", model.Email);

                object? result = await command.ExecuteScalarAsync();

                if (result != null && result != DBNull.Value)
                {
                    userId = Convert.ToInt32(result);
                }
            }

            if (!userId.HasValue)
            {
                return Ok(new
                {
                    message = "If an active account exists for this email, an OTP will be sent."
                });
            }

            // Rate limit: one request per minute.
            string rateLimitSql = @"
                SELECT COUNT(*)
                FROM password_reset_otps
                WHERE user_id = @UserId
                  AND created_at >= DATE_SUB(
                      UTC_TIMESTAMP(), INTERVAL 1 MINUTE)";

            using (var command = new MySqlCommand(
                rateLimitSql, connection))
            {
                command.Parameters.AddWithValue(
                    "@UserId", userId.Value);

                int recentRequests = Convert.ToInt32(
                    await command.ExecuteScalarAsync());

                if (recentRequests > 0)
                {
                    return BadRequest(new
                    {
                        message = "Please wait one minute before requesting another OTP."
                    });
                }
            }

            // Generate six-digit OTP.
            string otp = RandomNumberGenerator
                .GetInt32(100000, 1000000)
                .ToString();

            string otpHash = CreateHash(otp);

            // Delete previous OTP records.
            string deleteSql = @"
                DELETE FROM password_reset_otps
                WHERE user_id = @UserId";

            using (var command = new MySqlCommand(
                deleteSql, connection))
            {
                command.Parameters.AddWithValue(
                    "@UserId", userId.Value);

                await command.ExecuteNonQueryAsync();
            }

            // Save hashed OTP.
            string insertSql = @"
                INSERT INTO password_reset_otps
                (
                    user_id,
                    otp_hash,
                    expires_at,
                    attempts,
                    created_at
                )
                VALUES
                (
                    @UserId,
                    @OtpHash,
                    DATE_ADD(UTC_TIMESTAMP(), INTERVAL 5 MINUTE),
                    0,
                    UTC_TIMESTAMP()
                )";

            using (var command = new MySqlCommand(
                insertSql, connection))
            {
                command.Parameters.AddWithValue(
                    "@UserId", userId.Value);

                command.Parameters.AddWithValue(
                    "@OtpHash", otpHash);

                await command.ExecuteNonQueryAsync();
            }

            string emailBody = $@"
                <div style='font-family:Arial,sans-serif;
                    max-width:550px;margin:auto;padding:25px;
                    border:1px solid #ddd;border-radius:10px;'>
                    <h2 style='color:#172554;'>WorkTrack Password Reset</h2>
                    <p>Hello,</p>
                    <p>We received a request to reset your WorkTrack password.</p>
                    <p>Your OTP is:</p>
                    <h1 style='letter-spacing:8px;color:#2563eb;'>{otp}</h1>
                    <p>This OTP is valid for <b>5 minutes</b>.</p>
                    <p>Do not share it with anyone.</p>
                    <p>If you did not request a password reset, ignore this email.</p>
                    <br/>
                    <p>Regards,<br/><b>WorkTrack Team</b></p>
                </div>";

            // Send email.
            try
            {
                await _emailService.SendEmailAsync(
                    model.Email,
                    "WorkTrack - Password Reset OTP",
                    emailBody);

                _logger.LogInformation(
                    "Password reset OTP email sent successfully.");

                return Ok(new
                {
                    message = "If an active account exists for this email, an OTP has been sent."
                });
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "OTP EMAIL FAILED");

                try
                {
                    string errorFile = Path.Combine(
                        AppContext.BaseDirectory,
                        "otp-email-errors.txt");

                    string errorDetails =
                        $"Time: {DateTime.Now}\n" +
                        $"Error: {ex}\n" +
                        "----------------------------------------\n";

                    await System.IO.File.AppendAllTextAsync(
                        errorFile,
                        errorDetails);

                    _logger.LogInformation(
                        "OTP error details saved to {ErrorFile}",
                        errorFile);
                }
                catch (Exception logException)
                {
                    _logger.LogError(
                        logException,
                        "Could not save OTP error file.");
                }

                // Remove OTP if email sending fails.
                try
                {
                    string cleanupSql = @"
                        DELETE FROM password_reset_otps
                        WHERE user_id = @UserId";

                    using var cleanupCommand = new MySqlCommand(
                        cleanupSql, connection);

                    cleanupCommand.Parameters.AddWithValue(
                        "@UserId", userId.Value);

                    await cleanupCommand.ExecuteNonQueryAsync();
                }
                catch (Exception cleanupException)
                {
                    _logger.LogError(
                        cleanupException,
                        "OTP cleanup failed.");
                }

                return StatusCode(500, new
                {
                    message = "Unable to send the OTP email. Please try again later."
                });
            }
        }

        // FORGOT PASSWORD: VERIFY OTP
        [HttpPost("forgot-password/verify")]
        [AllowAnonymous]
        public async Task<IActionResult> VerifyPasswordResetOtp(
            [FromBody] ForgotPasswordVerifyModel model)
        {
            if (!ModelState.IsValid)
                return BadRequest(ModelState);

            using var connection = GetConnection();

            await connection.OpenAsync();

            string selectSql = @"
                SELECT reset_id, otp_hash, attempts
                FROM password_reset_otps
                WHERE user_id = (
                    SELECT user_id
                    FROM users
                    WHERE email = @Email
                    LIMIT 1
                )
                AND expires_at > UTC_TIMESTAMP()
                AND used_at IS NULL
                AND verified_at IS NULL
                ORDER BY reset_id DESC
                LIMIT 1";

            long resetId;
            string storedOtpHash;
            int attempts;

            using (var command = new MySqlCommand(
                selectSql, connection))
            {
                command.Parameters.AddWithValue(
                    "@Email", model.Email);

                using var reader = await command.ExecuteReaderAsync();

                if (!await reader.ReadAsync())
                {
                    return BadRequest(new
                    {
                        message = "Invalid or expired OTP. Please request a new OTP."
                    });
                }

                resetId = reader.GetInt64("reset_id");
                storedOtpHash = reader.GetString("otp_hash");
                attempts = reader.GetInt32("attempts");
            }

            if (attempts >= 5)
            {
                return BadRequest(new
                {
                    message = "Maximum OTP attempts reached. Please request a new OTP."
                });
            }

            if (!HashMatches(model.Otp, storedOtpHash))
            {
                string wrongOtpSql = @"
                    UPDATE password_reset_otps
                    SET attempts = attempts + 1
                    WHERE reset_id = @ResetId
                      AND verified_at IS NULL
                      AND used_at IS NULL";

                using var command = new MySqlCommand(
                    wrongOtpSql, connection);

                command.Parameters.AddWithValue(
                    "@ResetId", resetId);

                await command.ExecuteNonQueryAsync();

                return BadRequest(new
                {
                    message = "Incorrect OTP. Please try again."
                });
            }

            string resetToken = Convert.ToHexString(
                RandomNumberGenerator.GetBytes(32));

            string resetTokenHash = CreateHash(resetToken);

            string updateSql = @"
                UPDATE password_reset_otps
                SET attempts = attempts + 1,
                    verified_at = UTC_TIMESTAMP(),
                    reset_token_hash = @TokenHash,
                    reset_token_expires_at =
                        DATE_ADD(UTC_TIMESTAMP(), INTERVAL 10 MINUTE)
                WHERE reset_id = @ResetId
                  AND verified_at IS NULL
                  AND used_at IS NULL";

            using (var command = new MySqlCommand(
                updateSql, connection))
            {
                command.Parameters.AddWithValue(
                    "@TokenHash", resetTokenHash);

                command.Parameters.AddWithValue(
                    "@ResetId", resetId);

                int updated = await command.ExecuteNonQueryAsync();

                if (updated == 0)
                {
                    return BadRequest(new
                    {
                        message = "OTP verification failed. Please request a new OTP."
                    });
                }
            }

            return Ok(new
            {
                message = "OTP verified successfully.",
                resetToken
            });
        }

        // FORGOT PASSWORD: RESET PASSWORD
        [HttpPost("forgot-password/reset")]
        [AllowAnonymous]
        public async Task<IActionResult> ResetPassword(
            [FromBody] ResetPasswordModel model)
        {
            if (!ModelState.IsValid)
                return BadRequest(ModelState);

            if (model.NewPassword != model.ConfirmPassword)
            {
                return BadRequest(new
                {
                    message = "New password and confirm password do not match."
                });
            }

            string tokenHash = CreateHash(model.ResetToken);

            string newPasswordHash =
                BCrypt.Net.BCrypt.HashPassword(model.NewPassword);

            using var connection = GetConnection();

            await connection.OpenAsync();

            using var transaction =
                await connection.BeginTransactionAsync();

            try
            {
                string selectSql = @"
                    SELECT reset_id, user_id
                    FROM password_reset_otps
                    WHERE reset_token_hash = @TokenHash
                      AND verified_at IS NOT NULL
                      AND reset_token_expires_at > UTC_TIMESTAMP()
                      AND used_at IS NULL
                    LIMIT 1
                    FOR UPDATE";

                long resetId;
                int userId;

                using (var command = new MySqlCommand(
                    selectSql, connection, transaction))
                {
                    command.Parameters.AddWithValue(
                        "@TokenHash", tokenHash);

                    using var reader = await command.ExecuteReaderAsync();

                    if (!await reader.ReadAsync())
                    {
                        await reader.CloseAsync();
                        await transaction.RollbackAsync();

                        return BadRequest(new
                        {
                            message = "Reset session is invalid or expired. Please start again."
                        });
                    }

                    resetId = reader.GetInt64("reset_id");
                    userId = reader.GetInt32("user_id");
                }

                string updatePasswordSql = @"
                    UPDATE users
                    SET password_hash = @PasswordHash
                    WHERE user_id = @UserId
                      AND is_active = 1";

                using (var command = new MySqlCommand(
                    updatePasswordSql, connection, transaction))
                {
                    command.Parameters.AddWithValue(
                        "@PasswordHash", newPasswordHash);

                    command.Parameters.AddWithValue(
                        "@UserId", userId);

                    int updated = await command.ExecuteNonQueryAsync();

                    if (updated == 0)
                    {
                        await transaction.RollbackAsync();

                        return BadRequest(new
                        {
                            message = "Unable to update the password."
                        });
                    }
                }

                string markUsedSql = @"
                    UPDATE password_reset_otps
                    SET used_at = UTC_TIMESTAMP()
                    WHERE reset_id = @ResetId
                      AND used_at IS NULL";

                using (var command = new MySqlCommand(
                    markUsedSql, connection, transaction))
                {
                    command.Parameters.AddWithValue(
                        "@ResetId", resetId);

                    await command.ExecuteNonQueryAsync();
                }

                await transaction.CommitAsync();

                return Ok(new
                {
                    message = "Your password has been reset successfully. Please log in using your new password."
                });
            }
            catch
            {
                await transaction.RollbackAsync();
                throw;
            }
        }
    }

    // REQUEST MODELS

    public class LoginModel
    {
        [Required]
        [EmailAddress]
        public string Email { get; set; } = string.Empty;

        [Required]
        public string Password { get; set; } = string.Empty;
    }

    public class ForgotPasswordRequestModel
    {
        [Required]
        [EmailAddress]
        public string Email { get; set; } = string.Empty;
    }

    public class ForgotPasswordVerifyModel
    {
        [Required]
        [EmailAddress]
        public string Email { get; set; } = string.Empty;

        [Required]
        [RegularExpression(@"^\d{6}$")]
        public string Otp { get; set; } = string.Empty;
    }

    public class ResetPasswordModel
    {
        [Required]
        public string ResetToken { get; set; } = string.Empty;

        [Required]
        [MinLength(8)]
        public string NewPassword { get; set; } = string.Empty;

        [Required]
        [MinLength(8)]
        public string ConfirmPassword { get; set; } = string.Empty;
    }

    public class TwoFactorChallengeModel
    {
        [Required]
        public string ChallengeToken { get; set; } = string.Empty;
    }

    public class TwoFactorVerifyModel
    {
        [Required]
        public string ChallengeToken { get; set; } = string.Empty;

        [Required]
        [RegularExpression(@"^\d{6}$")]
        public string Code { get; set; } = string.Empty;
    }
}
