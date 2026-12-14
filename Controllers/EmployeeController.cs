
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using MySqlConnector;
using System.Security.Claims;

namespace TimeManagementSystem.Controllers
{
    [ApiController]
    [Route("api/Employee")]
    [Authorize(Roles = "Employee")]
    public class EmployeeController : ControllerBase
    {
        private readonly IConfiguration _configuration;
        private readonly ILogger<EmployeeController> _logger;

        public EmployeeController(
            IConfiguration configuration,
            ILogger<EmployeeController> logger)
        {
            _configuration = configuration;
            _logger = logger;
        }

        private MySqlConnection GetConnection()
        {
            string? connectionString =
                _configuration.GetConnectionString("DefaultConnection");

            if (string.IsNullOrWhiteSpace(connectionString))
                throw new InvalidOperationException(
                    "DefaultConnection is missing from appsettings.json.");

            return new MySqlConnection(connectionString);
        }

        private bool TryGetEmployeeId(out int userId)
        {
            userId = 0;

            string? id =
                User.FindFirstValue(ClaimTypes.NameIdentifier)
                ?? User.FindFirstValue("sub");

            return int.TryParse(id, out userId);
        }

        private IActionResult DatabaseError(
            string operation,
            Exception ex)
        {
            _logger.LogError(
                ex,
                "Employee {Operation} failed.",
                operation);

            return StatusCode(500, new
            {
                message = $"Unable to {operation}.",
                error = ex.Message
            });
        }

        // ============================================
        // 1. EMPLOYEE PROFILE
        // ============================================

        [HttpGet("my-profile")]
        public IActionResult GetMyProfile()
        {
            if (!TryGetEmployeeId(out int userId))
                return Unauthorized();

            return Ok(new
            {
                userId,
                message = "Employee profile"
            });
        }

        // ============================================
        // 2. GET ASSIGNED TASKS
        // ============================================

        [HttpGet("my-assigned-tasks")]
        public async Task<IActionResult> GetMyAssignedTasks()
        {
            if (!TryGetEmployeeId(out int userId))
                return Unauthorized();

            var tasks = new List<object>();

            try
            {
                await using var connection = GetConnection();
                await connection.OpenAsync();

                const string sql = @"
                    SELECT
                        a.assignment_id,
                        t.task_id,
                        t.task_name,
                        a.assigned_date,
                        a.due_date,
                        a.task_status
                    FROM task_assignments a
                    INNER JOIN tasks t
                        ON a.task_id = t.task_id
                    WHERE a.user_id = @UserId
                    ORDER BY a.assigned_date DESC,
                             a.assignment_id DESC;";

                await using var command =
                    new MySqlCommand(sql, connection);

                command.Parameters.AddWithValue("@UserId", userId);

                await using var reader =
                    await command.ExecuteReaderAsync();

                while (await reader.ReadAsync())
                {
                    tasks.Add(new
                    {
                        assignmentId = Convert.ToInt32(
                            reader["assignment_id"]),

                        taskId = Convert.ToInt32(
                            reader["task_id"]),

                        taskName = reader["task_name"].ToString(),

                        assignedDate =
                            reader["assigned_date"] == DBNull.Value
                            ? null
                            : Convert.ToDateTime(
                                reader["assigned_date"])
                                .ToString("yyyy-MM-dd"),

                        dueDate =
                            reader["due_date"] == DBNull.Value
                            ? null
                            : Convert.ToDateTime(
                                reader["due_date"])
                                .ToString("yyyy-MM-dd"),

                        taskStatus =
                            reader["task_status"].ToString()
                    });
                }

                return Ok(new
                {
                    message = "Assigned tasks retrieved successfully.",
                    tasks
                });
            }
            catch (Exception ex)
            {
                return DatabaseError("retrieve assigned tasks", ex);
            }
        }

        // ============================================
        // 3. GET SAVED TIME LOGS
        // ============================================

        [HttpGet("time-logs")]
        public async Task<IActionResult> GetMyTimeLogs()
        {
            if (!TryGetEmployeeId(out int userId))
                return Unauthorized();

            var logs = new List<object>();

            try
            {
                await using var connection = GetConnection();
                await connection.OpenAsync();

                const string sql = @"
                    SELECT
                        tl.log_id,
                        tl.task_id,
                        COALESCE(
                            t.task_name,
                            'Task no longer available'
                        ) AS task_name,
                        DATE_FORMAT(
                            tl.log_date,
                            '%Y-%m-%d'
                        ) AS log_date,
                        tl.hours_worked,
                        tl.notes,
                        COALESCE(tl.status, 'Saved') AS status
                    FROM time_logs tl
                    LEFT JOIN tasks t
                        ON tl.task_id = t.task_id
                    WHERE tl.user_id = @UserId
                    ORDER BY tl.log_date DESC,
                             tl.log_id DESC;";

                await using var command =
                    new MySqlCommand(sql, connection);

                command.Parameters.AddWithValue("@UserId", userId);

                await using var reader =
                    await command.ExecuteReaderAsync();

                while (await reader.ReadAsync())
                {
                    logs.Add(new
                    {
                        logId = Convert.ToInt32(reader["log_id"]),
                        taskId = Convert.ToInt32(reader["task_id"]),
                        taskName = reader["task_name"].ToString(),
                        logDate = reader["log_date"].ToString(),
                        hoursWorked = Convert.ToDecimal(
                            reader["hours_worked"]),
                        notes = reader["notes"] == DBNull.Value
                            ? ""
                            : reader["notes"].ToString(),
                        status = reader["status"].ToString()
                    });
                }

                return Ok(new
                {
                    message = "Time logs retrieved successfully.",
                    count = logs.Count,
                    logs
                });
            }
            catch (Exception ex)
            {
                return DatabaseError("retrieve saved time logs", ex);
            }
        }

        // ============================================
        // 4. SAVE NEW TIME LOG
        // ============================================

        [HttpPost("time-logs")]
        public async Task<IActionResult> SaveTimeLog(
            [FromBody] TimeLogRequest request)
        {
            if (!TryGetEmployeeId(out int userId))
                return Unauthorized();

            if (request == null ||
                request.TaskId <= 0 ||
                request.HoursWorked <= 0 ||
                request.HoursWorked > 24 ||
                request.LogDate == default)
            {
                return BadRequest(new
                {
                    message = "Select a task, date and valid working hours between 0 and 24."
                });
            }

            if (request.LogDate.Date > DateTime.Today)
            {
                return BadRequest(new
                {
                    message = "Future work dates are not allowed."
                });
            }

            try
            {
                await using var connection = GetConnection();
                await connection.OpenAsync();

                const string verifySql = @"
                    SELECT COUNT(*)
                    FROM task_assignments
                    WHERE user_id = @UserId
                      AND task_id = @TaskId;";

                await using var verifyCommand =
                    new MySqlCommand(verifySql, connection);

                verifyCommand.Parameters.AddWithValue("@UserId", userId);
                verifyCommand.Parameters.AddWithValue(
                    "@TaskId", request.TaskId);

                int assigned = Convert.ToInt32(
                    await verifyCommand.ExecuteScalarAsync());

                if (assigned == 0)
                {
                    return BadRequest(new
                    {
                        message = "This task is not assigned to you."
                    });
                }

                const string insertSql = @"
                    INSERT INTO time_logs
                    (
                        user_id,
                        task_id,
                        log_date,
                        hours_worked,
                        notes,
                        status
                    )
                    VALUES
                    (
                        @UserId,
                        @TaskId,
                        @LogDate,
                        @Hours,
                        @Notes,
                        'Saved'
                    );";

                await using var insertCommand =
                    new MySqlCommand(insertSql, connection);

                insertCommand.Parameters.AddWithValue("@UserId", userId);
                insertCommand.Parameters.AddWithValue(
                    "@TaskId", request.TaskId);
                insertCommand.Parameters.AddWithValue(
                    "@LogDate", request.LogDate.Date);
                insertCommand.Parameters.AddWithValue(
                    "@Hours", request.HoursWorked);

                object notesValue =
                    string.IsNullOrWhiteSpace(request.Notes)
                    ? DBNull.Value
                    : request.Notes.Trim();

                insertCommand.Parameters.AddWithValue(
                    "@Notes", notesValue);

                await insertCommand.ExecuteNonQueryAsync();

                return Ok(new
                {
                    message = "Working hours saved successfully.",
                    status = "Saved"
                });
            }
            catch (Exception ex)
            {
                return DatabaseError("save working hours", ex);
            }
        }

        // ============================================
        // 5. UPDATE EXISTING TIME LOG
        // ============================================

        [HttpPut("time-logs/{logId:int}")]
        public async Task<IActionResult> UpdateTimeLog(
            int logId,
            [FromBody] TimeLogRequest request)
        {
            if (!TryGetEmployeeId(out int userId))
                return Unauthorized();

            if (logId <= 0 ||
                request == null ||
                request.TaskId <= 0 ||
                request.HoursWorked <= 0 ||
                request.HoursWorked > 24 ||
                request.LogDate == default)
            {
                return BadRequest(new
                {
                    message = "Please enter valid time-log details."
                });
            }

            if (request.LogDate.Date > DateTime.Today)
            {
                return BadRequest(new
                {
                    message = "Future work dates are not allowed."
                });
            }

            try
            {
                await using var connection = GetConnection();
                await connection.OpenAsync();

                // Verify the employee owns this time log.
                const string checkLogSql = @"
                    SELECT COUNT(*)
                    FROM time_logs
                    WHERE log_id = @LogId
                      AND user_id = @UserId;";

                await using var checkLogCommand =
                    new MySqlCommand(checkLogSql, connection);

                checkLogCommand.Parameters.AddWithValue("@LogId", logId);
                checkLogCommand.Parameters.AddWithValue("@UserId", userId);

                int logExists = Convert.ToInt32(
                    await checkLogCommand.ExecuteScalarAsync());

                if (logExists == 0)
                {
                    return NotFound(new
                    {
                        message = "Time log not found."
                    });
                }

                // Verify that the selected task is assigned to the employee.
                const string checkTaskSql = @"
                    SELECT COUNT(*)
                    FROM task_assignments
                    WHERE user_id = @UserId
                      AND task_id = @TaskId;";

                await using var checkTaskCommand =
                    new MySqlCommand(checkTaskSql, connection);

                checkTaskCommand.Parameters.AddWithValue("@UserId", userId);
                checkTaskCommand.Parameters.AddWithValue(
                    "@TaskId", request.TaskId);

                int taskAssigned = Convert.ToInt32(
                    await checkTaskCommand.ExecuteScalarAsync());

                if (taskAssigned == 0)
                {
                    return BadRequest(new
                    {
                        message = "You can only select tasks assigned to you."
                    });
                }

                // Update the existing time log.
                const string updateSql = @"
                    UPDATE time_logs
                    SET
                        task_id = @TaskId,
                        log_date = @LogDate,
                        hours_worked = @Hours,
                        notes = @Notes
                    WHERE log_id = @LogId
                      AND user_id = @UserId;";

                await using var updateCommand =
                    new MySqlCommand(updateSql, connection);

                updateCommand.Parameters.AddWithValue(
                    "@TaskId", request.TaskId);

                updateCommand.Parameters.AddWithValue(
                    "@LogDate", request.LogDate.Date);

                updateCommand.Parameters.AddWithValue(
                    "@Hours", request.HoursWorked);

                object notesValue =
                    string.IsNullOrWhiteSpace(request.Notes)
                    ? DBNull.Value
                    : request.Notes.Trim();

                updateCommand.Parameters.AddWithValue(
                    "@Notes", notesValue);

                updateCommand.Parameters.AddWithValue("@LogId", logId);
                updateCommand.Parameters.AddWithValue("@UserId", userId);

                int affectedRows = await updateCommand.ExecuteNonQueryAsync();

                if (affectedRows == 0)
                {
                    return NotFound(new
                    {
                        message = "No changes were saved. The time log may not exist or the values are unchanged."
                    });
                }

                return Ok(new
                {
                    message = "Time log updated successfully."
                });
            }
            catch (Exception ex)
            {
                return DatabaseError("update time log", ex);
            }
        }

        // ============================================
        // 6. DELETE TIME LOG
        // ============================================

        [HttpDelete("time-logs/{logId:int}")]
        public async Task<IActionResult> DeleteTimeLog(int logId)
        {
            if (!TryGetEmployeeId(out int userId))
                return Unauthorized();

            if (logId <= 0)
            {
                return BadRequest(new
                {
                    message = "Invalid time-log ID."
                });
            }

            try
            {
                await using var connection = GetConnection();
                await connection.OpenAsync();

                const string sql = @"
                    DELETE FROM time_logs
                    WHERE log_id = @LogId
                      AND user_id = @UserId;";

                await using var command =
                    new MySqlCommand(sql, connection);

                command.Parameters.AddWithValue("@LogId", logId);
                command.Parameters.AddWithValue("@UserId", userId);

                int affected = await command.ExecuteNonQueryAsync();

                if (affected == 0)
                {
                    return NotFound(new
                    {
                        message = "Time log not found or does not belong to you."
                    });
                }

                return Ok(new
                {
                    message = "Time log deleted successfully."
                });
            }
            catch (Exception ex)
            {
                return DatabaseError("delete time log", ex);
            }
        }
    }

    // ============================================
    // TIME LOG REQUEST MODEL
    // ============================================

    public class TimeLogRequest
    {
        public int TaskId { get; set; }

        public DateTime LogDate { get; set; }

        public decimal HoursWorked { get; set; }

        public string? Notes { get; set; }
    }
}
