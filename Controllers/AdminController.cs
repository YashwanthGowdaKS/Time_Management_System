
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using MySqlConnector;
using System.Security.Claims;
using System.Net;
using System.Globalization;
using TimeManagementSystem.Services;

namespace TimeManagementSystem.Controllers
{
    [ApiController]
    [Route("api/[controller]")]
    [Authorize(Roles = "Admin")]
    public class AdminController : ControllerBase
    {
        private readonly IConfiguration _configuration;
        private readonly EmailService _emailService;

        public AdminController(
            IConfiguration configuration,
            EmailService emailService)
        {
            _configuration = configuration;
            _emailService = emailService;
        }

        private MySqlConnection GetConnection()
        {
            return new MySqlConnection(
                _configuration.GetConnectionString("DefaultConnection"));
        }

        private int? GetCurrentUserId()
        {
            var userId = User.FindFirst(ClaimTypes.NameIdentifier)?.Value;

            if (int.TryParse(userId, out int id))
                return id;

            userId = User.FindFirst("user_id")?.Value;

            if (int.TryParse(userId, out id))
                return id;

            return null;
        }

        private async Task LogActivity(
            MySqlConnection connection,
            string activityType,
            string description)
        {
            const string sql = @"
                INSERT INTO activity_logs
                (user_id, user_name, user_role, activity_type,
                 description, created_at)
                VALUES
                (@UserId, @UserName, 'Admin', @ActivityType,
                 @Description, NOW())";

            await using var command = new MySqlCommand(sql, connection);

            var currentUserId = GetCurrentUserId();

            command.Parameters.AddWithValue(
                "@UserId",
                currentUserId.HasValue
                    ? (object)currentUserId.Value
                    : DBNull.Value);

            command.Parameters.AddWithValue(
                "@UserName",
                User.Identity?.Name ?? "Admin");

            command.Parameters.AddWithValue("@ActivityType", activityType);
            command.Parameters.AddWithValue("@Description", description);

            await command.ExecuteNonQueryAsync();
        }

        // ==========================================
        // SAVE EMAIL HISTORY
        // ==========================================

        private async Task SaveEmailHistoryAsync(
            MySqlConnection connection,
            int? recipientUserId,
            string recipientName,
            string recipientEmail,
            string subject,
            string message,
            string emailType,
            string emailStatus,
            string? errorMessage = null)
        {
            const string sql = @"
                INSERT INTO email_history
                (
                    recipient_user_id,
                    recipient_name,
                    recipient_email,
                    email_subject,
                    email_message,
                    email_type,
                    email_status,
                    error_message,
                    sent_at
                )
                VALUES
                (
                    @UserId,
                    @Name,
                    @Email,
                    @Subject,
                    @Message,
                    @EmailType,
                    @EmailStatus,
                    @ErrorMessage,
                    NOW()
                )";

            await using var command = new MySqlCommand(sql, connection);

            command.Parameters.AddWithValue(
                "@UserId",
                recipientUserId.HasValue
                    ? (object)recipientUserId.Value
                    : DBNull.Value);

            command.Parameters.AddWithValue("@Name", recipientName);
            command.Parameters.AddWithValue("@Email", recipientEmail);
            command.Parameters.AddWithValue("@Subject", subject);
            command.Parameters.AddWithValue("@Message", message);
            command.Parameters.AddWithValue("@EmailType", emailType);
            command.Parameters.AddWithValue("@EmailStatus", emailStatus);

            command.Parameters.AddWithValue(
                "@ErrorMessage",
                string.IsNullOrWhiteSpace(errorMessage)
                    ? DBNull.Value
                    : errorMessage);

            await command.ExecuteNonQueryAsync();
        }

        // ==========================================
        // GET LOGGED-IN ADMIN ACCOUNT DETAILS
        // ==========================================

        [HttpGet("my-account")]
        public async Task<IActionResult> GetMyAccount()
        {
            int? adminId = GetCurrentUserId();

            if (!adminId.HasValue)
            {
                return Unauthorized(new
                {
                    message = "Unable to identify the logged-in Admin."
                });
            }

            await using var connection = GetConnection();
            await connection.OpenAsync();

            const string sql = @"
                SELECT
                    u.user_id,
                    u.full_name,
                    u.email,
                    u.role,
                    u.is_active,
                    u.created_at,
                    u.department_id,
                    d.department_name
                FROM Users u
                LEFT JOIN Departments d
                    ON u.department_id = d.department_id
                WHERE u.user_id = @AdminId
                  AND u.role = 'Admin'
                LIMIT 1";

            await using var command = new MySqlCommand(sql, connection);
            command.Parameters.AddWithValue("@AdminId", adminId.Value);

            await using var reader = await command.ExecuteReaderAsync();

            if (!await reader.ReadAsync())
            {
                return NotFound(new
                {
                    message = "Admin account not found."
                });
            }

            int departmentOrdinal = reader.GetOrdinal("department_name");
            int departmentIdOrdinal = reader.GetOrdinal("department_id");

            var admin = new
            {
                userId = reader.GetInt32("user_id"),
                fullName = reader.GetString("full_name"),
                email = reader.GetString("email"),
                role = reader.GetString("role"),
                isActive = reader.GetBoolean("is_active"),

                departmentId = reader.IsDBNull(departmentIdOrdinal)
                    ? (int?)null
                    : reader.GetInt32("department_id"),

                departmentName = reader.IsDBNull(departmentOrdinal)
                    ? null
                    : reader.GetString("department_name"),

                createdAt = reader.IsDBNull(
                    reader.GetOrdinal("created_at"))
                    ? (DateTime?)null
                    : reader.GetDateTime("created_at")
            };

            return Ok(admin);
        }

        // ==========================================
        // GET ALL EMPLOYEES
        // ==========================================

        [HttpGet("employees")]
        public async Task<IActionResult> GetEmployees()
        {
            await using var connection = GetConnection();
            await connection.OpenAsync();

            const string sql = @"
                SELECT user_id, full_name, email,
                       department_id, manager_id, is_active
                FROM Users
                WHERE role = 'Employee'
                ORDER BY user_id";

            await using var command = new MySqlCommand(sql, connection);
            await using var reader = await command.ExecuteReaderAsync();

            var employees = new List<object>();

            while (await reader.ReadAsync())
            {
                employees.Add(new
                {
                    userId = reader.GetInt32("user_id"),
                    fullName = reader.GetString("full_name"),
                    email = reader.GetString("email"),

                    departmentId = reader.IsDBNull(
                        reader.GetOrdinal("department_id"))
                        ? (int?)null
                        : reader.GetInt32("department_id"),

                    managerId = reader.IsDBNull(
                        reader.GetOrdinal("manager_id"))
                        ? (int?)null
                        : reader.GetInt32("manager_id"),

                    isActive = reader.GetBoolean("is_active")
                });
            }

            return Ok(employees);
        }

        // ==========================================
        // ADD EMPLOYEE
        // ==========================================

        [HttpPost("employees")]
        public async Task<IActionResult> AddEmployee(
            [FromBody] EmployeeRequest model)
        {
            if (string.IsNullOrWhiteSpace(model.FullName) ||
                string.IsNullOrWhiteSpace(model.Email) ||
                string.IsNullOrWhiteSpace(model.Password))
            {
                return BadRequest(new
                {
                    message = "Name, email and password are required."
                });
            }

            string passwordHash =
                BCrypt.Net.BCrypt.HashPassword(model.Password);

            await using var connection = GetConnection();
            await connection.OpenAsync();

            const string sql = @"
                INSERT INTO Users
                    (full_name, email, password_hash, role,
                     department_id, manager_id, is_active)
                VALUES
                    (@Name, @Email, @Password, 'Employee',
                     @DepartmentId, @ManagerId, TRUE)";

            await using var command = new MySqlCommand(sql, connection);

            command.Parameters.AddWithValue("@Name", model.FullName.Trim());
            command.Parameters.AddWithValue("@Email", model.Email.Trim());
            command.Parameters.AddWithValue("@Password", passwordHash);

            command.Parameters.AddWithValue(
                "@DepartmentId",
                model.DepartmentId.HasValue
                    ? (object)model.DepartmentId.Value
                    : DBNull.Value);

            command.Parameters.AddWithValue(
                "@ManagerId",
                model.ManagerId.HasValue
                    ? (object)model.ManagerId.Value
                    : DBNull.Value);

            try
            {
                await command.ExecuteNonQueryAsync();

                await LogActivity(
                    connection,
                    "Employee Created",
                    $"Admin created employee: {model.FullName.Trim()} ({model.Email.Trim()})");

                return Ok(new
                {
                    message = "Employee added successfully."
                });
            }
            catch (MySqlException ex) when (ex.Number == 1062)
            {
                return Conflict(new
                {
                    message = "This email already exists."
                });
            }
        }

        // ==========================================
        // UPDATE EMPLOYEE
        // ==========================================

        [HttpPut("employees/{id}")]
        public async Task<IActionResult> UpdateEmployee(
            int id,
            [FromBody] EmployeeUpdateRequest model)
        {
            if (string.IsNullOrWhiteSpace(model.FullName) ||
                string.IsNullOrWhiteSpace(model.Email))
            {
                return BadRequest(new
                {
                    message = "Name and email are required."
                });
            }

            await using var connection = GetConnection();
            await connection.OpenAsync();

            const string sql = @"
                UPDATE Users
                SET full_name = @Name,
                    email = @Email,
                    department_id = @DepartmentId,
                    manager_id = @ManagerId
                WHERE user_id = @Id
                  AND role = 'Employee'";

            await using var command = new MySqlCommand(sql, connection);

            command.Parameters.AddWithValue("@Name", model.FullName.Trim());
            command.Parameters.AddWithValue("@Email", model.Email.Trim());

            command.Parameters.AddWithValue(
                "@DepartmentId",
                model.DepartmentId.HasValue
                    ? (object)model.DepartmentId.Value
                    : DBNull.Value);

            command.Parameters.AddWithValue(
                "@ManagerId",
                model.ManagerId.HasValue
                    ? (object)model.ManagerId.Value
                    : DBNull.Value);

            command.Parameters.AddWithValue("@Id", id);

            try
            {
                int rows = await command.ExecuteNonQueryAsync();

                if (rows == 0)
                {
                    return NotFound(new
                    {
                        message = "Employee not found."
                    });
                }

                await LogActivity(
                    connection,
                    "Employee Updated",
                    $"Admin updated employee: {model.FullName.Trim()} (Employee ID: {id})");

                return Ok(new
                {
                    message = "Employee updated successfully."
                });
            }
            catch (MySqlException ex) when (ex.Number == 1062)
            {
                return Conflict(new
                {
                    message = "This email already exists."
                });
            }
        }

        // ==========================================
        // DEACTIVATE EMPLOYEE
        // ==========================================

        [HttpDelete("employees/{id}")]
        public async Task<IActionResult> DeleteEmployee(int id)
        {
            await using var connection = GetConnection();
            await connection.OpenAsync();

            const string getNameSql = @"
                SELECT full_name
                FROM Users
                WHERE user_id = @Id
                  AND role = 'Employee'";

            string? employeeName;

            await using (var getNameCommand =
                new MySqlCommand(getNameSql, connection))
            {
                getNameCommand.Parameters.AddWithValue("@Id", id);

                var result = await getNameCommand.ExecuteScalarAsync();
                employeeName = result?.ToString();
            }

            if (employeeName == null)
            {
                return NotFound(new
                {
                    message = "Employee not found."
                });
            }

            const string sql = @"
                UPDATE Users
                SET is_active = FALSE
                WHERE user_id = @Id
                  AND role = 'Employee'";

            await using var command = new MySqlCommand(sql, connection);
            command.Parameters.AddWithValue("@Id", id);

            int rows = await command.ExecuteNonQueryAsync();

            if (rows == 0)
            {
                return NotFound(new
                {
                    message = "Employee not found."
                });
            }

            await LogActivity(
                connection,
                "Employee Deactivated",
                $"Admin deactivated employee: {employeeName} (Employee ID: {id})");

            return Ok(new
            {
                message = "Employee deactivated successfully."
            });
        }

        // ==========================================
        // ORGANIZATION OVERVIEW
        // ==========================================

        [HttpGet("overview")]
        public async Task<IActionResult> GetOverview()
        {
            await using var connection = GetConnection();
            await connection.OpenAsync();

            const string sql = @"
                SELECT
                    (SELECT COUNT(*) FROM Users
                     WHERE role = 'Employee') AS totalEmployees,

                    (SELECT COUNT(*) FROM Users
                     WHERE role = 'Employee'
                       AND is_active = TRUE) AS activeEmployees,

                    (SELECT COUNT(*) FROM Users
                     WHERE role IN ('Manager1', 'Manager2')) AS totalManagers,

                    (SELECT COUNT(*) FROM Departments) AS totalDepartments,

                    (SELECT COUNT(*) FROM Tasks) AS totalTasks,

                    (SELECT COALESCE(SUM(hours_worked), 0)
                     FROM time_logs
                     WHERE log_date = CURDATE()) AS todayHours,

                    (SELECT COALESCE(SUM(hours_worked), 0)
                     FROM time_logs
                     WHERE YEAR(log_date) = YEAR(CURDATE())
                       AND MONTH(log_date) = MONTH(CURDATE())) AS monthlyHours";

            await using var command = new MySqlCommand(sql, connection);
            await using var reader = await command.ExecuteReaderAsync();

            if (await reader.ReadAsync())
            {
                return Ok(new
                {
                    totalEmployees = reader.GetInt32("totalEmployees"),
                    activeEmployees = reader.GetInt32("activeEmployees"),
                    totalManagers = reader.GetInt32("totalManagers"),
                    totalDepartments = reader.GetInt32("totalDepartments"),
                    totalTasks = reader.GetInt32("totalTasks"),
                    todayHours = reader.GetDecimal("todayHours"),
                    monthlyHours = reader.GetDecimal("monthlyHours")
                });
            }

            return StatusCode(500, new
            {
                message = "Unable to load organization overview."
            });
        }

        // ==========================================
        // GET EMAIL RECIPIENTS
        // ==========================================

        [HttpGet("email-recipients")]
        public async Task<IActionResult> GetEmailRecipients()
        {
            await using var connection = GetConnection();
            await connection.OpenAsync();

            const string sql = @"
                SELECT user_id, full_name, email, role
                FROM Users
                WHERE is_active = TRUE
                  AND role IN ('Employee', 'Manager1', 'Manager2')
                ORDER BY role, full_name";

            await using var command = new MySqlCommand(sql, connection);
            await using var reader = await command.ExecuteReaderAsync();

            var employees = new List<object>();
            var managers = new List<object>();

            while (await reader.ReadAsync())
            {
                var recipient = new
                {
                    userId = reader.GetInt32("user_id"),
                    fullName = reader.GetString("full_name"),
                    email = reader.GetString("email"),
                    role = reader.GetString("role")
                };

                string userRole = reader.GetString("role");

                if (userRole == "Employee")
                    employees.Add(recipient);
                else
                    managers.Add(recipient);
            }

            return Ok(new
            {
                employees,
                managers
            });
        }

        // ==========================================
        // SEND MANUAL EMAIL
        // ==========================================

        [HttpPost("send-bulk-email")]
        public async Task<IActionResult> SendBulkEmail(
            [FromBody] BulkEmailRequest model)
        {
            if (string.IsNullOrWhiteSpace(model.Subject) ||
                string.IsNullOrWhiteSpace(model.Message))
            {
                return BadRequest(new
                {
                    message = "Subject and message are required."
                });
            }

            string recipientType =
                !string.IsNullOrWhiteSpace(model.RecipientType)
                    ? model.RecipientType.Trim()
                    : model.Audience?.Trim() ?? "";

            int? recipientId =
                model.RecipientId ?? model.RecipientUserId;

            if (string.IsNullOrWhiteSpace(recipientType))
            {
                return BadRequest(new
                {
                    message = "Please select a recipient."
                });
            }

            string normalizedType = recipientType
                .Replace("_", "")
                .Replace("-", "")
                .Replace(" ", "")
                .ToLowerInvariant();

            recipientType = normalizedType switch
            {
                "allemployees" => "Employees",
                "employees" => "Employees",
                "allmanagers" => "Managers",
                "managers" => "Managers",
                "all" => "Everyone",
                "everyone" => "Everyone",
                "individualemployee" => "IndividualEmployee",
                "individualmanager" => "IndividualManager",
                _ => recipientType
            };

            var recipients =
                new List<(int UserId, string Name, string Email)>();

            await using var connection = GetConnection();
            await connection.OpenAsync();

            if (recipientType == "Employees" ||
                recipientType == "Managers" ||
                recipientType == "Everyone")
            {
                string roleCondition = recipientType switch
                {
                    "Employees" => "role = 'Employee'",
                    "Managers" => "role IN ('Manager1', 'Manager2')",
                    "Everyone" => "role IN ('Employee', 'Manager1', 'Manager2')",
                    _ => ""
                };

                string sql = $@"
                    SELECT user_id, full_name, email
                    FROM Users
                    WHERE is_active = TRUE
                      AND {roleCondition}
                    ORDER BY full_name";

                await using var command =
                    new MySqlCommand(sql, connection);

                await using var reader =
                    await command.ExecuteReaderAsync();

                while (await reader.ReadAsync())
                {
                    recipients.Add((
                        reader.GetInt32("user_id"),
                        reader.GetString("full_name"),
                        reader.GetString("email")
                    ));
                }
            }
            else if (recipientType == "IndividualEmployee" ||
                     recipientType == "IndividualManager")
            {
                if (!recipientId.HasValue)
                {
                    return BadRequest(new
                    {
                        message = "Please select an employee or manager."
                    });
                }

                string roleCondition =
                    recipientType == "IndividualEmployee"
                        ? "role = 'Employee'"
                        : "role IN ('Manager1', 'Manager2')";

                string sql = $@"
                    SELECT user_id, full_name, email
                    FROM Users
                    WHERE user_id = @UserId
                      AND is_active = TRUE
                      AND {roleCondition}
                    LIMIT 1";

                await using var command =
                    new MySqlCommand(sql, connection);

                command.Parameters.AddWithValue("@UserId", recipientId.Value);

                await using var reader =
                    await command.ExecuteReaderAsync();

                if (await reader.ReadAsync())
                {
                    recipients.Add((
                        reader.GetInt32("user_id"),
                        reader.GetString("full_name"),
                        reader.GetString("email")
                    ));
                }
            }
            else
            {
                return BadRequest(new
                {
                    message = "Invalid recipient selection: " + recipientType
                });
            }

            if (recipients.Count == 0)
            {
                return NotFound(new
                {
                    message = "No active recipients found."
                });
            }

            string safeMessage = WebUtility.HtmlEncode(model.Message)
                .Replace("\r\n", "<br>")
                .Replace("\n", "<br>");

            string emailBody = $@"
                <div style='font-family:Arial,sans-serif;
                            font-size:14px;
                            line-height:1.7;
                            color:#333;'>
                    <h2 style='color:#b28b4d;'>WorkTrack</h2>
                    <p>Hello,</p>
                    <p>{safeMessage}</p>
                    <br>
                    <p>Regards,<br>
                    <strong>WorkTrack Administration</strong></p>
                </div>";

            int sentCount = 0;
            var failedEmails = new List<string>();

            foreach (var recipient in recipients)
            {
                try
                {
                    await _emailService.SendEmailAsync(
                        recipient.Email,
                        model.Subject.Trim(),
                        emailBody);

                    sentCount++;

                    await SaveEmailHistoryAsync(
                        connection,
                        recipient.UserId,
                        recipient.Name,
                        recipient.Email,
                        model.Subject.Trim(),
                        model.Message,
                        "Manual",
                        "Sent");
                }
                catch (Exception ex)
                {
                    failedEmails.Add(recipient.Email);

                    try
                    {
                        await SaveEmailHistoryAsync(
                            connection,
                            recipient.UserId,
                            recipient.Name,
                            recipient.Email,
                            model.Subject.Trim(),
                            model.Message,
                            "Manual",
                            "Failed",
                            ex.Message);
                    }
                    catch (Exception historyException)
                    {
                        Console.WriteLine(
                            "Could not save failed email history: " +
                            historyException.Message);
                    }
                }
            }

            await LogActivity(
                connection,
                "Email Sent",
                $"Admin sent '{model.Subject.Trim()}' to {sentCount} recipient(s).");

            if (sentCount == 0)
            {
                return StatusCode(500, new
                {
                    message = "Email could not be sent. Check SMTP configuration and server logs.",
                    sentCount = 0,
                    failedCount = failedEmails.Count,
                    failedEmails
                });
            }

            return Ok(new
            {
                message = $"Email sent to {sentCount} recipient(s). Failed: {failedEmails.Count}.",
                sentCount,
                failedCount = failedEmails.Count,
                failedEmails
            });
        }

        // ==========================================
        // GET EMAIL HISTORY WITH FILTERS
        // ==========================================

        [HttpGet("email-history")]
        public async Task<IActionResult> GetEmailHistory(
            [FromQuery] DateTime? fromDate,
            [FromQuery] DateTime? toDate,
            [FromQuery] string? name,
            [FromQuery] string? emailType,
            [FromQuery] string? status)
        {
            await using var connection = GetConnection();
            await connection.OpenAsync();

            var conditions = new List<string>();
            await using var command = new MySqlCommand();
            command.Connection = connection;

            if (fromDate.HasValue)
            {
                conditions.Add("sent_at >= @FromDate");
                command.Parameters.AddWithValue(
                    "@FromDate", fromDate.Value.Date);
            }

            if (toDate.HasValue)
            {
                conditions.Add(
                    "sent_at < DATE_ADD(@ToDate, INTERVAL 1 DAY)");

                command.Parameters.AddWithValue(
                    "@ToDate", toDate.Value.Date);
            }

            if (!string.IsNullOrWhiteSpace(name))
            {
                conditions.Add(
                    "(recipient_name LIKE @Name OR recipient_email LIKE @Name)");

                command.Parameters.AddWithValue(
                    "@Name", "%" + name.Trim() + "%");
            }

            if (!string.IsNullOrWhiteSpace(emailType) &&
                emailType != "All")
            {
                if (emailType != "Manual" &&
                    emailType != "Automatic")
                {
                    return BadRequest(new
                    {
                        message = "Invalid email type filter."
                    });
                }

                conditions.Add("email_type = @EmailType");
                command.Parameters.AddWithValue("@EmailType", emailType);
            }

            if (!string.IsNullOrWhiteSpace(status) &&
                status != "All")
            {
                if (status != "Sent" && status != "Failed")
                {
                    return BadRequest(new
                    {
                        message = "Invalid email status filter."
                    });
                }

                conditions.Add("email_status = @Status");
                command.Parameters.AddWithValue("@Status", status);
            }

            string whereClause = conditions.Count > 0
                ? "WHERE " + string.Join(" AND ", conditions)
                : "";

            command.CommandText = $@"
                SELECT
                    email_history_id,
                    recipient_user_id,
                    recipient_name,
                    recipient_email,
                    email_subject,
                    email_message,
                    email_type,
                    email_status,
                    error_message,
                    sent_at
                FROM email_history
                {whereClause}
                ORDER BY sent_at DESC
                LIMIT 1000";

            await using var reader = await command.ExecuteReaderAsync();

            var history = new List<object>();

            while (await reader.ReadAsync())
            {
                history.Add(new
                {
                    emailHistoryId = reader.GetInt32("email_history_id"),

                    recipientUserId = reader.IsDBNull(
                        reader.GetOrdinal("recipient_user_id"))
                        ? (int?)null
                        : reader.GetInt32("recipient_user_id"),

                    recipientName = reader.GetString("recipient_name"),
                    recipientEmail = reader.GetString("recipient_email"),
                    subject = reader.GetString("email_subject"),

                    message = reader.IsDBNull(
                        reader.GetOrdinal("email_message"))
                        ? ""
                        : reader.GetString("email_message"),

                    emailType = reader.GetString("email_type"),
                    status = reader.GetString("email_status"),

                    errorMessage = reader.IsDBNull(
                        reader.GetOrdinal("error_message"))
                        ? null
                        : reader.GetString("error_message"),

                    sentAt = reader.GetDateTime("sent_at")
                });
            }

            return Ok(new
            {
                totalRecords = history.Count,
                history
            });
        }

        // ==========================================
        // GET DEADLINE EMAIL SETTINGS
        // ==========================================

        [HttpGet("deadline-email-settings")]
        public async Task<IActionResult> GetDeadlineEmailSettings()
        {
            await using var connection = GetConnection();
            await connection.OpenAsync();

            const string sql = @"
                SELECT enabled, reminder_value,
                       reminder_unit, reminder_time
                FROM deadline_email_settings
                WHERE id = 1";

            await using var command = new MySqlCommand(sql, connection);
            await using var reader = await command.ExecuteReaderAsync();

            if (await reader.ReadAsync())
            {
                return Ok(new
                {
                    enabled = reader.GetBoolean("enabled"),
                    reminderValue = reader.GetInt32("reminder_value"),
                    reminderUnit = reader.GetString("reminder_unit"),
                    reminderTime = reader.GetTimeSpan("reminder_time")
                        .ToString(@"hh\:mm")
                });
            }

            return Ok(new
            {
                enabled = false,
                reminderValue = 1,
                reminderUnit = "days",
                reminderTime = "10:00"
            });
        }

        // ==========================================
        // UPDATE DEADLINE EMAIL SETTINGS
        // ==========================================

        [HttpPut("deadline-email-settings")]
        public async Task<IActionResult> UpdateDeadlineEmailSettings(
            [FromBody] DeadlineEmailSettingsRequest model)
        {
            if (model.ReminderValue < 1)
            {
                return BadRequest(new
                {
                    message = "Reminder value must be at least 1."
                });
            }

            string unit = model.ReminderUnit.Trim().ToLowerInvariant();

            if (unit != "hours" &&
                unit != "days" &&
                unit != "weeks" &&
                unit != "months")
            {
                return BadRequest(new
                {
                    message = "Invalid reminder unit."
                });
            }

            if (!TimeSpan.TryParseExact(
                model.ReminderTime,
                @"hh\:mm",
                CultureInfo.InvariantCulture,
                out TimeSpan reminderTime))
            {
                return BadRequest(new
                {
                    message = "Invalid reminder time. Use HH:mm format."
                });
            }

            await using var connection = GetConnection();
            await connection.OpenAsync();

            const string sql = @"
                INSERT INTO deadline_email_settings
                (
                    id, enabled, reminder_value,
                    reminder_unit, reminder_time, updated_by
                )
                VALUES
                (
                    1, @Enabled, @ReminderValue,
                    @ReminderUnit, @ReminderTime, @UpdatedBy
                )
                ON DUPLICATE KEY UPDATE
                    enabled = @Enabled,
                    reminder_value = @ReminderValue,
                    reminder_unit = @ReminderUnit,
                    reminder_time = @ReminderTime,
                    updated_by = @UpdatedBy";

            await using var command = new MySqlCommand(sql, connection);

            command.Parameters.AddWithValue("@Enabled", model.Enabled);
            command.Parameters.AddWithValue("@ReminderValue", model.ReminderValue);
            command.Parameters.AddWithValue("@ReminderUnit", unit);
            command.Parameters.AddWithValue("@ReminderTime", reminderTime);

            var currentUserId = GetCurrentUserId();

            command.Parameters.AddWithValue(
                "@UpdatedBy",
                currentUserId.HasValue
                    ? (object)currentUserId.Value
                    : DBNull.Value);

            await command.ExecuteNonQueryAsync();

            await LogActivity(
                connection,
                "Deadline Email Settings Updated",
                $"Automatic deadline emails {(model.Enabled ? "enabled" : "disabled")}. " +
                $"Reminder: {model.ReminderValue} {unit}, at {model.ReminderTime}.");

            return Ok(new
            {
                message = "Deadline email settings saved successfully.",
                enabled = model.Enabled,
                reminderValue = model.ReminderValue,
                reminderUnit = unit,
                reminderTime = model.ReminderTime
            });
        }
    }

    // ==========================================
    // REQUEST MODELS
    // ==========================================

    public class EmployeeRequest
    {
        public string FullName { get; set; } = "";
        public string Email { get; set; } = "";
        public string Password { get; set; } = "";
        public int? DepartmentId { get; set; }
        public int? ManagerId { get; set; }
    }

    public class EmployeeUpdateRequest
    {
        public string FullName { get; set; } = "";
        public string Email { get; set; } = "";
        public int? DepartmentId { get; set; }
        public int? ManagerId { get; set; }
    }

    public class BulkEmailRequest
    {
        public string RecipientType { get; set; } = "";
        public string Audience { get; set; } = "";
        public int? RecipientId { get; set; }
        public int? RecipientUserId { get; set; }
        public string Subject { get; set; } = "";
        public string Message { get; set; } = "";
    }

    public class DeadlineEmailSettingsRequest
    {
        public bool Enabled { get; set; }
        public int ReminderValue { get; set; } = 1;
        public string ReminderUnit { get; set; } = "days";
        public string ReminderTime { get; set; } = "10:00";
    }
}