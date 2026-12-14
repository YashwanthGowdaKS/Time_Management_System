
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using MySqlConnector;
using System.ComponentModel.DataAnnotations;

namespace TimeManagementSystem.Controllers
{
    [Route("api/[controller]")]
    [ApiController]
    [Authorize(Roles = "Admin")]
    public class AdminManagersController : ControllerBase
    {
        private readonly IConfiguration _configuration;

        public AdminManagersController(IConfiguration configuration)
        {
            _configuration = configuration;
        }

        private MySqlConnection GetConnection()
        {
            string connectionString =
                _configuration.GetConnectionString("DefaultConnection")
                ?? throw new InvalidOperationException(
                    "DefaultConnection is missing from configuration.");

            return new MySqlConnection(connectionString);
        }

        // GET: api/AdminManagers
        // Get all managers with their actual assigned employee count
        [HttpGet]
        public async Task<IActionResult> GetManagers()
        {
            var managers = new List<object>();

            try
            {
                using var connection = GetConnection();
                await connection.OpenAsync();

                string query = @"
                    SELECT
                        u.user_id,
                        u.full_name,
                        u.email,
                        u.role,
                        u.department_id,
                        d.department_name,
                        u.is_active,
                        u.created_at,

                        (
                            SELECT COUNT(*)
                            FROM users e
                            WHERE e.manager_id = u.user_id
                            AND e.role = 'Employee'
                        ) AS team_size

                    FROM users u

                    LEFT JOIN departments d
                        ON u.department_id = d.department_id

                    WHERE u.role IN ('Manager1', 'Manager2')

                    ORDER BY u.user_id DESC;";

                using var command = new MySqlCommand(query, connection);
                using var reader = await command.ExecuteReaderAsync();

                while (await reader.ReadAsync())
                {
                    managers.Add(new
                    {
                        id = reader.GetInt32("user_id"),
                        userId = reader.GetInt32("user_id"),

                        fullName = reader.GetString("full_name"),
                        email = reader.GetString("email"),
                        role = reader.GetString("role"),

                        departmentId = reader.IsDBNull(
                            reader.GetOrdinal("department_id"))
                            ? (int?)null
                            : reader.GetInt32("department_id"),

                        departmentName = reader.IsDBNull(
                            reader.GetOrdinal("department_name"))
                            ? ""
                            : reader.GetString("department_name"),

                        isActive = reader.GetBoolean("is_active"),

                        createdAt = reader.IsDBNull(
                            reader.GetOrdinal("created_at"))
                            ? (DateTime?)null
                            : reader.GetDateTime("created_at"),

                        // Actual assigned employee count
                        teamSize = reader.GetInt32("team_size")
                    });
                }

                return Ok(managers);
            }
            catch (Exception ex)
            {
                return StatusCode(500, new
                {
                    message = "Unable to retrieve managers.",
                    error = ex.Message
                });
            }
        }

        // GET: api/AdminManagers/departments
        // Get departments
        [HttpGet("departments")]
        public async Task<IActionResult> GetDepartments()
        {
            var departments = new List<object>();

            try
            {
                using var connection = GetConnection();
                await connection.OpenAsync();

                string query = @"
                    SELECT department_id, department_name
                    FROM departments
                    ORDER BY department_name;";

                using var command = new MySqlCommand(query, connection);
                using var reader = await command.ExecuteReaderAsync();

                while (await reader.ReadAsync())
                {
                    departments.Add(new
                    {
                        departmentId = reader.GetInt32("department_id"),
                        id = reader.GetInt32("department_id"),
                        departmentName = reader.GetString("department_name"),
                        name = reader.GetString("department_name")
                    });
                }

                return Ok(departments);
            }
            catch (Exception ex)
            {
                return StatusCode(500, new
                {
                    message = "Unable to retrieve departments.",
                    error = ex.Message
                });
            }
        }

        // GET: api/AdminManagers/7
        // Get one manager with actual team size
        [HttpGet("{id:int}")]
        public async Task<IActionResult> GetManager(int id)
        {
            try
            {
                using var connection = GetConnection();
                await connection.OpenAsync();

                string query = @"
                    SELECT
                        u.user_id,
                        u.full_name,
                        u.email,
                        u.role,
                        u.department_id,
                        d.department_name,
                        u.is_active,
                        u.created_at,

                        (
                            SELECT COUNT(*)
                            FROM users e
                            WHERE e.manager_id = u.user_id
                            AND e.role = 'Employee'
                        ) AS team_size

                    FROM users u

                    LEFT JOIN departments d
                        ON u.department_id = d.department_id

                    WHERE u.user_id = @Id
                    AND u.role IN ('Manager1', 'Manager2')

                    LIMIT 1;";

                using var command = new MySqlCommand(query, connection);
                command.Parameters.AddWithValue("@Id", id);

                using var reader = await command.ExecuteReaderAsync();

                if (!await reader.ReadAsync())
                {
                    return NotFound(new
                    {
                        message = "Manager not found."
                    });
                }

                return Ok(new
                {
                    id = reader.GetInt32("user_id"),
                    userId = reader.GetInt32("user_id"),
                    fullName = reader.GetString("full_name"),
                    email = reader.GetString("email"),
                    role = reader.GetString("role"),

                    departmentId = reader.IsDBNull(
                        reader.GetOrdinal("department_id"))
                        ? (int?)null
                        : reader.GetInt32("department_id"),

                    departmentName = reader.IsDBNull(
                        reader.GetOrdinal("department_name"))
                        ? ""
                        : reader.GetString("department_name"),

                    isActive = reader.GetBoolean("is_active"),

                    createdAt = reader.IsDBNull(
                        reader.GetOrdinal("created_at"))
                        ? (DateTime?)null
                        : reader.GetDateTime("created_at"),

                    teamSize = reader.GetInt32("team_size")
                });
            }
            catch (Exception ex)
            {
                return StatusCode(500, new
                {
                    message = "Unable to retrieve manager.",
                    error = ex.Message
                });
            }
        }

        // GET: api/AdminManagers/7/team
        // Get all employees assigned to a manager
        [HttpGet("{id:int}/team")]
        public async Task<IActionResult> GetManagerTeam(int id)
        {
            var employees = new List<object>();

            try
            {
                using var connection = GetConnection();
                await connection.OpenAsync();

                // Verify manager exists
                string managerQuery = @"
                    SELECT COUNT(*)
                    FROM users
                    WHERE user_id = @Id
                    AND role IN ('Manager1', 'Manager2');";

                using (var managerCommand =
                    new MySqlCommand(managerQuery, connection))
                {
                    managerCommand.Parameters.AddWithValue("@Id", id);

                    int managerExists = Convert.ToInt32(
                        await managerCommand.ExecuteScalarAsync());

                    if (managerExists == 0)
                    {
                        return NotFound(new
                        {
                            message = "Manager not found."
                        });
                    }
                }

                string query = @"
                    SELECT
                        e.user_id,
                        e.full_name,
                        e.email,
                        e.department_id,
                        d.department_name,
                        e.is_active

                    FROM users e

                    LEFT JOIN departments d
                        ON e.department_id = d.department_id

                    WHERE e.manager_id = @ManagerId
                    AND e.role = 'Employee'

                    ORDER BY e.full_name;";

                using var command = new MySqlCommand(query, connection);
                command.Parameters.AddWithValue("@ManagerId", id);

                using var reader = await command.ExecuteReaderAsync();

                while (await reader.ReadAsync())
                {
                    employees.Add(new
                    {
                        id = reader.GetInt32("user_id"),
                        userId = reader.GetInt32("user_id"),

                        fullName = reader.GetString("full_name"),
                        email = reader.GetString("email"),

                        departmentId = reader.IsDBNull(
                            reader.GetOrdinal("department_id"))
                            ? (int?)null
                            : reader.GetInt32("department_id"),

                        departmentName = reader.IsDBNull(
                            reader.GetOrdinal("department_name"))
                            ? ""
                            : reader.GetString("department_name"),

                        isActive = reader.GetBoolean("is_active")
                    });
                }

                return Ok(employees);
            }
            catch (Exception ex)
            {
                return StatusCode(500, new
                {
                    message = "Unable to retrieve manager team.",
                    error = ex.Message
                });
            }
        }

        // POST: api/AdminManagers
        // Create manager
        [HttpPost]
        public async Task<IActionResult> CreateManager(
            [FromBody] ManagerRequest request)
        {
            if (string.IsNullOrWhiteSpace(request.FullName) ||
                string.IsNullOrWhiteSpace(request.Email) ||
                string.IsNullOrWhiteSpace(request.Password))
            {
                return BadRequest(new
                {
                    message = "Name, email and password are required."
                });
            }

            if (request.Password.Length < 8)
            {
                return BadRequest(new
                {
                    message = "Password must contain at least 8 characters."
                });
            }

            if (!IsValidRole(request.Role))
            {
                return BadRequest(new
                {
                    message = "Role must be Manager1 or Manager2."
                });
            }

            try
            {
                using var connection = GetConnection();
                await connection.OpenAsync();

                string checkQuery = @"
                    SELECT COUNT(*)
                    FROM users
                    WHERE email = @Email;";

                using (var checkCommand =
                    new MySqlCommand(checkQuery, connection))
                {
                    checkCommand.Parameters.AddWithValue(
                        "@Email", request.Email.Trim());

                    int count = Convert.ToInt32(
                        await checkCommand.ExecuteScalarAsync());

                    if (count > 0)
                    {
                        return Conflict(new
                        {
                            message = "This email address already exists."
                        });
                    }
                }

                string passwordHash =
                    BCrypt.Net.BCrypt.HashPassword(request.Password);

                string insertQuery = @"
                    INSERT INTO users
                    (
                        full_name,
                        email,
                        password_hash,
                        role,
                        department_id,
                        is_active,
                        created_at
                    )
                    VALUES
                    (
                        @FullName,
                        @Email,
                        @PasswordHash,
                        @Role,
                        @DepartmentId,
                        @IsActive,
                        NOW()
                    );";

                using var command =
                    new MySqlCommand(insertQuery, connection);

                command.Parameters.AddWithValue(
                    "@FullName", request.FullName.Trim());

                command.Parameters.AddWithValue(
                    "@Email", request.Email.Trim());

                command.Parameters.AddWithValue(
                    "@PasswordHash", passwordHash);

                command.Parameters.AddWithValue(
                    "@Role", request.Role);

                command.Parameters.AddWithValue(
                    "@DepartmentId",
                    request.DepartmentId.HasValue
                        ? request.DepartmentId.Value
                        : DBNull.Value);

                command.Parameters.AddWithValue(
                    "@IsActive", request.IsActive);

                await command.ExecuteNonQueryAsync();

                return Ok(new
                {
                    message = "Manager created successfully."
                });
            }
            catch (Exception ex)
            {
                return StatusCode(500, new
                {
                    message = "Unable to create manager.",
                    error = ex.Message
                });
            }
        }

        // PUT: api/AdminManagers/7
        // Update manager
        [HttpPut("{id:int}")]
        public async Task<IActionResult> UpdateManager(
            int id,
            [FromBody] ManagerRequest request)
        {
            if (string.IsNullOrWhiteSpace(request.FullName) ||
                string.IsNullOrWhiteSpace(request.Email))
            {
                return BadRequest(new
                {
                    message = "Name and email are required."
                });
            }

            if (!IsValidRole(request.Role))
            {
                return BadRequest(new
                {
                    message = "Role must be Manager1 or Manager2."
                });
            }

            if (!string.IsNullOrWhiteSpace(request.Password) &&
                request.Password.Length < 8)
            {
                return BadRequest(new
                {
                    message = "New password must contain at least 8 characters."
                });
            }

            try
            {
                using var connection = GetConnection();
                await connection.OpenAsync();

                string managerCheck = @"
                    SELECT COUNT(*)
                    FROM users
                    WHERE user_id = @Id
                    AND role IN ('Manager1', 'Manager2');";

                using (var checkCommand =
                    new MySqlCommand(managerCheck, connection))
                {
                    checkCommand.Parameters.AddWithValue("@Id", id);

                    int count = Convert.ToInt32(
                        await checkCommand.ExecuteScalarAsync());

                    if (count == 0)
                    {
                        return NotFound(new
                        {
                            message = "Manager not found."
                        });
                    }
                }

                string emailCheck = @"
                    SELECT COUNT(*)
                    FROM users
                    WHERE email = @Email
                    AND user_id <> @Id;";

                using (var emailCommand =
                    new MySqlCommand(emailCheck, connection))
                {
                    emailCommand.Parameters.AddWithValue(
                        "@Email", request.Email.Trim());

                    emailCommand.Parameters.AddWithValue("@Id", id);

                    int emailCount = Convert.ToInt32(
                        await emailCommand.ExecuteScalarAsync());

                    if (emailCount > 0)
                    {
                        return Conflict(new
                        {
                            message = "This email address is already used by another account."
                        });
                    }
                }

                string? passwordHash = null;

                if (!string.IsNullOrWhiteSpace(request.Password))
                {
                    passwordHash =
                        BCrypt.Net.BCrypt.HashPassword(request.Password);
                }

                string updateQuery = @"
                    UPDATE users
                    SET
                        full_name = @FullName,
                        email = @Email,
                        role = @Role,
                        department_id = @DepartmentId,
                        is_active = @IsActive,
                        password_hash = COALESCE(@PasswordHash, password_hash)
                    WHERE user_id = @Id
                    AND role IN ('Manager1', 'Manager2');";

                using var command =
                    new MySqlCommand(updateQuery, connection);

                command.Parameters.AddWithValue(
                    "@FullName", request.FullName.Trim());

                command.Parameters.AddWithValue(
                    "@Email", request.Email.Trim());

                command.Parameters.AddWithValue(
                    "@Role", request.Role);

                command.Parameters.AddWithValue(
                    "@DepartmentId",
                    request.DepartmentId.HasValue
                        ? request.DepartmentId.Value
                        : DBNull.Value);

                command.Parameters.AddWithValue(
                    "@IsActive", request.IsActive);

                command.Parameters.AddWithValue(
                    "@PasswordHash",
                    passwordHash == null
                        ? DBNull.Value
                        : passwordHash);

                command.Parameters.AddWithValue("@Id", id);

                await command.ExecuteNonQueryAsync();

                return Ok(new
                {
                    message = passwordHash == null
                        ? "Manager details updated successfully."
                        : "Manager details and password updated successfully."
                });
            }
            catch (Exception ex)
            {
                return StatusCode(500, new
                {
                    message = "Unable to update manager.",
                    error = ex.Message
                });
            }
        }

        // DELETE: api/AdminManagers/7
        // Deactivate manager
        [HttpDelete("{id:int}")]
        public async Task<IActionResult> DeactivateManager(int id)
        {
            try
            {
                using var connection = GetConnection();
                await connection.OpenAsync();

                string query = @"
                    UPDATE users
                    SET is_active = 0
                    WHERE user_id = @Id
                    AND role IN ('Manager1', 'Manager2');";

                using var command = new MySqlCommand(query, connection);
                command.Parameters.AddWithValue("@Id", id);

                int affectedRows = await command.ExecuteNonQueryAsync();

                if (affectedRows == 0)
                {
                    return NotFound(new
                    {
                        message = "Manager not found."
                    });
                }

                return Ok(new
                {
                    message = "Manager deactivated successfully."
                });
            }
            catch (Exception ex)
            {
                return StatusCode(500, new
                {
                    message = "Unable to deactivate manager.",
                    error = ex.Message
                });
            }
        }

        private static bool IsValidRole(string? role)
        {
            return role == "Manager1" || role == "Manager2";
        }
    }

    public class ManagerRequest
    {
        [Required]
        public string FullName { get; set; } = "";

        [Required]
        [EmailAddress]
        public string Email { get; set; } = "";

        public string? Password { get; set; }

        [Required]
        public string Role { get; set; } = "";

        public int? DepartmentId { get; set; }

        public bool IsActive { get; set; } = true;
    }
}
