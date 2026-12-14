
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using MySqlConnector;
using System.Security.Claims;
using System.Text.RegularExpressions;

namespace TimeManagementSystem.Controllers
{
    [Route("api/[controller]")]
    [ApiController]
    [Authorize(Roles = "Admin")]
    public class AdminProfileController : ControllerBase
    {
        private readonly IConfiguration _configuration;

        public AdminProfileController(IConfiguration configuration)
        {
            _configuration = configuration;
        }

        // GET: api/AdminProfile/my-account
        [HttpGet("my-account")]
        public async Task<IActionResult> GetMyAccount()
        {
            try
            {
                int? userId = GetCurrentUserId();

                if (userId == null)
                {
                    return Unauthorized(new
                    {
                        message = "Admin user ID was not found in the JWT token."
                    });
                }

                string? connectionString =
                    _configuration.GetConnectionString("DefaultConnection");

                if (string.IsNullOrWhiteSpace(connectionString))
                {
                    return StatusCode(500, new
                    {
                        message = "Database connection string is missing."
                    });
                }

                using var connection =
                    new MySqlConnection(connectionString);

                await connection.OpenAsync();

                string query = @"
                    SELECT
                        user_id,
                        full_name,
                        email,
                        role,
                        is_active,
                        created_at
                    FROM users
                    WHERE user_id = @UserId
                    AND role = 'Admin'
                    LIMIT 1";

                using var command =
                    new MySqlCommand(query, connection);

                command.Parameters.AddWithValue(
                    "@UserId", userId.Value);

                using var reader =
                    await command.ExecuteReaderAsync();

                if (!await reader.ReadAsync())
                {
                    return NotFound(new
                    {
                        message = "Admin account not found."
                    });
                }

                DateTime? createdAt = reader.IsDBNull(
                    reader.GetOrdinal("created_at"))
                    ? (DateTime?)null
                    : reader.GetDateTime("created_at");

                return Ok(new
                {
                    userId = reader.GetInt32("user_id"),
                    fullName = reader.GetString("full_name"),
                    email = reader.GetString("email"),
                    role = reader.GetString("role"),
                    isActive = reader.GetBoolean("is_active"),
                    createdAt = createdAt
                });
            }
            catch (MySqlException ex)
            {
                return StatusCode(500, new
                {
                    message = "Database error while retrieving admin account.",
                    error = ex.Message
                });
            }
            catch (Exception ex)
            {
                return StatusCode(500, new
                {
                    message = "Unable to retrieve admin account.",
                    error = ex.Message
                });
            }
        }

        // PUT: api/AdminProfile/my-account
        [HttpPut("my-account")]
        public async Task<IActionResult> UpdateMyAccount(
            [FromBody] UpdateAdminProfileRequest request)
        {
            try
            {
                int? userId = GetCurrentUserId();

                if (userId == null)
                {
                    return Unauthorized(new
                    {
                        message = "Admin user ID was not found in the JWT token."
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

                if (fullName.Length > 100)
                {
                    return BadRequest(new
                    {
                        message = "Full name cannot exceed 100 characters."
                    });
                }

                if (email.Length > 150 ||
                    !Regex.IsMatch(
                        email,
                        @"^[^\s@]+@[^\s@]+\.[^\s@]+$"))
                {
                    return BadRequest(new
                    {
                        message = "Please enter a valid email address."
                    });
                }

                string? connectionString =
                    _configuration.GetConnectionString("DefaultConnection");

                if (string.IsNullOrWhiteSpace(connectionString))
                {
                    return StatusCode(500, new
                    {
                        message = "Database connection string is missing."
                    });
                }

                using var connection =
                    new MySqlConnection(connectionString);

                await connection.OpenAsync();

                string query = @"
                    UPDATE users
                    SET
                        full_name = @FullName,
                        email = @Email
                    WHERE user_id = @UserId
                    AND role = 'Admin'";

                using var command =
                    new MySqlCommand(query, connection);

                command.Parameters.AddWithValue(
                    "@FullName", fullName);

                command.Parameters.AddWithValue(
                    "@Email", email);

                command.Parameters.AddWithValue(
                    "@UserId", userId.Value);

                int rowsAffected =
                    await command.ExecuteNonQueryAsync();

                if (rowsAffected == 0)
                {
                    string checkQuery = @"
                        SELECT COUNT(*)
                        FROM users
                        WHERE user_id = @UserId
                        AND role = 'Admin'";

                    using var checkCommand =
                        new MySqlCommand(checkQuery, connection);

                    checkCommand.Parameters.AddWithValue(
                        "@UserId", userId.Value);

                    long accountExists = Convert.ToInt64(
                        await checkCommand.ExecuteScalarAsync());

                    if (accountExists == 0)
                    {
                        return NotFound(new
                        {
                            message = "Admin account not found."
                        });
                    }
                }

                return Ok(new
                {
                    message = "Admin account updated successfully.",
                    fullName = fullName,
                    email = email
                });
            }
            catch (MySqlException ex) when (ex.Number == 1062)
            {
                return Conflict(new
                {
                    message = "This email address is already registered."
                });
            }
            catch (MySqlException ex)
            {
                return StatusCode(500, new
                {
                    message = "Database error while updating admin account.",
                    error = ex.Message
                });
            }
            catch (Exception ex)
            {
                return StatusCode(500, new
                {
                    message = "Unable to update admin account.",
                    error = ex.Message
                });
            }
        }

        // Get the logged-in admin's ID from JWT claims
        private int? GetCurrentUserId()
        {
            string? id =
                User.FindFirst(ClaimTypes.NameIdentifier)?.Value
                ?? User.FindFirst("user_id")?.Value
                ?? User.FindFirst("sub")?.Value;

            if (int.TryParse(id, out int userId))
            {
                return userId;
            }

            return null;
        }
    }

    // Request model for updating admin profile
    public class UpdateAdminProfileRequest
    {
        public string FullName { get; set; } = string.Empty;

        public string Email { get; set; } = string.Empty;
    }
}
