
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using MySqlConnector;
using System.Security.Claims;
using System.ComponentModel.DataAnnotations;
using BCrypt.Net;

namespace TimeManagementSystem.Controllers
{
    [ApiController]
    [Route("api/[controller]")]
    [Authorize(Roles = "Employee")]
    public class EmployeeProfileController : ControllerBase
    {
        private readonly IConfiguration _configuration;

        public EmployeeProfileController(IConfiguration configuration)
        {
            _configuration = configuration;
        }

        // Get the logged-in employee's ID from JWT
        private int GetLoggedInUserId()
        {
            string? userId = User.FindFirst(ClaimTypes.NameIdentifier)?.Value;

            if (string.IsNullOrWhiteSpace(userId) ||
                !int.TryParse(userId, out int id))
            {
                return 0;
            }

            return id;
        }

        // Get database connection string
        private string? GetConnectionString()
        {
            return _configuration.GetConnectionString("DefaultConnection");
        }

        // ----------------------------------------------------
        // 1. GET EMPLOYEE PROFILE
        // GET: /api/EmployeeProfile/my-account
        // ----------------------------------------------------

        [HttpGet("my-account")]
        public async Task<IActionResult> GetMyAccount()
        {
            int userId = GetLoggedInUserId();

            if (userId == 0)
            {
                return Unauthorized(new
                {
                    message = "Invalid login session."
                });
            }

            string? connectionString = GetConnectionString();

            if (string.IsNullOrWhiteSpace(connectionString))
            {
                return StatusCode(500, new
                {
                    message = "Database connection string is missing."
                });
            }

            try
            {
                using var connection = new MySqlConnection(connectionString);
                await connection.OpenAsync();

                string query = @"
                    SELECT user_id, full_name, email
                    FROM users
                    WHERE user_id = @UserId
                    AND role = 'Employee'
                    AND is_active = 1";

                using var command = new MySqlCommand(query, connection);

                command.Parameters.AddWithValue("@UserId", userId);

                using var reader = await command.ExecuteReaderAsync();

                if (!await reader.ReadAsync())
                {
                    return NotFound(new
                    {
                        message = "Employee account not found."
                    });
                }

                int employeeUserId = reader.GetInt32("user_id");

                string fullName = reader.IsDBNull(
                    reader.GetOrdinal("full_name"))
                    ? ""
                    : reader.GetString("full_name");

                string email = reader.IsDBNull(
                    reader.GetOrdinal("email"))
                    ? ""
                    : reader.GetString("email");

                return Ok(new
                {
                    employeeId = "EMP-" + employeeUserId,
                    userId = employeeUserId,
                    fullName = fullName,
                    email = email
                });
            }
            catch (MySqlException)
            {
                return StatusCode(500, new
                {
                    message = "A database error occurred while loading your profile."
                });
            }
        }

        // ----------------------------------------------------
        // 2. UPDATE EMPLOYEE PROFILE
        // PUT: /api/EmployeeProfile/my-account
        // ----------------------------------------------------

        [HttpPut("my-account")]
        public async Task<IActionResult> UpdateMyAccount(
            [FromBody] UpdateEmployeeProfileRequest request)
        {
            int userId = GetLoggedInUserId();

            if (userId == 0)
            {
                return Unauthorized(new
                {
                    message = "Invalid login session."
                });
            }

            if (request == null ||
                string.IsNullOrWhiteSpace(request.FullName) ||
                string.IsNullOrWhiteSpace(request.Email))
            {
                return BadRequest(new
                {
                    message = "Full name and email are required."
                });
            }

            string fullName = request.FullName.Trim();
            string email = request.Email.Trim();

            if (!new EmailAddressAttribute().IsValid(email))
            {
                return BadRequest(new
                {
                    message = "Please enter a valid email address."
                });
            }

            string? connectionString = GetConnectionString();

            if (string.IsNullOrWhiteSpace(connectionString))
            {
                return StatusCode(500, new
                {
                    message = "Database connection string is missing."
                });
            }

            try
            {
                using var connection = new MySqlConnection(connectionString);
                await connection.OpenAsync();

                // Check whether another user already uses this email
                string checkQuery = @"
                    SELECT COUNT(*)
                    FROM users
                    WHERE email = @Email
                    AND user_id <> @UserId";

                using var checkCommand = new MySqlCommand(
                    checkQuery, connection);

                checkCommand.Parameters.AddWithValue("@Email", email);
                checkCommand.Parameters.AddWithValue("@UserId", userId);

                long emailCount = Convert.ToInt64(
                    await checkCommand.ExecuteScalarAsync());

                if (emailCount > 0)
                {
                    return Conflict(new
                    {
                        message = "This email address is already used by another account."
                    });
                }

                // Update only the logged-in employee's record
                string updateQuery = @"
                    UPDATE users
                    SET full_name = @FullName,
                        email = @Email
                    WHERE user_id = @UserId
                    AND role = 'Employee'
                    AND is_active = 1";

                using var updateCommand = new MySqlCommand(
                    updateQuery, connection);

                updateCommand.Parameters.AddWithValue("@FullName", fullName);
                updateCommand.Parameters.AddWithValue("@Email", email);
                updateCommand.Parameters.AddWithValue("@UserId", userId);

                int rowsAffected = await updateCommand.ExecuteNonQueryAsync();

                if (rowsAffected == 0)
                {
                    return NotFound(new
                    {
                        message = "Employee account not found."
                    });
                }

                return Ok(new
                {
                    message = "Profile updated successfully."
                });
            }
            catch (MySqlException ex) when (ex.Number == 1062)
            {
                return Conflict(new
                {
                    message = "This email address is already registered."
                });
            }
            catch (MySqlException)
            {
                return StatusCode(500, new
                {
                    message = "A database error occurred while updating your profile."
                });
            }
        }

        // ----------------------------------------------------
        // 3. CHANGE EMPLOYEE PASSWORD
        // POST: /api/EmployeeProfile/change-password
        // ----------------------------------------------------

        [HttpPost("change-password")]
        public async Task<IActionResult> ChangePassword(
            [FromBody] ChangeEmployeePasswordRequest request)
        {
            int userId = GetLoggedInUserId();

            if (userId == 0)
            {
                return Unauthorized(new
                {
                    message = "Invalid login session."
                });
            }

            if (request == null ||
                string.IsNullOrWhiteSpace(request.CurrentPassword) ||
                string.IsNullOrWhiteSpace(request.NewPassword) ||
                string.IsNullOrWhiteSpace(request.ConfirmPassword))
            {
                return BadRequest(new
                {
                    message = "All password fields are required."
                });
            }

            if (request.NewPassword.Length < 8)
            {
                return BadRequest(new
                {
                    message = "New password must contain at least 8 characters."
                });
            }

            if (request.NewPassword != request.ConfirmPassword)
            {
                return BadRequest(new
                {
                    message = "New password and confirm password do not match."
                });
            }

            if (request.CurrentPassword == request.NewPassword)
            {
                return BadRequest(new
                {
                    message = "New password must be different from current password."
                });
            }

            string? connectionString = GetConnectionString();

            if (string.IsNullOrWhiteSpace(connectionString))
            {
                return StatusCode(500, new
                {
                    message = "Database connection string is missing."
                });
            }

            try
            {
                using var connection = new MySqlConnection(connectionString);
                await connection.OpenAsync();

                // Get the existing password hash
                string selectQuery = @"
                    SELECT password_hash
                    FROM users
                    WHERE user_id = @UserId
                    AND role = 'Employee'
                    AND is_active = 1";

                using var selectCommand = new MySqlCommand(
                    selectQuery, connection);

                selectCommand.Parameters.AddWithValue("@UserId", userId);

                object? result = await selectCommand.ExecuteScalarAsync();

                if (result == null || result == DBNull.Value)
                {
                    return NotFound(new
                    {
                        message = "Employee account not found."
                    });
                }

                string storedPasswordHash = Convert.ToString(result) ?? "";

                // Verify the current password using BCrypt
                bool isPasswordCorrect;

                try
                {
                    isPasswordCorrect = BCrypt.Net.BCrypt.Verify(
                        request.CurrentPassword,
                        storedPasswordHash);
                }
                catch (BCrypt.Net.SaltParseException)
                {
                    isPasswordCorrect = false;
                }
                catch (ArgumentException)
                {
                    isPasswordCorrect = false;
                }

                if (!isPasswordCorrect)
                {
                    return BadRequest(new
                    {
                        message = "Current password is incorrect."
                    });
                }

                // Hash the new password before saving it
                string newPasswordHash = BCrypt.Net.BCrypt.HashPassword(
                    request.NewPassword);

                string updateQuery = @"
                    UPDATE users
                    SET password_hash = @PasswordHash
                    WHERE user_id = @UserId
                    AND role = 'Employee'
                    AND is_active = 1";

                using var updateCommand = new MySqlCommand(
                    updateQuery, connection);

                updateCommand.Parameters.AddWithValue(
                    "@PasswordHash", newPasswordHash);

                updateCommand.Parameters.AddWithValue("@UserId", userId);

                await updateCommand.ExecuteNonQueryAsync();

                return Ok(new
                {
                    message = "Password changed successfully."
                });
            }
            catch (MySqlException)
            {
                return StatusCode(500, new
                {
                    message = "A database error occurred while changing your password."
                });
            }
        }
    }

    // --------------------------------------------------------
    // REQUEST MODELS
    // --------------------------------------------------------

    public class UpdateEmployeeProfileRequest
    {
        public string FullName { get; set; } = string.Empty;

        public string Email { get; set; } = string.Empty;
    }

    public class ChangeEmployeePasswordRequest
    {
        public string CurrentPassword { get; set; } = string.Empty;

        public string NewPassword { get; set; } = string.Empty;

        public string ConfirmPassword { get; set; } = string.Empty;
    }
}
