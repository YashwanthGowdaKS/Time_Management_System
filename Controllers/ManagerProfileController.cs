
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using MySqlConnector;
using System.Security.Claims;

namespace TimeManagementSystem.Controllers
{
    [Authorize(Roles = "Manager1,Manager2")]
    [Route("api/[controller]")]
    [ApiController]
    public class ManagerProfileController : ControllerBase
    {
        private readonly IConfiguration _configuration;

        public ManagerProfileController(IConfiguration configuration)
        {
            _configuration = configuration;
        }

        // Get the database connection string
        private string GetConnectionString()
        {
            return _configuration.GetConnectionString("DefaultConnection")
                ?? throw new InvalidOperationException(
                    "DefaultConnection is missing from configuration.");
        }

        // Get the logged-in manager's ID from the JWT token
        private int GetLoggedInManagerId()
        {
            string? userId = User.FindFirstValue(
                ClaimTypes.NameIdentifier);

            if (!int.TryParse(userId, out int managerId))
            {
                return 0;
            }

            return managerId;
        }

        // Get the logged-in manager's role from the JWT token
        private string? GetLoggedInManagerRole()
        {
            return User.FindFirstValue(ClaimTypes.Role);
        }

        // GET: api/ManagerProfile/my-account
        // Get the logged-in manager's profile
        [HttpGet("my-account")]
        public async Task<IActionResult> GetMyAccount()
        {
            int managerId = GetLoggedInManagerId();
            string? role = GetLoggedInManagerRole();

            if (managerId <= 0)
            {
                return Unauthorized(new
                {
                    message = "Invalid manager information."
                });
            }

            if (role != "Manager1" && role != "Manager2")
            {
                return Forbid();
            }

            try
            {
                using var connection =
                    new MySqlConnection(GetConnectionString());

                await connection.OpenAsync();

                string query = @"
                    SELECT
                        user_id,
                        full_name,
                        email
                    FROM users
                    WHERE user_id = @ManagerId
                    AND role = @Role
                    AND is_active = 1
                    LIMIT 1;";

                using var command =
                    new MySqlCommand(query, connection);

                command.Parameters.AddWithValue(
                    "@ManagerId", managerId);

                command.Parameters.AddWithValue(
                    "@Role", role);

                using var reader = await command.ExecuteReaderAsync();

                if (!await reader.ReadAsync())
                {
                    return NotFound(new
                    {
                        message = "Manager account not found."
                    });
                }

                return Ok(new
                {
                    managerId = "MGR-" + reader["user_id"].ToString(),
                    userId = Convert.ToInt32(reader["user_id"]),
                    fullName = reader["full_name"].ToString(),
                    email = reader["email"].ToString()
                });
            }
            catch (MySqlException ex)
            {
                Console.WriteLine(
                    "Database error: " + ex.Message);

                return StatusCode(500, new
                {
                    message = "Database error while loading manager profile."
                });
            }
            catch (Exception ex)
            {
                Console.WriteLine(ex.Message);

                return StatusCode(500, new
                {
                    message = "Something went wrong while loading the profile."
                });
            }
        }

        // PUT: api/ManagerProfile/my-account
        // Update the logged-in manager's name and email
        [HttpPut("my-account")]
        public async Task<IActionResult> UpdateMyAccount(
            [FromBody] UpdateManagerProfileRequest request)
        {
            int managerId = GetLoggedInManagerId();
            string? role = GetLoggedInManagerRole();

            if (managerId <= 0)
            {
                return Unauthorized(new
                {
                    message = "Invalid manager information."
                });
            }

            if (role != "Manager1" && role != "Manager2")
            {
                return Forbid();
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

            if (fullName.Length > 100)
            {
                return BadRequest(new
                {
                    message = "Full name cannot exceed 100 characters."
                });
            }

            if (email.Length > 150 ||
                !System.Text.RegularExpressions.Regex.IsMatch(
                    email,
                    @"^[^@\s]+@[^@\s]+\.[^@\s]+$"))
            {
                return BadRequest(new
                {
                    message = "Please enter a valid email address."
                });
            }

            try
            {
                using var connection =
                    new MySqlConnection(GetConnectionString());

                await connection.OpenAsync();

                // Check whether another user already uses this email
                string duplicateEmailQuery = @"
                    SELECT COUNT(*)
                    FROM users
                    WHERE LOWER(email) = LOWER(@Email)
                    AND user_id <> @ManagerId;";

                using (var duplicateCommand =
                    new MySqlCommand(duplicateEmailQuery, connection))
                {
                    duplicateCommand.Parameters.AddWithValue(
                        "@Email", email);

                    duplicateCommand.Parameters.AddWithValue(
                        "@ManagerId", managerId);

                    int duplicateCount = Convert.ToInt32(
                        await duplicateCommand.ExecuteScalarAsync());

                    if (duplicateCount > 0)
                    {
                        return Conflict(new
                        {
                            message = "This email address is already registered."
                        });
                    }
                }

                // Update only the logged-in manager's account
                string updateQuery = @"
                    UPDATE users
                    SET
                        full_name = @FullName,
                        email = @Email
                    WHERE user_id = @ManagerId
                    AND role = @Role
                    AND is_active = 1;";

                using var updateCommand =
                    new MySqlCommand(updateQuery, connection);

                updateCommand.Parameters.AddWithValue(
                    "@FullName", fullName);

                updateCommand.Parameters.AddWithValue(
                    "@Email", email);

                updateCommand.Parameters.AddWithValue(
                    "@ManagerId", managerId);

                updateCommand.Parameters.AddWithValue(
                    "@Role", role);

                int rowsAffected =
                    await updateCommand.ExecuteNonQueryAsync();

                // MySQL may return 0 when the values are unchanged.
                // Check whether the manager account actually exists.
                if (rowsAffected == 0)
                {
                    string checkQuery = @"
                        SELECT COUNT(*)
                        FROM users
                        WHERE user_id = @ManagerId
                        AND role = @Role
                        AND is_active = 1;";

                    using var checkCommand =
                        new MySqlCommand(checkQuery, connection);

                    checkCommand.Parameters.AddWithValue(
                        "@ManagerId", managerId);

                    checkCommand.Parameters.AddWithValue(
                        "@Role", role);

                    int accountExists = Convert.ToInt32(
                        await checkCommand.ExecuteScalarAsync());

                    if (accountExists == 0)
                    {
                        return NotFound(new
                        {
                            message = "Manager account not found."
                        });
                    }
                }

                return Ok(new
                {
                    message = "Profile updated successfully.",
                    managerId = "MGR-" + managerId,
                    userId = managerId,
                    fullName = fullName,
                    email = email
                });
            }
            catch (MySqlException ex)
            {
                Console.WriteLine(
                    "Database error: " + ex.Message);

                return StatusCode(500, new
                {
                    message = "Database error while updating manager profile."
                });
            }
            catch (Exception ex)
            {
                Console.WriteLine(ex.Message);

                return StatusCode(500, new
                {
                    message = "Something went wrong while updating the profile."
                });
            }
        }

        // POST: api/ManagerProfile/change-password
        // Change the logged-in manager's password
        [HttpPost("change-password")]
        public async Task<IActionResult> ChangePassword(
            [FromBody] ChangeManagerPasswordRequest request)
        {
            int managerId = GetLoggedInManagerId();
            string? role = GetLoggedInManagerRole();

            if (managerId <= 0)
            {
                return Unauthorized(new
                {
                    message = "Invalid manager information."
                });
            }

            if (role != "Manager1" && role != "Manager2")
            {
                return Forbid();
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

            if (System.Text.Encoding.UTF8.GetByteCount(
                    request.NewPassword) > 72)
            {
                return BadRequest(new
                {
                    message = "New password is too long."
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
                    message = "New password must be different from the current password."
                });
            }

            try
            {
                using var connection =
                    new MySqlConnection(GetConnectionString());

                await connection.OpenAsync();

                // Get the current password hash
                string selectQuery = @"
                    SELECT password_hash
                    FROM users
                    WHERE user_id = @ManagerId
                    AND role = @Role
                    AND is_active = 1
                    LIMIT 1;";

                string? storedPasswordHash = null;

                using (var selectCommand =
                    new MySqlCommand(selectQuery, connection))
                {
                    selectCommand.Parameters.AddWithValue(
                        "@ManagerId", managerId);

                    selectCommand.Parameters.AddWithValue(
                        "@Role", role);

                    object? result =
                        await selectCommand.ExecuteScalarAsync();

                    if (result == null || result == DBNull.Value)
                    {
                        return NotFound(new
                        {
                            message = "Manager account not found."
                        });
                    }

                    storedPasswordHash = result.ToString();
                }

                if (string.IsNullOrWhiteSpace(storedPasswordHash))
                {
                    return BadRequest(new
                    {
                        message = "Current password could not be verified."
                    });
                }

                // Verify the current password
                bool isPasswordValid;

                try
                {
                    isPasswordValid = BCrypt.Net.BCrypt.Verify(
                        request.CurrentPassword,
                        storedPasswordHash);
                }
                catch
                {
                    isPasswordValid = false;
                }

                if (!isPasswordValid)
                {
                    return BadRequest(new
                    {
                        message = "Current password is incorrect."
                    });
                }

                // Hash the new password
                string newPasswordHash =
                    BCrypt.Net.BCrypt.HashPassword(
                        request.NewPassword);

                // Save the new password hash
                string updateQuery = @"
                    UPDATE users
                    SET password_hash = @PasswordHash
                    WHERE user_id = @ManagerId
                    AND role = @Role
                    AND is_active = 1;";

                using var updateCommand =
                    new MySqlCommand(updateQuery, connection);

                updateCommand.Parameters.AddWithValue(
                    "@PasswordHash", newPasswordHash);

                updateCommand.Parameters.AddWithValue(
                    "@ManagerId", managerId);

                updateCommand.Parameters.AddWithValue(
                    "@Role", role);

                int rowsAffected =
                    await updateCommand.ExecuteNonQueryAsync();

                if (rowsAffected == 0)
                {
                    return StatusCode(500, new
                    {
                        message = "Password could not be updated."
                    });
                }

                return Ok(new
                {
                    message = "Password changed successfully."
                });
            }
            catch (MySqlException ex)
            {
                Console.WriteLine(
                    "Database error: " + ex.Message);

                return StatusCode(500, new
                {
                    message = "Database error while changing password."
                });
            }
            catch (Exception ex)
            {
                Console.WriteLine(ex.Message);

                return StatusCode(500, new
                {
                    message = "Something went wrong while changing the password."
                });
            }
        }
    }

    // Request model for updating manager profile
    public class UpdateManagerProfileRequest
    {
        public string FullName { get; set; } = string.Empty;

        public string Email { get; set; } = string.Empty;
    }

    // Request model for changing manager password
    public class ChangeManagerPasswordRequest
    {
        public string CurrentPassword { get; set; } = string.Empty;

        public string NewPassword { get; set; } = string.Empty;

        public string ConfirmPassword { get; set; } = string.Empty;
    }
}
