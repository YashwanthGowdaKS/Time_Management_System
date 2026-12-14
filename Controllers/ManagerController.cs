
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using MySqlConnector;
using System.Net.Mail;
using System.Security.Claims;
using System.Globalization;

namespace TimeManagementSystem.Controllers
{
    [ApiController]
    [Route("api/[controller]")]
    [Authorize(Roles = "Manager1,Manager2")]
    public class ManagerController : ControllerBase
    {
        private readonly IConfiguration _configuration;

        public ManagerController(IConfiguration configuration)
        {
            _configuration = configuration;
        }

        private string ConnectionString =>
            _configuration.GetConnectionString("DefaultConnection")
            ?? throw new InvalidOperationException(
                "Database connection string is missing.");

        // ---------------------------------------------------------
        // CURRENT MANAGER DETAILS
        // ---------------------------------------------------------

        private int GetManagerId()
        {
            string? id = User.FindFirstValue(ClaimTypes.NameIdentifier);

            if (!int.TryParse(id, out int managerId))
                throw new UnauthorizedAccessException(
                    "Invalid manager identity.");

            return managerId;
        }

        private string GetManagerName()
        {
            return User.FindFirstValue(ClaimTypes.Name)
                   ?? "Unknown Manager";
        }

        private string GetManagerRole()
        {
            return User.FindFirstValue(ClaimTypes.Role)
                   ?? "Manager";
        }

        // ---------------------------------------------------------
        // ACTIVITY LOGGING
        // ---------------------------------------------------------

        private async Task LogActivityAsync(
            MySqlConnection connection,
            MySqlTransaction? transaction,
            int? userId,
            string userName,
            string userRole,
            string activityType,
            string description)
        {
            const string sql = @"
                INSERT INTO activity_logs
                (
                    user_id,
                    user_name,
                    user_role,
                    activity_type,
                    description,
                    created_at
                )
                VALUES
                (
                    @UserId,
                    @UserName,
                    @UserRole,
                    @ActivityType,
                    @Description,
                    NOW()
                );";

            await using var command =
                new MySqlCommand(sql, connection);

            if (transaction != null)
                command.Transaction = transaction;

            command.Parameters.AddWithValue(
                "@UserId",
                userId.HasValue
                    ? (object)userId.Value
                    : DBNull.Value);

            command.Parameters.AddWithValue("@UserName", userName);
            command.Parameters.AddWithValue("@UserRole", userRole);
            command.Parameters.AddWithValue("@ActivityType", activityType);
            command.Parameters.AddWithValue("@Description", description);

            await command.ExecuteNonQueryAsync();
        }

        // ---------------------------------------------------------
        // NOTIFICATION INSERTION
        // ---------------------------------------------------------

        private async Task InsertNotificationAsync(
            MySqlConnection connection,
            MySqlTransaction transaction,
            int userId,
            string message,
            string notificationType)
        {
            const string sql = @"
                INSERT INTO notifications
                (
                    user_id,
                    message,
                    notification_type,
                    is_read,
                    created_at
                )
                VALUES
                (
                    @UserId,
                    @Message,
                    @NotificationType,
                    0,
                    NOW()
                );";

            await using var command =
                new MySqlCommand(sql, connection, transaction);

            command.Parameters.AddWithValue("@UserId", userId);
            command.Parameters.AddWithValue("@Message", message);
            command.Parameters.AddWithValue(
                "@NotificationType", notificationType);

            await command.ExecuteNonQueryAsync();
        }

        // =========================================================
        // 1. GET DEPARTMENTS
        // GET: api/Manager/departments
        // =========================================================

        [HttpGet("departments")]
        public async Task<IActionResult> GetDepartments()
        {
            var departments = new List<object>();

            await using var connection =
                new MySqlConnection(ConnectionString);

            await connection.OpenAsync();

            const string sql = @"
                SELECT department_id, department_name
                FROM departments
                WHERE is_active = TRUE
                ORDER BY department_name";

            await using var command =
                new MySqlCommand(sql, connection);

            await using var reader =
                await command.ExecuteReaderAsync();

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

        // =========================================================
        // 2. GET MANAGER'S EMPLOYEES
        // GET: api/Manager/employees
        // =========================================================

        [HttpGet("employees")]
        public async Task<IActionResult> GetEmployees()
        {
            int managerId = GetManagerId();
            var employees = new List<object>();

            await using var connection =
                new MySqlConnection(ConnectionString);

            await connection.OpenAsync();

            const string sql = @"
                SELECT
                    u.user_id,
                    u.full_name,
                    u.email,
                    u.role,
                    u.department_id,
                    d.department_name,
                    u.manager_id,
                    u.is_active,
                    u.created_at
                FROM users u
                LEFT JOIN departments d
                    ON u.department_id = d.department_id
                WHERE u.manager_id = @ManagerId
                  AND u.role = 'Employee'
                ORDER BY u.full_name";

            await using var command =
                new MySqlCommand(sql, connection);

            command.Parameters.AddWithValue("@ManagerId", managerId);

            await using var reader =
                await command.ExecuteReaderAsync();

            while (await reader.ReadAsync())
            {
                employees.Add(new
                {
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
                        ? "Not assigned"
                        : reader.GetString("department_name"),

                    managerId = reader.IsDBNull(
                        reader.GetOrdinal("manager_id"))
                        ? (int?)null
                        : reader.GetInt32("manager_id"),

                    isActive = Convert.ToBoolean(reader["is_active"]),

                    createdAt = reader.IsDBNull(
                        reader.GetOrdinal("created_at"))
                        ? (DateTime?)null
                        : reader.GetDateTime("created_at")
                });
            }

            return Ok(employees);
        }

        // =========================================================
        // 3. ADD EMPLOYEE
        // POST: api/Manager/employees
        // =========================================================

        [HttpPost("employees")]
        public async Task<IActionResult> AddEmployee(
            [FromBody] ManagerAddEmployeeModel model)
        {
            if (model == null ||
                string.IsNullOrWhiteSpace(model.FullName) ||
                string.IsNullOrWhiteSpace(model.Email) ||
                string.IsNullOrWhiteSpace(model.Password))
            {
                return BadRequest(new
                {
                    message = "Name, email and password are required."
                });
            }

            string fullName = model.FullName.Trim();
            string email = model.Email.Trim();

            if (fullName.Length > 100 ||
                email.Length > 100 ||
                model.Password.Length < 8)
            {
                return BadRequest(new
                {
                    message = "Name and email must not exceed 100 characters. Password must contain at least 8 characters."
                });
            }

            if (!IsValidEmail(email))
            {
                return BadRequest(new
                {
                    message = "Enter a valid email address."
                });
            }

            int managerId = GetManagerId();

            await using var connection =
                new MySqlConnection(ConnectionString);

            await connection.OpenAsync();

            if (!await DepartmentExists(connection, model.DepartmentId))
            {
                return BadRequest(new
                {
                    message = "Selected department does not exist or is inactive."
                });
            }

            string passwordHash =
                BCrypt.Net.BCrypt.HashPassword(model.Password);

            await using var transaction =
                await connection.BeginTransactionAsync();

            try
            {
                const string sql = @"
                    INSERT INTO users
                    (
                        full_name,
                        email,
                        password_hash,
                        role,
                        department_id,
                        manager_id,
                        is_active
                    )
                    VALUES
                    (
                        @FullName,
                        @Email,
                        @PasswordHash,
                        'Employee',
                        @DepartmentId,
                        @ManagerId,
                        TRUE
                    )";

                long employeeId;

                await using (var command =
                    new MySqlCommand(sql, connection, transaction))
                {
                    command.Parameters.AddWithValue("@FullName", fullName);
                    command.Parameters.AddWithValue("@Email", email);
                    command.Parameters.AddWithValue(
                        "@PasswordHash", passwordHash);

                    command.Parameters.AddWithValue(
                        "@DepartmentId",
                        (object?)model.DepartmentId ?? DBNull.Value);

                    command.Parameters.AddWithValue("@ManagerId", managerId);

                    await command.ExecuteNonQueryAsync();
                    employeeId = command.LastInsertedId;
                }

                await LogActivityAsync(
                    connection,
                    transaction,
                    managerId,
                    GetManagerName(),
                    GetManagerRole(),
                    "Employee Created",
                    $"Manager created employee account for '{fullName}' ({email}).");

                await transaction.CommitAsync();

                return Ok(new
                {
                    message = "Employee added successfully.",
                    employeeId = employeeId
                });
            }
            catch (MySqlException ex) when (ex.Number == 1062)
            {
                await transaction.RollbackAsync();

                return Conflict(new
                {
                    message = "This email address is already registered."
                });
            }
            catch
            {
                await transaction.RollbackAsync();
                throw;
            }
        }

        // =========================================================
        // 4. GET SINGLE EMPLOYEE
        // GET: api/Manager/employees/5
        // =========================================================

        [HttpGet("employees/{id:int}")]
        public async Task<IActionResult> GetEmployee(int id)
        {
            int managerId = GetManagerId();

            await using var connection =
                new MySqlConnection(ConnectionString);

            await connection.OpenAsync();

            const string sql = @"
                SELECT
                    u.user_id,
                    u.full_name,
                    u.email,
                    u.role,
                    u.department_id,
                    d.department_name,
                    u.manager_id,
                    u.is_active,
                    u.created_at
                FROM users u
                LEFT JOIN departments d
                    ON u.department_id = d.department_id
                WHERE u.user_id = @EmployeeId
                  AND u.manager_id = @ManagerId
                  AND u.role = 'Employee'
                LIMIT 1";

            await using var command =
                new MySqlCommand(sql, connection);

            command.Parameters.AddWithValue("@EmployeeId", id);
            command.Parameters.AddWithValue("@ManagerId", managerId);

            await using var reader =
                await command.ExecuteReaderAsync();

            if (!await reader.ReadAsync())
            {
                return NotFound(new
                {
                    message = "Employee not found in your team."
                });
            }

            return Ok(new
            {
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
                    ? "Not assigned"
                    : reader.GetString("department_name"),

                managerId = reader.IsDBNull(
                    reader.GetOrdinal("manager_id"))
                    ? (int?)null
                    : reader.GetInt32("manager_id"),

                isActive = Convert.ToBoolean(reader["is_active"]),

                createdAt = reader.IsDBNull(
                    reader.GetOrdinal("created_at"))
                    ? (DateTime?)null
                    : reader.GetDateTime("created_at")
            });
        }

        // =========================================================
        // 5. UPDATE EMPLOYEE
        // PUT: api/Manager/employees/5
        // =========================================================

        [HttpPut("employees/{id:int}")]
        public async Task<IActionResult> UpdateEmployee(
            int id,
            [FromBody] ManagerUpdateEmployeeModel model)
        {
            if (model == null ||
                string.IsNullOrWhiteSpace(model.FullName) ||
                string.IsNullOrWhiteSpace(model.Email))
            {
                return BadRequest(new
                {
                    message = "Name and email are required."
                });
            }

            string fullName = model.FullName.Trim();
            string email = model.Email.Trim();

            if (fullName.Length > 100 || email.Length > 100)
            {
                return BadRequest(new
                {
                    message = "Name and email must not exceed 100 characters."
                });
            }

            if (!IsValidEmail(email))
            {
                return BadRequest(new
                {
                    message = "Enter a valid email address."
                });
            }

            int managerId = GetManagerId();

            await using var connection =
                new MySqlConnection(ConnectionString);

            await connection.OpenAsync();

            if (!await DepartmentExists(connection, model.DepartmentId))
            {
                return BadRequest(new
                {
                    message = "Selected department does not exist or is inactive."
                });
            }

            await using var transaction =
                await connection.BeginTransactionAsync();

            try
            {
                const string sql = @"
                    UPDATE users
                    SET
                        full_name = @FullName,
                        email = @Email,
                        department_id = @DepartmentId,
                        is_active = COALESCE(@IsActive, is_active)
                    WHERE user_id = @EmployeeId
                      AND manager_id = @ManagerId
                      AND role = 'Employee'";

                int rows;

                await using (var command =
                    new MySqlCommand(sql, connection, transaction))
                {
                    command.Parameters.AddWithValue("@FullName", fullName);
                    command.Parameters.AddWithValue("@Email", email);

                    command.Parameters.AddWithValue(
                        "@DepartmentId",
                        (object?)model.DepartmentId ?? DBNull.Value);

                    command.Parameters.AddWithValue(
                        "@IsActive",
                        (object?)model.IsActive ?? DBNull.Value);

                    command.Parameters.AddWithValue("@EmployeeId", id);
                    command.Parameters.AddWithValue("@ManagerId", managerId);

                    rows = await command.ExecuteNonQueryAsync();
                }

                if (rows == 0 &&
                    !await EmployeeBelongsToManager(
                        connection, id, managerId, transaction))
                {
                    await transaction.RollbackAsync();

                    return NotFound(new
                    {
                        message = "Employee not found in your team."
                    });
                }

                await LogActivityAsync(
                    connection,
                    transaction,
                    managerId,
                    GetManagerName(),
                    GetManagerRole(),
                    "Employee Updated",
                    $"Manager updated employee details for '{fullName}' (Employee ID: {id}).");

                await transaction.CommitAsync();

                return Ok(new
                {
                    message = "Employee updated successfully."
                });
            }
            catch (MySqlException ex) when (ex.Number == 1062)
            {
                await transaction.RollbackAsync();

                return Conflict(new
                {
                    message = "This email address is already registered."
                });
            }
            catch
            {
                await transaction.RollbackAsync();
                throw;
            }
        }

        // =========================================================
        // 6. DEACTIVATE EMPLOYEE
        // DELETE: api/Manager/employees/5
        // =========================================================

        [HttpDelete("employees/{id:int}")]
        public async Task<IActionResult> DeleteEmployee(int id)
        {
            int managerId = GetManagerId();

            await using var connection =
                new MySqlConnection(ConnectionString);

            await connection.OpenAsync();

            await using var transaction =
                await connection.BeginTransactionAsync();

            try
            {
                const string sql = @"
                    UPDATE users
                    SET is_active = FALSE
                    WHERE user_id = @EmployeeId
                      AND manager_id = @ManagerId
                      AND role = 'Employee'
                      AND is_active = TRUE";

                int rows;

                await using (var command =
                    new MySqlCommand(sql, connection, transaction))
                {
                    command.Parameters.AddWithValue("@EmployeeId", id);
                    command.Parameters.AddWithValue("@ManagerId", managerId);

                    rows = await command.ExecuteNonQueryAsync();
                }

                if (rows == 0)
                {
                    await transaction.RollbackAsync();

                    return NotFound(new
                    {
                        message = "Active employee not found in your team."
                    });
                }

                await LogActivityAsync(
                    connection,
                    transaction,
                    managerId,
                    GetManagerName(),
                    GetManagerRole(),
                    "Employee Deactivated",
                    $"Manager deactivated employee account (Employee ID: {id}).");

                await transaction.CommitAsync();

                return Ok(new
                {
                    message = "Employee deactivated successfully."
                });
            }
            catch
            {
                await transaction.RollbackAsync();
                throw;
            }
        }

        // =========================================================
        // 7. ASSIGN EXISTING TASK
        // POST: api/Manager/assign-task
        // =========================================================

        [HttpPost("assign-task")]
        public async Task<IActionResult> AssignTask(
            [FromBody] ManagerAssignTaskModel model)
        {
            if (model == null ||
                model.EmployeeId <= 0 ||
                model.TaskId <= 0)
            {
                return BadRequest(new
                {
                    message = "Please select an employee and a task."
                });
            }

            if (!DateTime.TryParseExact(
                model.AssignedDate,
                "yyyy-MM-dd",
                CultureInfo.InvariantCulture,
                DateTimeStyles.None,
                out DateTime assignedDate))
            {
                return BadRequest(new
                {
                    message = "Invalid assigned date."
                });
            }

            DateTime? dueDate = null;

            if (!string.IsNullOrWhiteSpace(model.DueDate))
            {
                if (!DateTime.TryParseExact(
                    model.DueDate,
                    "yyyy-MM-dd",
                    CultureInfo.InvariantCulture,
                    DateTimeStyles.None,
                    out DateTime parsedDueDate))
                {
                    return BadRequest(new
                    {
                        message = "Invalid due date."
                    });
                }

                if (parsedDueDate.Date < assignedDate.Date)
                {
                    return BadRequest(new
                    {
                        message = "Due date cannot be before assigned date."
                    });
                }

                dueDate = parsedDueDate.Date;
            }

            int managerId = GetManagerId();

            await using var connection =
                new MySqlConnection(ConnectionString);

            await connection.OpenAsync();

            // Get employee name and verify manager ownership.

            const string employeeSql = @"
                SELECT full_name
                FROM users
                WHERE user_id = @EmployeeId
                  AND manager_id = @ManagerId
                  AND role = 'Employee'
                  AND is_active = TRUE
                LIMIT 1";

            string? employeeName;

            await using (var employeeCommand =
                new MySqlCommand(employeeSql, connection))
            {
                employeeCommand.Parameters.AddWithValue(
                    "@EmployeeId", model.EmployeeId);

                employeeCommand.Parameters.AddWithValue(
                    "@ManagerId", managerId);

                object? result =
                    await employeeCommand.ExecuteScalarAsync();

                employeeName = result == null || result == DBNull.Value
                    ? null
                    : Convert.ToString(result);
            }

            if (employeeName == null)
            {
                return BadRequest(new
                {
                    message = "Employee is inactive or does not belong to your team."
                });
            }

            // Get the existing task name.

            const string taskSql = @"
                SELECT task_name
                FROM tasks
                WHERE task_id = @TaskId
                LIMIT 1";

            string? taskName;

            await using (var taskCommand =
                new MySqlCommand(taskSql, connection))
            {
                taskCommand.Parameters.AddWithValue(
                    "@TaskId", model.TaskId);

                object? result =
                    await taskCommand.ExecuteScalarAsync();

                taskName = result == null || result == DBNull.Value
                    ? null
                    : Convert.ToString(result);
            }

            if (taskName == null)
            {
                return BadRequest(new
                {
                    message = "Selected task does not exist."
                });
            }

            await using var transaction =
                await connection.BeginTransactionAsync();

            try
            {
                const string assignmentSql = @"
                    INSERT INTO task_assignments
                    (
                        user_id,
                        task_id,
                        assigned_date,
                        due_date
                    )
                    VALUES
                    (
                        @EmployeeId,
                        @TaskId,
                        @AssignedDate,
                        @DueDate
                    )";

                long assignmentId;

                await using (var assignmentCommand =
                    new MySqlCommand(assignmentSql, connection, transaction))
                {
                    assignmentCommand.Parameters.AddWithValue(
                        "@EmployeeId", model.EmployeeId);

                    assignmentCommand.Parameters.AddWithValue(
                        "@TaskId", model.TaskId);

                    assignmentCommand.Parameters.AddWithValue(
                        "@AssignedDate", assignedDate.Date);

                    assignmentCommand.Parameters.AddWithValue(
                        "@DueDate",
                        dueDate.HasValue
                            ? (object)dueDate.Value
                            : DBNull.Value);

                    await assignmentCommand.ExecuteNonQueryAsync();

                    assignmentId = assignmentCommand.LastInsertedId;
                }

                // Notify employee.

                await InsertNotificationAsync(
                    connection,
                    transaction,
                    model.EmployeeId,
                    $"A new task '{taskName}' has been assigned to you.",
                    "TaskAssigned");

                // Notify manager.

                await InsertNotificationAsync(
                    connection,
                    transaction,
                    managerId,
                    $"Task '{taskName}' was assigned to {employeeName}.",
                    "TaskAssigned");

                // Record activity.

                await LogActivityAsync(
                    connection,
                    transaction,
                    managerId,
                    GetManagerName(),
                    GetManagerRole(),
                    "Task Assigned",
                    $"Assigned existing task '{taskName}' to employee '{employeeName}'.");

                await transaction.CommitAsync();

                return Ok(new
                {
                    message = "Existing task assigned successfully.",
                    assignmentId = assignmentId,
                    taskId = model.TaskId,
                    employeeId = model.EmployeeId
                });
            }
            catch
            {
                await transaction.RollbackAsync();
                throw;
            }
        }

        // =========================================================
        // 8. APPROVE TIMESHEET
        // POST: api/Manager/approve-timesheet/5
        // =========================================================

        [HttpPost("approve-timesheet/{logId:int}")]
        public async Task<IActionResult> ApproveTimesheet(int logId)
        {
            return await UpdateTimesheetStatus(logId, "Approved");
        }

        // =========================================================
        // 9. REJECT TIMESHEET
        // POST: api/Manager/reject-timesheet/5
        // =========================================================

        [HttpPost("reject-timesheet/{logId:int}")]
        public async Task<IActionResult> RejectTimesheet(int logId)
        {
            return await UpdateTimesheetStatus(logId, "Rejected");
        }

        private async Task<IActionResult> UpdateTimesheetStatus(
            int logId,
            string status)
        {
            int managerId = GetManagerId();

            await using var connection =
                new MySqlConnection(ConnectionString);

            await connection.OpenAsync();

            await using var transaction =
                await connection.BeginTransactionAsync();

            try
            {
                const string sql = @"
                    UPDATE time_logs tl
                    INNER JOIN users u
                        ON tl.user_id = u.user_id
                    SET
                        tl.status = @Status,
                        tl.approved_by = @ManagerId,
                        tl.approved_at = UTC_TIMESTAMP()
                    WHERE tl.log_id = @LogId
                      AND tl.status = 'Pending'
                      AND u.manager_id = @ManagerId
                      AND u.role = 'Employee'";

                int rows;

                await using (var command =
                    new MySqlCommand(sql, connection, transaction))
                {
                    command.Parameters.AddWithValue("@Status", status);
                    command.Parameters.AddWithValue("@ManagerId", managerId);
                    command.Parameters.AddWithValue("@LogId", logId);

                    rows = await command.ExecuteNonQueryAsync();
                }

                if (rows == 0)
                {
                    await transaction.RollbackAsync();

                    return NotFound(new
                    {
                        message = "Pending timesheet not found or not assigned to you."
                    });
                }

                await LogActivityAsync(
                    connection,
                    transaction,
                    managerId,
                    GetManagerName(),
                    GetManagerRole(),
                    "Timesheet " + status,
                    $"Manager {status.ToLower()} timesheet entry (Log ID: {logId}).");

                await transaction.CommitAsync();

                return Ok(new
                {
                    message = $"Timesheet {status.ToLower()} successfully.",
                    logId
                });
            }
            catch
            {
                await transaction.RollbackAsync();
                throw;
            }
        }

        // =========================================================
        // HELPER METHODS
        // =========================================================

        private static bool IsValidEmail(string email)
        {
            try
            {
                _ = new MailAddress(email);
                return true;
            }
            catch
            {
                return false;
            }
        }

        private static async Task<bool> DepartmentExists(
            MySqlConnection connection,
            int? departmentId)
        {
            if (!departmentId.HasValue)
                return true;

            const string sql = @"
                SELECT COUNT(*)
                FROM departments
                WHERE department_id = @DepartmentId
                  AND is_active = TRUE";

            await using var command =
                new MySqlCommand(sql, connection);

            command.Parameters.AddWithValue(
                "@DepartmentId", departmentId.Value);

            return Convert.ToInt32(
                await command.ExecuteScalarAsync()) > 0;
        }

        private static async Task<bool> EmployeeBelongsToManager(
            MySqlConnection connection,
            int employeeId,
            int managerId,
            MySqlTransaction? transaction = null)
        {
            const string sql = @"
                SELECT COUNT(*)
                FROM users
                WHERE user_id = @EmployeeId
                  AND manager_id = @ManagerId
                  AND role = 'Employee'";

            await using var command =
                new MySqlCommand(sql, connection);

            if (transaction != null)
                command.Transaction = transaction;

            command.Parameters.AddWithValue("@EmployeeId", employeeId);
            command.Parameters.AddWithValue("@ManagerId", managerId);

            return Convert.ToInt32(
                await command.ExecuteScalarAsync()) > 0;
        }
    }

    // =============================================================
    // REQUEST MODELS
    // =============================================================

    public class ManagerAddEmployeeModel
    {
        public string FullName { get; set; } = "";
        public string Email { get; set; } = "";
        public string Password { get; set; } = "";
        public int? DepartmentId { get; set; }
    }

    public class ManagerUpdateEmployeeModel
    {
        public string FullName { get; set; } = "";
        public string Email { get; set; } = "";
        public int? DepartmentId { get; set; }
        public bool? IsActive { get; set; }
    }

    public class ManagerAssignTaskModel
    {
        public int EmployeeId { get; set; }
        public int TaskId { get; set; }
        public string AssignedDate { get; set; } = "";
        public string? DueDate { get; set; }
    }
}