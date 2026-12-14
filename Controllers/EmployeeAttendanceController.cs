using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using MySqlConnector;
using System.Globalization;
using System.Security.Claims;

namespace TimeManagementSystem.Controllers
{
    [ApiController]
    [Route("api/[controller]")]
    [Authorize(Roles = "Employee")]
    public class EmployeeAttendanceController : ControllerBase
    {
        private readonly IConfiguration _configuration;

        public EmployeeAttendanceController(IConfiguration configuration)
        {
            _configuration = configuration;
        }

        private MySqlConnection GetConnection()
        {
            return new MySqlConnection(
                _configuration.GetConnectionString("DefaultConnection"));
        }

        private bool TryGetEmployeeId(out int userId)
        {
            return int.TryParse(
                User.FindFirstValue(ClaimTypes.NameIdentifier),
                out userId);
        }

        private static string CalculateStatus(decimal hours)
        {
            if (hours > 7)
                return "Present";

            if (hours >= 4)
                return "Half Day";

            return "Absent";
        }

        // GET: api/EmployeeAttendance/my-attendance
        [HttpGet("my-attendance")]
        public async Task<IActionResult> GetMyAttendance()
        {
            if (!TryGetEmployeeId(out int userId))
                return Unauthorized();

            try
            {
                await using var connection = GetConnection();
                await connection.OpenAsync();

                object? today = null;
                var history = new List<object>();

                const string sql = @"
                    SELECT
                        attendance_id,
                        attendance_date,
                        check_in,
                        check_out,
                        status,
                        total_hours,
                        is_manual,
                        correction_reason
                    FROM attendance
                    WHERE user_id = @UserId
                    ORDER BY attendance_date DESC
                    LIMIT 90";

                await using (var command = new MySqlCommand(sql, connection))
                {
                    command.Parameters.AddWithValue("@UserId", userId);

                    await using var reader = await command.ExecuteReaderAsync();

                    while (await reader.ReadAsync())
                    {
                        var record = new
                        {
                            attendanceId = Convert.ToInt32(reader["attendance_id"]),

                            attendanceDate = Convert.ToDateTime(reader["attendance_date"])
                                .ToString("yyyy-MM-dd"),

                            checkIn = reader["check_in"] == DBNull.Value
                                ? null
                                : reader["check_in"].ToString(),

                            checkOut = reader["check_out"] == DBNull.Value
                                ? null
                                : reader["check_out"].ToString(),

                            status = reader["status"] == DBNull.Value
                                ? "Pending"
                                : reader["status"].ToString(),

                            totalHours = reader["total_hours"] == DBNull.Value
                                ? (decimal?)null
                                : Convert.ToDecimal(reader["total_hours"]),

                            isManual = Convert.ToBoolean(reader["is_manual"]),

                            correctionReason = reader["correction_reason"] == DBNull.Value
                                ? null
                                : reader["correction_reason"].ToString()
                        };

                        history.Add(record);

                        if (record.attendanceDate == DateTime.Today.ToString("yyyy-MM-dd"))
                            today = record;
                    }
                }

                object? missedCheckoutRequest = null;

                const string requestSql = @"
                    SELECT
                        request_id,
                        attendance_id,
                        attendance_date,
                        reason,
                        request_status,
                        manager_remarks,
                        actual_check_out
                    FROM missed_checkout_requests
                    WHERE user_id = @UserId
                    ORDER BY requested_at DESC, request_id DESC
                    LIMIT 1";

                await using (var command = new MySqlCommand(requestSql, connection))
                {
                    command.Parameters.AddWithValue("@UserId", userId);

                    await using var reader = await command.ExecuteReaderAsync();

                    if (await reader.ReadAsync())
                    {
                        missedCheckoutRequest = new
                        {
                            requestId = Convert.ToInt32(reader["request_id"]),

                            attendanceId = Convert.ToInt32(reader["attendance_id"]),

                            attendanceDate = Convert.ToDateTime(reader["attendance_date"])
                                .ToString("yyyy-MM-dd"),

                            reason = reader["reason"].ToString(),

                            requestStatus = reader["request_status"].ToString(),

                            managerRemarks = reader["manager_remarks"] == DBNull.Value
                                ? null
                                : reader["manager_remarks"].ToString(),

                            actualCheckOut = reader["actual_check_out"] == DBNull.Value
                                ? null
                                : reader["actual_check_out"].ToString()
                        };
                    }
                }

                return Ok(new
                {
                    today,
                    history,
                    missedCheckoutRequest
                });
            }
            catch (Exception ex)
            {
                return StatusCode(500, new
                {
                    message = "Unable to load attendance.",
                    error = ex.Message
                });
            }
        }

        // POST: api/EmployeeAttendance/check-in
        [HttpPost("check-in")]
        public async Task<IActionResult> CheckIn()
        {
            if (!TryGetEmployeeId(out int userId))
                return Unauthorized();

            try
            {
                await using var connection = GetConnection();
                await connection.OpenAsync();

                await using var transaction =
                    await connection.BeginTransactionAsync();

                const string lockSql = @"
                    SELECT user_id
                    FROM users
                    WHERE user_id = @UserId
                    FOR UPDATE";

                await using (var lockCommand =
                    new MySqlCommand(lockSql, connection, transaction))
                {
                    lockCommand.Parameters.AddWithValue("@UserId", userId);

                    if (await lockCommand.ExecuteScalarAsync() == null)
                    {
                        await transaction.RollbackAsync();
                        return Unauthorized();
                    }
                }

                const string openSql = @"
                    SELECT a.attendance_date
                    FROM attendance a
                    WHERE a.user_id = @UserId
                      AND a.check_in IS NOT NULL
                      AND a.check_out IS NULL
                      AND COALESCE(
                          (
                              SELECT r.request_status
                              FROM missed_checkout_requests r
                              WHERE r.attendance_id = a.attendance_id
                              ORDER BY r.requested_at DESC, r.request_id DESC
                              LIMIT 1
                          ),
                          ''
                      ) <> 'Rejected'
                    ORDER BY a.attendance_date DESC
                    LIMIT 1";

                await using (var openCommand =
                    new MySqlCommand(openSql, connection, transaction))
                {
                    openCommand.Parameters.AddWithValue("@UserId", userId);

                    var openDate = await openCommand.ExecuteScalarAsync();

                    if (openDate != null && openDate != DBNull.Value)
                    {
                        await transaction.RollbackAsync();

                        return Conflict(new
                        {
                            message = "You have a previous attendance record without Check Out. Submit a missed Check Out request and wait for your manager's review.",
                            attendanceDate = Convert.ToDateTime(openDate)
                                .ToString("yyyy-MM-dd")
                        });
                    }
                }

                DateTime today = DateTime.Today;
                TimeSpan currentTime = DateTime.Now.TimeOfDay;

                const string duplicateSql = @"
                    SELECT COUNT(*)
                    FROM attendance
                    WHERE user_id = @UserId
                      AND attendance_date = @Date";

                await using (var duplicateCommand =
                    new MySqlCommand(duplicateSql, connection, transaction))
                {
                    duplicateCommand.Parameters.AddWithValue("@UserId", userId);
                    duplicateCommand.Parameters.AddWithValue("@Date", today);

                    int count = Convert.ToInt32(
                        await duplicateCommand.ExecuteScalarAsync());

                    if (count > 0)
                    {
                        await transaction.RollbackAsync();

                        return Conflict(new
                        {
                            message = "You have already checked in today."
                        });
                    }
                }

                const string insertSql = @"
                    INSERT INTO attendance
                        (user_id, attendance_date, check_in, check_out,
                         status, total_hours, is_manual)
                    VALUES
                        (@UserId, @Date, @CheckIn, NULL,
                         'Absent', NULL, 0)";

                await using (var insertCommand =
                    new MySqlCommand(insertSql, connection, transaction))
                {
                    insertCommand.Parameters.AddWithValue("@UserId", userId);
                    insertCommand.Parameters.AddWithValue("@Date", today);
                    insertCommand.Parameters.AddWithValue("@CheckIn", currentTime);

                    await insertCommand.ExecuteNonQueryAsync();
                }

                await transaction.CommitAsync();

                return Ok(new
                {
                    message = "Check In successful.",
                    attendanceDate = today.ToString("yyyy-MM-dd"),
                    checkIn = currentTime.ToString(@"hh\:mm\:ss")
                });
            }
            catch (Exception ex)
            {
                return StatusCode(500, new
                {
                    message = "Unable to check in.",
                    error = ex.Message
                });
            }
        }

        // POST: api/EmployeeAttendance/check-out
        // Saves work logs and checks out attendance in one transaction.
        [HttpPost("check-out")]
        public async Task<IActionResult> CheckOut(
            [FromBody] CheckOutWorkLogRequest request)
        {
            if (!TryGetEmployeeId(out int userId))
                return Unauthorized();

            if (request?.WorkLogs == null ||
                request.WorkLogs.Count == 0)
            {
                return BadRequest(new
                {
                    message = "Enter at least one work-log entry before checking out."
                });
            }

            if (request.WorkLogs.Count > 10)
            {
                return BadRequest(new
                {
                    message = "You can enter a maximum of 10 tasks."
                });
            }

            foreach (var item in request.WorkLogs)
            {
                if (string.IsNullOrWhiteSpace(item.TaskName))
                    return BadRequest(new { message = "Assigned Task is required for every row." });

                if (item.TaskName.Trim().Length > 150)
                    return BadRequest(new { message = "Task name cannot exceed 150 characters." });

                if (item.WorkDate.Date != DateTime.Today)
                    return BadRequest(new { message = "Work Date must be today's date." });

                if (item.HoursWorked <= 0 || item.HoursWorked > 24)
                    return BadRequest(new { message = "Hours Worked must be greater than 0 and no more than 24." });

                if (string.IsNullOrWhiteSpace(item.WorkDescription))
                    return BadRequest(new { message = "Work Description is required for every row." });

                if (item.WorkDescription.Trim().Length > 255)
                    return BadRequest(new { message = "Work Description cannot exceed 255 characters." });
            }

            try
            {
                await using var connection = GetConnection();
                await connection.OpenAsync();

                await using var transaction =
                    await connection.BeginTransactionAsync();

                DateTime today = DateTime.Today;
                TimeSpan checkOutTime = DateTime.Now.TimeOfDay;

                const string selectSql = @"
                    SELECT attendance_id, check_in, is_manual
                    FROM attendance
                    WHERE user_id = @UserId
                      AND attendance_date = @Date
                      AND check_in IS NOT NULL
                      AND check_out IS NULL
                    LIMIT 1
                    FOR UPDATE";

                int attendanceId;
                TimeSpan checkInTime;
                bool isManual;

                await using (var command =
                    new MySqlCommand(selectSql, connection, transaction))
                {
                    command.Parameters.AddWithValue("@UserId", userId);
                    command.Parameters.AddWithValue("@Date", today);

                    await using var reader = await command.ExecuteReaderAsync();

                    if (!await reader.ReadAsync())
                    {
                        await transaction.RollbackAsync();

                        return BadRequest(new
                        {
                            message = "No active Check In found for today."
                        });
                    }

                    attendanceId = Convert.ToInt32(reader["attendance_id"]);
                    checkInTime = TimeSpan.Parse(reader["check_in"].ToString()!);
                    isManual = Convert.ToBoolean(reader["is_manual"]);
                }

                if (isManual)
                {
                    await transaction.RollbackAsync();

                    return Conflict(new
                    {
                        message = "This attendance record was manually corrected by a manager and cannot be automatically changed."
                    });
                }

                if (checkOutTime <= checkInTime)
                {
                    await transaction.RollbackAsync();

                    return BadRequest(new
                    {
                        message = "Invalid Check Out time."
                    });
                }

                foreach (var item in request.WorkLogs)
                {
                    string taskName = item.TaskName.Trim();
                    string description = item.WorkDescription.Trim();

                    int taskId;

                    const string findTaskSql = @"
                        SELECT task_id
                        FROM tasks
                        WHERE LOWER(TRIM(task_name)) = LOWER(TRIM(@TaskName))
                        ORDER BY task_id
                        LIMIT 1";

                    await using (var findTaskCommand =
                        new MySqlCommand(findTaskSql, connection, transaction))
                    {
                        findTaskCommand.Parameters.AddWithValue("@TaskName", taskName);

                        var existingTask =
                            await findTaskCommand.ExecuteScalarAsync();

                        if (existingTask != null && existingTask != DBNull.Value)
                        {
                            taskId = Convert.ToInt32(existingTask);
                        }
                        else
                        {
                            const string insertTaskSql = @"
                                INSERT INTO tasks
                                    (task_name, task_description)
                                VALUES
                                    (@TaskName, @Description)";

                            await using var insertTaskCommand =
                                new MySqlCommand(insertTaskSql, connection, transaction);

                            insertTaskCommand.Parameters.AddWithValue("@TaskName", taskName);
                            insertTaskCommand.Parameters.AddWithValue("@Description", description);

                            await insertTaskCommand.ExecuteNonQueryAsync();

                            taskId = Convert.ToInt32(insertTaskCommand.LastInsertedId);
                        }
                    }

                    const string insertLogSql = @"
                        INSERT INTO time_logs
                            (user_id, task_id, log_date, hours_worked, notes, status)
                        VALUES
                            (@UserId, @TaskId, @LogDate, @HoursWorked, @Notes, 'Pending')";

                    await using (var insertLogCommand =
                        new MySqlCommand(insertLogSql, connection, transaction))
                    {
                        insertLogCommand.Parameters.AddWithValue("@UserId", userId);
                        insertLogCommand.Parameters.AddWithValue("@TaskId", taskId);
                        insertLogCommand.Parameters.AddWithValue("@LogDate", item.WorkDate.Date);
                        insertLogCommand.Parameters.AddWithValue("@HoursWorked", item.HoursWorked);
                        insertLogCommand.Parameters.AddWithValue("@Notes", description);

                        await insertLogCommand.ExecuteNonQueryAsync();
                    }
                }

                decimal totalHours = Math.Round(
                    (decimal)(checkOutTime - checkInTime).TotalHours, 2);

                string status = CalculateStatus(totalHours);

                const string updateSql = @"
                    UPDATE attendance
                    SET check_out = @CheckOut,
                        total_hours = @TotalHours,
                        status = @Status,
                        updated_at = NOW()
                    WHERE attendance_id = @AttendanceId
                      AND user_id = @UserId
                      AND check_out IS NULL
                      AND is_manual = 0";

                await using (var updateCommand =
                    new MySqlCommand(updateSql, connection, transaction))
                {
                    updateCommand.Parameters.AddWithValue("@CheckOut", checkOutTime);
                    updateCommand.Parameters.AddWithValue("@TotalHours", totalHours);
                    updateCommand.Parameters.AddWithValue("@Status", status);
                    updateCommand.Parameters.AddWithValue("@AttendanceId", attendanceId);
                    updateCommand.Parameters.AddWithValue("@UserId", userId);

                    int rows = await updateCommand.ExecuteNonQueryAsync();

                    if (rows == 0)
                    {
                        await transaction.RollbackAsync();

                        return Conflict(new
                        {
                            message = "Attendance could not be updated. Please refresh and try again."
                        });
                    }
                }

                await transaction.CommitAsync();

                return Ok(new
                {
                    message = "Work logs saved and Check Out successful.",
                    checkOut = checkOutTime.ToString(@"hh\:mm\:ss"),
                    totalHours,
                    status,
                    savedWorkLogs = request.WorkLogs.Count
                });
            }
            catch (Exception ex)
            {
                return StatusCode(500, new
                {
                    message = "Unable to save work logs and check out. No partial changes were committed.",
                    error = ex.Message
                });
            }
        }

        // POST: api/EmployeeAttendance/missed-checkout-request
        [HttpPost("missed-checkout-request")]
        public async Task<IActionResult> SubmitMissedCheckoutRequest(
            [FromBody] MissedCheckoutRequest request)
        {
            if (!TryGetEmployeeId(out int userId))
                return Unauthorized();

            if (request == null ||
                string.IsNullOrWhiteSpace(request.Reason))
            {
                return BadRequest(new
                {
                    message = "Please enter a reason for the missed Check Out."
                });
            }

            string reason = request.Reason.Trim();

            if (reason.Length > 500)
            {
                return BadRequest(new
                {
                    message = "Reason cannot exceed 500 characters."
                });
            }

            try
            {
                await using var connection = GetConnection();
                await connection.OpenAsync();

                const string findSql = @"
                    SELECT
                        a.attendance_id,
                        a.attendance_date,
                        u.manager_id
                    FROM attendance a
                    INNER JOIN users u ON u.user_id = a.user_id
                    WHERE a.user_id = @UserId
                      AND a.check_in IS NOT NULL
                      AND a.check_out IS NULL
                    ORDER BY a.attendance_date DESC
                    LIMIT 1";

                int attendanceId;
                int managerId;
                DateTime attendanceDate;

                await using (var command = new MySqlCommand(findSql, connection))
                {
                    command.Parameters.AddWithValue("@UserId", userId);

                    await using var reader = await command.ExecuteReaderAsync();

                    if (!await reader.ReadAsync())
                    {
                        return BadRequest(new
                        {
                            message = "No missed Check Out attendance record was found."
                        });
                    }

                    attendanceId = Convert.ToInt32(reader["attendance_id"]);
                    attendanceDate = Convert.ToDateTime(reader["attendance_date"]);

                    if (reader["manager_id"] == DBNull.Value)
                    {
                        return BadRequest(new
                        {
                            message = "No manager is assigned to your account. Contact the administrator."
                        });
                    }

                    managerId = Convert.ToInt32(reader["manager_id"]);
                }

                const string existingRequestSql = @"
                    SELECT request_status
                    FROM missed_checkout_requests
                    WHERE attendance_id = @AttendanceId
                    ORDER BY requested_at DESC, request_id DESC
                    LIMIT 1";

                await using (var existingCommand =
                    new MySqlCommand(existingRequestSql, connection))
                {
                    existingCommand.Parameters.AddWithValue(
                        "@AttendanceId", attendanceId);

                    var existingStatus =
                        await existingCommand.ExecuteScalarAsync();

                    if (existingStatus != null &&
                        existingStatus != DBNull.Value)
                    {
                        string status = existingStatus.ToString()!;

                        if (status == "Pending")
                        {
                            return Conflict(new
                            {
                                message = "Your missed Check Out request is already waiting for manager approval."
                            });
                        }

                        if (status == "Rejected")
                        {
                            return Conflict(new
                            {
                                message = "Your manager has already reviewed this missed Check Out request. You cannot submit another request for the same attendance."
                            });
                        }
                    }
                }

                const string insertSql = @"
                    INSERT INTO missed_checkout_requests
                        (attendance_id, user_id, manager_id,
                         attendance_date, reason, request_status)
                    VALUES
                        (@AttendanceId, @UserId, @ManagerId,
                         @AttendanceDate, @Reason, 'Pending')";

                await using (var insertCommand =
                    new MySqlCommand(insertSql, connection))
                {
                    insertCommand.Parameters.AddWithValue("@AttendanceId", attendanceId);
                    insertCommand.Parameters.AddWithValue("@UserId", userId);
                    insertCommand.Parameters.AddWithValue("@ManagerId", managerId);
                    insertCommand.Parameters.AddWithValue("@AttendanceDate", attendanceDate);
                    insertCommand.Parameters.AddWithValue("@Reason", reason);

                    await insertCommand.ExecuteNonQueryAsync();
                }

                return Ok(new
                {
                    message = "Missed Check Out request submitted successfully. Your manager must approve it before your next Check In."
                });
            }
            catch (Exception ex)
            {
                return StatusCode(500, new
                {
                    message = "Unable to submit missed Check Out request.",
                    error = ex.Message
                });
            }
        }

        // Employees cannot manually add or edit attendance.
        [HttpPost("add")]
        public IActionResult AddAttendance()
        {
            return StatusCode(403, new
            {
                message = "Employees cannot manually add or edit attendance. Use Check In and Check Out."
            });
        }

        // GET: api/EmployeeAttendance/holidays
        [HttpGet("holidays")]
        public async Task<IActionResult> GetHolidays()
        {
            if (!TryGetEmployeeId(out int userId))
                return Unauthorized();

            var holidays = new List<object>();

            try
            {
                await using var connection = GetConnection();
                await connection.OpenAsync();

                const string sql = @"
                    SELECT holiday_date, holiday_name, created_by
                    FROM company_holidays
                    ORDER BY holiday_date ASC";

                await using var command = new MySqlCommand(sql, connection);
                await using var reader = await command.ExecuteReaderAsync();

                while (await reader.ReadAsync())
                {
                    int? createdBy = reader["created_by"] == DBNull.Value
                        ? null
                        : Convert.ToInt32(reader["created_by"]);

                    holidays.Add(new
                    {
                        date = Convert.ToDateTime(reader["holiday_date"])
                            .ToString("yyyy-MM-dd"),

                        name = reader["holiday_name"].ToString(),

                        addedByMe = createdBy == userId
                    });
                }

                return Ok(new { holidays });
            }
            catch (Exception ex)
            {
                return StatusCode(500, new
                {
                    message = "Unable to load company holidays.",
                    error = ex.Message
                });
            }
        }

        // POST: api/EmployeeAttendance/holidays
        [HttpPost("holidays")]
        public async Task<IActionResult> AddHoliday(
            [FromBody] AddHolidayRequest request)
        {
            if (!TryGetEmployeeId(out int userId))
                return Unauthorized();

            if (request == null ||
                string.IsNullOrWhiteSpace(request.HolidayName))
            {
                return BadRequest(new
                {
                    message = "Enter the holiday name."
                });
            }

            if (request.HolidayName.Trim().Length > 150)
            {
                return BadRequest(new
                {
                    message = "Holiday name cannot exceed 150 characters."
                });
            }

            try
            {
                await using var connection = GetConnection();
                await connection.OpenAsync();

                const string sql = @"
                    INSERT INTO company_holidays
                        (holiday_date, holiday_name, created_by)
                    VALUES
                        (@Date, @Name, @UserId)";

                await using var command = new MySqlCommand(sql, connection);

                command.Parameters.AddWithValue("@Date", request.HolidayDate.Date);
                command.Parameters.AddWithValue("@Name", request.HolidayName.Trim());
                command.Parameters.AddWithValue("@UserId", userId);

                await command.ExecuteNonQueryAsync();

                return Ok(new
                {
                    message = "Company holiday added successfully."
                });
            }
            catch (MySqlException ex) when (ex.Number == 1062)
            {
                return Conflict(new
                {
                    message = "A holiday is already registered for this date."
                });
            }
            catch (Exception ex)
            {
                return StatusCode(500, new
                {
                    message = "Unable to add company holiday.",
                    error = ex.Message
                });
            }
        }

        // DELETE: api/EmployeeAttendance/holidays/2026-12-25
        [HttpDelete("holidays/{date}")]
        public async Task<IActionResult> DeleteHoliday(string date)
        {
            if (!TryGetEmployeeId(out int userId))
                return Unauthorized();

            if (!DateTime.TryParseExact(
                date,
                "yyyy-MM-dd",
                CultureInfo.InvariantCulture,
                DateTimeStyles.None,
                out DateTime holidayDate))
            {
                return BadRequest(new
                {
                    message = "Invalid holiday date."
                });
            }

            try
            {
                await using var connection = GetConnection();
                await connection.OpenAsync();

                const string sql = @"
                    DELETE FROM company_holidays
                    WHERE holiday_date = @Date
                      AND created_by = @UserId";

                await using var command = new MySqlCommand(sql, connection);

                command.Parameters.AddWithValue("@Date", holidayDate.Date);
                command.Parameters.AddWithValue("@UserId", userId);

                int rows = await command.ExecuteNonQueryAsync();

                if (rows == 0)
                {
                    return NotFound(new
                    {
                        message = "Holiday not found, or you did not add it."
                    });
                }

                return Ok(new
                {
                    message = "Holiday deleted successfully."
                });
            }
            catch (Exception ex)
            {
                return StatusCode(500, new
                {
                    message = "Unable to delete holiday.",
                    error = ex.Message
                });
            }
        }
    }

    public class AddHolidayRequest
    {
        public DateTime HolidayDate { get; set; }

        public string HolidayName { get; set; } = string.Empty;
    }

    public class MissedCheckoutRequest
    {
        public string Reason { get; set; } = string.Empty;
    }

    public class CheckOutWorkLogRequest
    {
        public List<WorkLogEntryRequest> WorkLogs { get; set; } = new();
    }

    public class WorkLogEntryRequest
    {
        public string TaskName { get; set; } = string.Empty;

        public DateTime WorkDate { get; set; }

        public decimal HoursWorked { get; set; }

        public string WorkDescription { get; set; } = string.Empty;
    }
}