using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using MySqlConnector;
using System.ComponentModel.DataAnnotations;

namespace TimeManagementSystem.Controllers
{
    [ApiController]
    [Route("api/[controller]")]
    [Authorize(Roles = "Admin")]
    public class AdminEmployeesController : ControllerBase
    {
        private readonly IConfiguration _configuration;

        public AdminEmployeesController(IConfiguration configuration)
        {
            _configuration = configuration;
        }

        // DATABASE CONNECTION
        private MySqlConnection GetConnection()
        {
            return new MySqlConnection(
                _configuration.GetConnectionString("DefaultConnection")
            );
        }

        // GET ALL EMPLOYEES
        [HttpGet]
        public async Task<IActionResult> GetEmployees()
        {
            var employees = new List<object>();

            using var connection = GetConnection();
            await connection.OpenAsync();

            string query = @"
                SELECT
                    u.user_id,
                    u.full_name,
                    u.email,
                    u.department_id,
                    d.department_name,
                    u.manager_id,
                    m.full_name AS manager_name,
                    u.is_active,
                    u.created_at
                FROM users u
                LEFT JOIN departments d
                    ON u.department_id = d.department_id
                LEFT JOIN users m
                    ON u.manager_id = m.user_id
                    AND m.role IN ('Manager1', 'Manager2')
                WHERE u.role = 'Employee'
                ORDER BY u.user_id DESC;";

            using var command = new MySqlCommand(query, connection);
            using var reader = await command.ExecuteReaderAsync();

            while (await reader.ReadAsync())
            {
                employees.Add(new
                {
                    userId = reader.GetInt32("user_id"),
                    fullName = reader.GetString("full_name"),
                    email = reader.GetString("email"),
                    departmentId = reader.IsDBNull(reader.GetOrdinal("department_id"))
                        ? (int?)null : reader.GetInt32("department_id"),
                    departmentName = reader.IsDBNull(reader.GetOrdinal("department_name"))
                        ? "Not Assigned" : reader.GetString("department_name"),
                    managerId = reader.IsDBNull(reader.GetOrdinal("manager_id"))
                        ? (int?)null : reader.GetInt32("manager_id"),
                    managerName = reader.IsDBNull(reader.GetOrdinal("manager_name"))
                        ? "Not Assigned" : reader.GetString("manager_name"),
                    isActive = reader.GetBoolean("is_active"),
                    createdAt = reader.IsDBNull(reader.GetOrdinal("created_at"))
                        ? (DateTime?)null : reader.GetDateTime("created_at")
                });
            }

            return Ok(employees);
        }

        // GET ALL DEPARTMENTS
        [HttpGet("departments")]
        public async Task<IActionResult> GetDepartments()
        {
            var departments = new List<object>();

            using var connection = GetConnection();
            await connection.OpenAsync();

            string query = @"
                SELECT department_id, department_name
                FROM departments
                WHERE is_active = 1
                ORDER BY department_name;";

            using var command = new MySqlCommand(query, connection);
            using var reader = await command.ExecuteReaderAsync();

            while (await reader.ReadAsync())
            {
                departments.Add(new
                {
                    departmentId = reader.GetInt32("department_id"),
                    departmentName = reader.GetString("department_name")
                });
            }

            return Ok(departments);
        }

        // GET MANAGERS FOR EMPLOYEE DROPDOWN
        [HttpGet("managers")]
        public async Task<IActionResult> GetManagers()
        {
            var managers = new List<object>();

            try
            {
                using var connection = GetConnection();
                await connection.OpenAsync();

                string query = @"
                    SELECT
                        user_id AS managerId,
                        full_name AS managerName,
                        email,
                        role
                    FROM users
                    WHERE role IN ('Manager1', 'Manager2')
                    ORDER BY full_name;";

                using var command = new MySqlCommand(query, connection);
                using var reader = await command.ExecuteReaderAsync();

                while (await reader.ReadAsync())
                {
                    managers.Add(new
                    {
                        managerId = reader.GetInt32("managerId"),
                        managerName = reader.GetString("managerName"),
                        email = reader.GetString("email"),
                        role = reader.GetString("role")
                    });
                }

                return Ok(managers);
            }
            catch (Exception ex)
            {
                return StatusCode(500, new
                {
                    message = "Unable to load managers.",
                    error = ex.Message
                });
            }
        }

        // GET SINGLE EMPLOYEE
        [HttpGet("{id:int}")]
        public async Task<IActionResult> GetEmployee(int id)
        {
            using var connection = GetConnection();
            await connection.OpenAsync();

            string query = @"
                SELECT
                    u.user_id,
                    u.full_name,
                    u.email,
                    u.department_id,
                    d.department_name,
                    u.manager_id,
                    m.full_name AS manager_name,
                    u.is_active,
                    u.created_at
                FROM users u
                LEFT JOIN departments d
                    ON u.department_id = d.department_id
                LEFT JOIN users m
                    ON u.manager_id = m.user_id
                    AND m.role IN ('Manager1', 'Manager2')
                WHERE u.user_id = @Id
                  AND u.role = 'Employee';";

            using var command = new MySqlCommand(query, connection);
            command.Parameters.AddWithValue("@Id", id);

            using var reader = await command.ExecuteReaderAsync();

            if (!await reader.ReadAsync())
                return NotFound(new { message = "Employee not found." });

            var employee = new
            {
                userId = reader.GetInt32("user_id"),
                fullName = reader.GetString("full_name"),
                email = reader.GetString("email"),
                departmentId = reader.IsDBNull(reader.GetOrdinal("department_id"))
                    ? (int?)null : reader.GetInt32("department_id"),
                departmentName = reader.IsDBNull(reader.GetOrdinal("department_name"))
                    ? "Not Assigned" : reader.GetString("department_name"),
                managerId = reader.IsDBNull(reader.GetOrdinal("manager_id"))
                    ? (int?)null : reader.GetInt32("manager_id"),
                managerName = reader.IsDBNull(reader.GetOrdinal("manager_name"))
                    ? "Not Assigned" : reader.GetString("manager_name"),
                isActive = reader.GetBoolean("is_active"),
                createdAt = reader.IsDBNull(reader.GetOrdinal("created_at"))
                    ? (DateTime?)null : reader.GetDateTime("created_at")
            };

            return Ok(employee);
        }

        // ADD NEW EMPLOYEE
        [HttpPost]
        public async Task<IActionResult> AddEmployee(
            [FromBody] AdminAddEmployeeModel model)
        {
            if (!ModelState.IsValid)
                return BadRequest(ModelState);

            using var connection = GetConnection();
            await connection.OpenAsync();

            // CHECK DEPARTMENT
            if (!await DepartmentExists(connection, model.DepartmentId!.Value))
                return BadRequest(new { message = "Selected department does not exist or is inactive." });

            // CHECK MANAGER
            if (!await ManagerExists(connection, model.ManagerId!.Value))
                return BadRequest(new { message = "Selected manager does not exist." });

            // CHECK DUPLICATE EMAIL
            string emailQuery = "SELECT COUNT(*) FROM users WHERE email = @Email";

            using (var emailCommand = new MySqlCommand(emailQuery, connection))
            {
                emailCommand.Parameters.AddWithValue("@Email", model.Email.Trim());

                int count = Convert.ToInt32(await emailCommand.ExecuteScalarAsync());

                if (count > 0)
                    return BadRequest(new { message = "Email already exists." });
            }

            string passwordHash = BCrypt.Net.BCrypt.HashPassword(model.Password);

            string query = @"
                INSERT INTO users
                (
                    full_name,
                    email,
                    password_hash,
                    role,
                    department_id,
                    manager_id,
                    is_active,
                    created_at
                )
                VALUES
                (
                    @FullName,
                    @Email,
                    @PasswordHash,
                    'Employee',
                    @DepartmentId,
                    @ManagerId,
                    1,
                    NOW()
                );";

            using var command = new MySqlCommand(query, connection);

            command.Parameters.AddWithValue("@FullName", model.FullName.Trim());
            command.Parameters.AddWithValue("@Email", model.Email.Trim());
            command.Parameters.AddWithValue("@PasswordHash", passwordHash);
            command.Parameters.AddWithValue("@DepartmentId", model.DepartmentId.Value);
            command.Parameters.AddWithValue("@ManagerId", model.ManagerId.Value);

            await command.ExecuteNonQueryAsync();

            int newEmployeeId = (int)command.LastInsertedId;

            return Ok(new
            {
                message = "Employee added successfully.",
                userId = newEmployeeId
            });
        }

        // UPDATE EMPLOYEE
        [HttpPut("{id:int}")]
        public async Task<IActionResult> UpdateEmployee(
            int id,
            [FromBody] AdminUpdateEmployeeModel model)
        {
            if (!ModelState.IsValid)
                return BadRequest(ModelState);

            using var connection = GetConnection();
            await connection.OpenAsync();

            // CHECK EMPLOYEE
            string checkQuery = @"
                SELECT COUNT(*) FROM users
                WHERE user_id = @Id AND role = 'Employee';";

            using (var checkCommand = new MySqlCommand(checkQuery, connection))
            {
                checkCommand.Parameters.AddWithValue("@Id", id);

                if (Convert.ToInt32(await checkCommand.ExecuteScalarAsync()) == 0)
                    return NotFound(new { message = "Employee not found." });
            }

            // CHECK DEPARTMENT IF PROVIDED
            if (model.DepartmentId.HasValue &&
                !await DepartmentExists(connection, model.DepartmentId.Value))
            {
                return BadRequest(new { message = "Selected department does not exist or is inactive." });
            }

            // CHECK MANAGER IF PROVIDED
            if (model.ManagerId.HasValue &&
                !await ManagerExists(connection, model.ManagerId.Value))
            {
                return BadRequest(new { message = "Selected manager does not exist." });
            }

            // CHECK DUPLICATE EMAIL
            string emailQuery = @"
                SELECT COUNT(*) FROM users
                WHERE email = @Email AND user_id <> @Id;";

            using (var emailCommand = new MySqlCommand(emailQuery, connection))
            {
                emailCommand.Parameters.AddWithValue("@Email", model.Email.Trim());
                emailCommand.Parameters.AddWithValue("@Id", id);

                if (Convert.ToInt32(await emailCommand.ExecuteScalarAsync()) > 0)
                    return BadRequest(new { message = "Email already exists." });
            }

            string query = @"
                UPDATE users
                SET
                    full_name = @FullName,
                    email = @Email,
                    department_id = COALESCE(@DepartmentId, department_id),
                    manager_id = COALESCE(@ManagerId, manager_id),
                    is_active = COALESCE(@IsActive, is_active)
                WHERE user_id = @Id
                  AND role = 'Employee';";

            using var command = new MySqlCommand(query, connection);

            command.Parameters.AddWithValue("@FullName", model.FullName.Trim());
            command.Parameters.AddWithValue("@Email", model.Email.Trim());

            command.Parameters.AddWithValue(
                "@DepartmentId",
                model.DepartmentId.HasValue ? model.DepartmentId.Value : DBNull.Value
            );

            command.Parameters.AddWithValue(
                "@ManagerId",
                model.ManagerId.HasValue ? model.ManagerId.Value : DBNull.Value
            );

            command.Parameters.AddWithValue(
                "@IsActive",
                model.IsActive.HasValue ? model.IsActive.Value : DBNull.Value
            );

            command.Parameters.AddWithValue("@Id", id);

            await command.ExecuteNonQueryAsync();

            return Ok(new { message = "Employee updated successfully." });
        }

        // DELETE EMPLOYEE (SOFT DELETE)
        [HttpDelete("{id:int}")]
        public async Task<IActionResult> DeleteEmployee(int id)
        {
            using var connection = GetConnection();
            await connection.OpenAsync();

            string query = @"
                UPDATE users
                SET is_active = 0
                WHERE user_id = @Id
                  AND role = 'Employee';";

            using var command = new MySqlCommand(query, connection);
            command.Parameters.AddWithValue("@Id", id);

            int rows = await command.ExecuteNonQueryAsync();

            if (rows == 0)
                return NotFound(new { message = "Employee not found." });

            return Ok(new { message = "Employee deactivated successfully." });
        }

        // CHECK DEPARTMENT EXISTS
        private async Task<bool> DepartmentExists(
            MySqlConnection connection,
            int departmentId)
        {
            string query = @"
                SELECT COUNT(*) FROM departments
                WHERE department_id = @DepartmentId
                  AND is_active = 1;";

            using var command = new MySqlCommand(query, connection);
            command.Parameters.AddWithValue("@DepartmentId", departmentId);

            return Convert.ToInt32(await command.ExecuteScalarAsync()) > 0;
        }

        // CHECK MANAGER EXISTS
        private async Task<bool> ManagerExists(
            MySqlConnection connection,
            int managerId)
        {
            string query = @"
                SELECT COUNT(*) FROM users
                WHERE user_id = @ManagerId
                  AND role IN ('Manager1', 'Manager2');";

            using var command = new MySqlCommand(query, connection);
            command.Parameters.AddWithValue("@ManagerId", managerId);

            return Convert.ToInt32(await command.ExecuteScalarAsync()) > 0;
        }
    }

    // ADD EMPLOYEE MODEL
    public class AdminAddEmployeeModel
    {
        [Required]
        public string FullName { get; set; } = "";

        [Required]
        [EmailAddress]
        public string Email { get; set; } = "";

        [Required]
        public string Password { get; set; } = "";

        [Required]
        public int? DepartmentId { get; set; }

        [Required]
        public int? ManagerId { get; set; }
    }

    // UPDATE EMPLOYEE MODEL
    public class AdminUpdateEmployeeModel
    {
        [Required]
        public string FullName { get; set; } = "";

        [Required]
        [EmailAddress]
        public string Email { get; set; } = "";

        public int? DepartmentId { get; set; }

        public int? ManagerId { get; set; }

        public bool? IsActive { get; set; }
    }
}
