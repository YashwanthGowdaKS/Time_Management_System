
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using MySqlConnector;
using System.Security.Claims;
using System.Globalization;

namespace TimeManagementSystem.Controllers
{
    [ApiController]
    [Route("api/[controller]")]
    [Authorize(Roles = "Manager1,Manager2")]
    public class ManagerAttendanceController : ControllerBase
    {
        private readonly IConfiguration _configuration;

        public ManagerAttendanceController(IConfiguration configuration)
        {
            _configuration = configuration;
        }

        private MySqlConnection GetConnection()
        {
            return new MySqlConnection(
                _configuration.GetConnectionString("DefaultConnection"));
        }

        private bool TryGetManagerId(out int managerId)
        {
            return int.TryParse(
                User.FindFirstValue(ClaimTypes.NameIdentifier),
                out managerId);
        }

        private static string CalculateStatus(decimal hours)
        {
            if (hours > 7)
                return "Present";

            if (hours >= 4)
                return "Half Day";

            return "Absent";
        }

        // GET: api/ManagerAttendance/requests
        // Optional filters: name, email, date
        [HttpGet("requests")]
        public async Task<IActionResult> GetRequests(
            [FromQuery] string? name,
            [FromQuery] string? email,
            [FromQuery] string? date)
        {
            if (!TryGetManagerId(out int managerId))
                return Unauthorized();

            DateTime? attendanceDate = null;

            if (!string.IsNullOrWhiteSpace(date))
            {
                if (!DateTime.TryParseExact(
                    date,
                    "yyyy-MM-dd",
                    CultureInfo.InvariantCulture,
                    DateTimeStyles.None,
                    out DateTime parsedDate))
                {
                    return BadRequest(new
                    {
                        message = "Invalid date. Use yyyy-MM-dd format."
                    });
                }

                attendanceDate = parsedDate.Date;
            }

            var requests = new List<object>();

            try
            {
                await using var connection = GetConnection();
                await connection.OpenAsync();

                const string sql = @"
                    SELECT
                        r.request_id,
                        r.attendance_id,
                        r.user_id,
                        r.manager_id,
                        r.attendance_date,
                        r.reason,
                        r.request_status,
                        r.actual_check_out,
                        r.rejected_attendance_status,
                        r.manager_remarks,
                        r.requested_at,

                        u.full_name AS employee_name,
                        u.email AS employee_email,

                        a.check_in,
                        a.check_out,
                        a.status AS attendance_status,
                        a.total_hours

                    FROM missed_checkout_requests r

                    INNER JOIN users u
                        ON u.user_id = r.user_id

                    INNER JOIN attendance a
                        ON a.attendance_id = r.attendance_id

                    WHERE r.manager_id = @ManagerId
                      AND u.manager_id = @ManagerId
                      AND r.request_status = 'Pending'

                      AND (
                          @Name IS NULL
                          OR u.full_name LIKE @Name
                      )

                      AND (
                          @Email IS NULL
                          OR u.email LIKE @Email
                      )

                      AND (
                          @Date IS NULL
                          OR r.attendance_date = @Date
                      )

                    ORDER BY r.requested_at DESC";

                await using var command = new MySqlCommand(sql, connection);

                command.Parameters.AddWithValue("@ManagerId", managerId);

                command.Parameters.AddWithValue(
                    "@Name",
                    string.IsNullOrWhiteSpace(name)
                        ? DBNull.Value
                        : "%" + name.Trim() + "%");

                command.Parameters.AddWithValue(
                    "@Email",
                    string.IsNullOrWhiteSpace(email)
                        ? DBNull.Value
                        : "%" + email.Trim() + "%");

                command.Parameters.AddWithValue(
                    "@Date",
                    attendanceDate.HasValue
                        ? attendanceDate.Value
                        : DBNull.Value);

                await using var reader = await command.ExecuteReaderAsync();

                while (await reader.ReadAsync())
                {
                    requests.Add(new
                    {
                        requestId = Convert.ToInt32(reader["request_id"]),
                        attendanceId = Convert.ToInt32(reader["attendance_id"]),
                        userId = Convert.ToInt32(reader["user_id"]),

                        employeeName = reader["employee_name"].ToString(),
                        employeeEmail = reader["employee_email"].ToString(),

                        attendanceDate = Convert.ToDateTime(reader["attendance_date"])
                            .ToString("yyyy-MM-dd"),

                        reason = reader["reason"].ToString(),

                        requestStatus = reader["request_status"].ToString(),

                        checkIn = reader["check_in"] == DBNull.Value
                            ? null
                            : reader["check_in"].ToString(),

                        checkOut = reader["check_out"] == DBNull.Value
                            ? null
                            : reader["check_out"].ToString(),

                        attendanceStatus = reader["attendance_status"].ToString(),

                        totalHours = reader["total_hours"] == DBNull.Value
                            ? (decimal?)null
                            : Convert.ToDecimal(reader["total_hours"]),

                        requestedAt = Convert.ToDateTime(reader["requested_at"])
                            .ToString("yyyy-MM-dd HH:mm:ss"),

                        managerRemarks = reader["manager_remarks"] == DBNull.Value
                            ? null
                            : reader["manager_remarks"].ToString()
                    });
                }

                return Ok(requests);
            }
            catch (Exception ex)
            {
                return StatusCode(500, new
                {
                    message = "Unable to load attendance approval requests.",
                    error = ex.Message
                });
            }
        }

        // PUT: api/ManagerAttendance/requests/5/approve
        [HttpPut("requests/{requestId:int}/approve")]
        public async Task<IActionResult> ApproveRequest(
            int requestId,
            [FromBody] ApproveMissedCheckoutRequest request)
        {
            if (!TryGetManagerId(out int managerId))
                return Unauthorized();

            if (request == null ||
                string.IsNullOrWhiteSpace(request.ActualCheckOut))
            {
                return BadRequest(new
                {
                    message = "Enter the actual Check Out time."
                });
            }

            if (!TimeSpan.TryParseExact(
                request.ActualCheckOut,
                new[] { @"hh\:mm", @"hh\:mm\:ss" },
                CultureInfo.InvariantCulture,
                out TimeSpan actualCheckOut))
            {
                return BadRequest(new
                {
                    message = "Invalid Check Out time. Use HH:mm format."
                });
            }

            if (actualCheckOut < TimeSpan.Zero ||
                actualCheckOut >= TimeSpan.FromDays(1))
            {
                return BadRequest(new
                {
                    message = "Invalid Check Out time."
                });
            }

            try
            {
                await using var connection = GetConnection();
                await connection.OpenAsync();

                await using var transaction =
                    await connection.BeginTransactionAsync();

                const string selectSql = @"
                    SELECT
                        r.attendance_id,
                        r.user_id,
                        r.attendance_date,
                        r.request_status,
                        u.manager_id,
                        a.check_in,
                        a.check_out,
                        a.is_manual

                    FROM missed_checkout_requests r

                    INNER JOIN users u
                        ON u.user_id = r.user_id

                    INNER JOIN attendance a
                        ON a.attendance_id = r.attendance_id

                    WHERE r.request_id = @RequestId
                      AND r.manager_id = @ManagerId
                      AND u.manager_id = @ManagerId

                    FOR UPDATE";

                int attendanceId;
                int employeeId;
                DateTime attendanceDate;
                TimeSpan checkIn;
                string requestStatus;
                bool isManual;

                await using (var command =
                    new MySqlCommand(selectSql, connection, transaction))
                {
                    command.Parameters.AddWithValue("@RequestId", requestId);
                    command.Parameters.AddWithValue("@ManagerId", managerId);

                    await using var reader = await command.ExecuteReaderAsync();

                    if (!await reader.ReadAsync())
                    {
                        await transaction.RollbackAsync();

                        return NotFound(new
                        {
                            message = "Request not found or you are not authorized to approve it."
                        });
                    }

                    requestStatus = reader["request_status"].ToString()!;

                    if (requestStatus != "Pending")
                    {
                        await transaction.RollbackAsync();

                        return Conflict(new
                        {
                            message = "This request has already been processed."
                        });
                    }

                    if (reader["check_in"] == DBNull.Value)
                    {
                        await transaction.RollbackAsync();

                        return BadRequest(new
                        {
                            message = "The attendance record has no Check In time."
                        });
                    }

                    if (reader["check_out"] != DBNull.Value)
                    {
                        await transaction.RollbackAsync();

                        return Conflict(new
                        {
                            message = "This attendance record already has a Check Out time."
                        });
                    }

                    attendanceId = Convert.ToInt32(reader["attendance_id"]);
                    employeeId = Convert.ToInt32(reader["user_id"]);
                    attendanceDate = Convert.ToDateTime(reader["attendance_date"]);
                    checkIn = TimeSpan.Parse(reader["check_in"].ToString()!);
                    isManual = Convert.ToBoolean(reader["is_manual"]);
                }

                if (isManual)
                {
                    await transaction.RollbackAsync();

                    return Conflict(new
                    {
                        message = "This attendance was manually corrected and cannot be automatically changed."
                    });
                }

                if (actualCheckOut <= checkIn)
                {
                    await transaction.RollbackAsync();

                    return BadRequest(new
                    {
                        message = "Check Out time must be later than Check In time. Overnight shifts are not supported by this implementation."
                    });
                }

                decimal totalHours = Math.Round(
                    (decimal)(actualCheckOut - checkIn).TotalHours, 2);

                string status = CalculateStatus(totalHours);

                const string updateAttendanceSql = @"
                    UPDATE attendance
                    SET check_out = @CheckOut,
                        total_hours = @TotalHours,
                        status = @Status,
                        is_manual = 1,
                        correction_reason = @Reason,
                        updated_by = @ManagerId,
                        updated_at = NOW()
                    WHERE attendance_id = @AttendanceId
                      AND user_id = @EmployeeId
                      AND check_out IS NULL";

                await using (var updateCommand =
                    new MySqlCommand(updateAttendanceSql, connection, transaction))
                {
                    updateCommand.Parameters.AddWithValue("@CheckOut", actualCheckOut);
                    updateCommand.Parameters.AddWithValue("@TotalHours", totalHours);
                    updateCommand.Parameters.AddWithValue("@Status", status);
                    updateCommand.Parameters.AddWithValue(
                        "@Reason", "Manager-approved missed Check Out.");

                    updateCommand.Parameters.AddWithValue("@ManagerId", managerId);
                    updateCommand.Parameters.AddWithValue("@AttendanceId", attendanceId);
                    updateCommand.Parameters.AddWithValue("@EmployeeId", employeeId);

                    int rows = await updateCommand.ExecuteNonQueryAsync();

                    if (rows != 1)
                    {
                        await transaction.RollbackAsync();

                        return Conflict(new
                        {
                            message = "Attendance could not be updated. Refresh and try again."
                        });
                    }
                }

                const string updateRequestSql = @"
                    UPDATE missed_checkout_requests
                    SET request_status = 'Approved',
                        actual_check_out = @CheckOut,
                        reviewed_by = @ManagerId,
                        reviewed_at = NOW(),
                        manager_remarks = @Remarks
                    WHERE request_id = @RequestId
                      AND request_status = 'Pending'
                      AND manager_id = @ManagerId";

                await using (var updateRequestCommand =
                    new MySqlCommand(updateRequestSql, connection, transaction))
                {
                    updateRequestCommand.Parameters.AddWithValue("@CheckOut", actualCheckOut);
                    updateRequestCommand.Parameters.AddWithValue("@ManagerId", managerId);
                    updateRequestCommand.Parameters.AddWithValue(
                        "@Remarks",
                        string.IsNullOrWhiteSpace(request.ManagerRemarks)
                            ? DBNull.Value
                            : request.ManagerRemarks.Trim());

                    updateRequestCommand.Parameters.AddWithValue("@RequestId", requestId);

                    int rows = await updateRequestCommand.ExecuteNonQueryAsync();

                    if (rows != 1)
                    {
                        await transaction.RollbackAsync();

                        return Conflict(new
                        {
                            message = "The request could not be approved."
                        });
                    }
                }

                await transaction.CommitAsync();

                return Ok(new
                {
                    message = "Missed Check Out approved successfully.",
                    attendanceDate = attendanceDate.ToString("yyyy-MM-dd"),
                    checkOut = actualCheckOut.ToString(@"hh\:mm\:ss"),
                    totalHours,
                    status
                });
            }
            catch (Exception ex)
            {
                return StatusCode(500, new
                {
                    message = "Unable to approve attendance request.",
                    error = ex.Message
                });
            }
        }

        // PUT: api/ManagerAttendance/requests/5/reject
        [HttpPut("requests/{requestId:int}/reject")]
        public async Task<IActionResult> RejectRequest(
            int requestId,
            [FromBody] RejectMissedCheckoutRequest request)
        {
            if (!TryGetManagerId(out int managerId))
                return Unauthorized();

            string status = (request?.AttendanceStatus ?? "").Trim();

            if (status != "Absent" && status != "Half Day")
            {
                return BadRequest(new
                {
                    message = "Select Absent or Half Day."
                });
            }

            if (request!.ManagerRemarks?.Length > 500)
            {
                return BadRequest(new
                {
                    message = "Manager remarks cannot exceed 500 characters."
                });
            }

            try
            {
                await using var connection = GetConnection();
                await connection.OpenAsync();

                await using var transaction =
                    await connection.BeginTransactionAsync();

                const string selectSql = @"
                    SELECT
                        r.attendance_id,
                        r.user_id,
                        r.request_status,
                        u.manager_id,
                        a.check_out

                    FROM missed_checkout_requests r

                    INNER JOIN users u
                        ON u.user_id = r.user_id

                    INNER JOIN attendance a
                        ON a.attendance_id = r.attendance_id

                    WHERE r.request_id = @RequestId
                      AND r.manager_id = @ManagerId
                      AND u.manager_id = @ManagerId

                    FOR UPDATE";

                int attendanceId;
                int employeeId;
                string requestStatus;

                await using (var command =
                    new MySqlCommand(selectSql, connection, transaction))
                {
                    command.Parameters.AddWithValue("@RequestId", requestId);
                    command.Parameters.AddWithValue("@ManagerId", managerId);

                    await using var reader = await command.ExecuteReaderAsync();

                    if (!await reader.ReadAsync())
                    {
                        await transaction.RollbackAsync();

                        return NotFound(new
                        {
                            message = "Request not found or you are not authorized to reject it."
                        });
                    }

                    requestStatus = reader["request_status"].ToString()!;

                    if (requestStatus != "Pending")
                    {
                        await transaction.RollbackAsync();

                        return Conflict(new
                        {
                            message = "This request has already been processed."
                        });
                    }

                    if (reader["check_out"] != DBNull.Value)
                    {
                        await transaction.RollbackAsync();

                        return Conflict(new
                        {
                            message = "This attendance already has a Check Out time."
                        });
                    }

                    attendanceId = Convert.ToInt32(reader["attendance_id"]);
                    employeeId = Convert.ToInt32(reader["user_id"]);
                }

                const string updateAttendanceSql = @"
                    UPDATE attendance
                    SET status = @Status,
                        is_manual = 1,
                        correction_reason = @Reason,
                        updated_by = @ManagerId,
                        updated_at = NOW()
                    WHERE attendance_id = @AttendanceId
                      AND user_id = @EmployeeId
                      AND check_out IS NULL";

                string reason = string.IsNullOrWhiteSpace(request.ManagerRemarks)
                    ? "Missed Check Out request rejected by manager."
                    : request.ManagerRemarks.Trim();

                await using (var updateCommand =
                    new MySqlCommand(updateAttendanceSql, connection, transaction))
                {
                    updateCommand.Parameters.AddWithValue("@Status", status);
                    updateCommand.Parameters.AddWithValue("@Reason", reason);
                    updateCommand.Parameters.AddWithValue("@ManagerId", managerId);
                    updateCommand.Parameters.AddWithValue("@AttendanceId", attendanceId);
                    updateCommand.Parameters.AddWithValue("@EmployeeId", employeeId);

                    int rows = await updateCommand.ExecuteNonQueryAsync();

                    if (rows != 1)
                    {
                        await transaction.RollbackAsync();

                        return Conflict(new
                        {
                            message = "Attendance could not be updated."
                        });
                    }
                }

                const string updateRequestSql = @"
                    UPDATE missed_checkout_requests
                    SET request_status = 'Rejected',
                        rejected_attendance_status = @Status,
                        reviewed_by = @ManagerId,
                        reviewed_at = NOW(),
                        manager_remarks = @Remarks
                    WHERE request_id = @RequestId
                      AND request_status = 'Pending'
                      AND manager_id = @ManagerId";

                await using (var updateRequestCommand =
                    new MySqlCommand(updateRequestSql, connection, transaction))
                {
                    updateRequestCommand.Parameters.AddWithValue("@Status", status);
                    updateRequestCommand.Parameters.AddWithValue("@ManagerId", managerId);
                    updateRequestCommand.Parameters.AddWithValue("@Remarks", reason);
                    updateRequestCommand.Parameters.AddWithValue("@RequestId", requestId);

                    int rows = await updateRequestCommand.ExecuteNonQueryAsync();

                    if (rows != 1)
                    {
                        await transaction.RollbackAsync();

                        return Conflict(new
                        {
                            message = "The request could not be rejected."
                        });
                    }
                }

                await transaction.CommitAsync();

                return Ok(new
                {
                    message = "Request rejected. Attendance marked as " + status + ".",
                    attendanceStatus = status
                });
            }
            catch (Exception ex)
            {
                return StatusCode(500, new
                {
                    message = "Unable to reject attendance request.",
                    error = ex.Message
                });
            }
        }
    }

    public class ApproveMissedCheckoutRequest
    {
        public string ActualCheckOut { get; set; } = string.Empty;
        public string? ManagerRemarks { get; set; }
    }

    public class RejectMissedCheckoutRequest
    {
        public string AttendanceStatus { get; set; } = string.Empty;
        public string? ManagerRemarks { get; set; }
    }
}
