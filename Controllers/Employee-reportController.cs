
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
    public class EmployeeReportController : ControllerBase
    {
        private readonly IConfiguration _configuration;

        public EmployeeReportController(IConfiguration configuration)
        {
            _configuration = configuration;
        }

        private MySqlConnection GetConnection()
        {
            return new MySqlConnection(
                _configuration.GetConnectionString("DefaultConnection")
            );
        }

        [HttpGet("my-report")]
        public async Task<IActionResult> GetMyReport(
            [FromQuery] string? month)
        {
            // Get logged-in employee ID from JWT token.
            string? userIdClaim =
                User.FindFirstValue(ClaimTypes.NameIdentifier);

            if (!int.TryParse(userIdClaim, out int userId))
            {
                return Unauthorized(new
                {
                    message = "Invalid employee login."
                });
            }

            // Get selected month or current month.
            DateTime selectedMonth;

            if (string.IsNullOrWhiteSpace(month))
            {
                selectedMonth = DateTime.Today;
            }
            else if (!DateTime.TryParseExact(
                month,
                "yyyy-MM",
                CultureInfo.InvariantCulture,
                DateTimeStyles.None,
                out selectedMonth))
            {
                return BadRequest(new
                {
                    message = "Invalid month. Use YYYY-MM format."
                });
            }

            DateTime startDate = new DateTime(
                selectedMonth.Year,
                selectedMonth.Month,
                1
            );

            DateTime endDate = startDate.AddMonths(1);

            try
            {
                using var connection = GetConnection();
                await connection.OpenAsync();

                // ==========================================
                // 1. ATTENDANCE SUMMARY
                // ==========================================

                int presentDays = 0;
                int absentDays = 0;
                int halfDays = 0;

                string attendanceSummarySql = @"
                    SELECT
                        COALESCE(SUM(status = 'Present'), 0) AS presentDays,
                        COALESCE(SUM(status = 'Absent'), 0) AS absentDays,
                        COALESCE(SUM(status = 'Half Day'), 0) AS halfDays
                    FROM attendance
                    WHERE user_id = @UserId
                      AND attendance_date >= @StartDate
                      AND attendance_date < @EndDate";

                using (var cmd = new MySqlCommand(
                    attendanceSummarySql, connection))
                {
                    cmd.Parameters.AddWithValue("@UserId", userId);
                    cmd.Parameters.AddWithValue("@StartDate", startDate);
                    cmd.Parameters.AddWithValue("@EndDate", endDate);

                    using var reader = await cmd.ExecuteReaderAsync();

                    if (await reader.ReadAsync())
                    {
                        presentDays = Convert.ToInt32(
                            reader["presentDays"]);

                        absentDays = Convert.ToInt32(
                            reader["absentDays"]);

                        halfDays = Convert.ToInt32(
                            reader["halfDays"]);
                    }
                }

                int recordedDays =
                    presentDays + absentDays + halfDays;

                double attendancePercentage = recordedDays == 0
                    ? 0
                    : Math.Round(
                        ((presentDays + halfDays * 0.5)
                        / recordedDays) * 100,
                        1
                    );

                // ==========================================
                // 2. TASK SUMMARY
                // Include tasks assigned OR completed
                // during the selected month.
                // ==========================================

                int totalTasks = 0;
                int completedTasks = 0;
                int pendingTasks = 0;

                string taskSummarySql = @"
                    SELECT
                        COUNT(*) AS totalTasks,

                        COALESCE(
                            SUM(task_status = 'Completed'), 0
                        ) AS completedTasks,

                        COALESCE(
                            SUM(task_status <> 'Completed'), 0
                        ) AS pendingTasks

                    FROM task_assignments

                    WHERE user_id = @UserId

                      AND (
                          (
                              assigned_date >= @StartDate
                              AND assigned_date < @EndDate
                          )

                          OR

                          (
                              completion_date >= @StartDate
                              AND completion_date < @EndDate
                          )
                      )";

                using (var cmd = new MySqlCommand(
                    taskSummarySql, connection))
                {
                    cmd.Parameters.AddWithValue("@UserId", userId);
                    cmd.Parameters.AddWithValue("@StartDate", startDate);
                    cmd.Parameters.AddWithValue("@EndDate", endDate);

                    using var reader = await cmd.ExecuteReaderAsync();

                    if (await reader.ReadAsync())
                    {
                        totalTasks = Convert.ToInt32(
                            reader["totalTasks"]);

                        completedTasks = Convert.ToInt32(
                            reader["completedTasks"]);

                        pendingTasks = Convert.ToInt32(
                            reader["pendingTasks"]);
                    }
                }

                // ==========================================
                // 3. WORKING HOURS SUMMARY
                // ==========================================

                decimal totalHours = 0;

                string hoursSummarySql = @"
                    SELECT
                        COALESCE(SUM(hours_worked), 0) AS totalHours
                    FROM time_logs
                    WHERE user_id = @UserId
                      AND log_date >= @StartDate
                      AND log_date < @EndDate";

                using (var cmd = new MySqlCommand(
                    hoursSummarySql, connection))
                {
                    cmd.Parameters.AddWithValue("@UserId", userId);
                    cmd.Parameters.AddWithValue("@StartDate", startDate);
                    cmd.Parameters.AddWithValue("@EndDate", endDate);

                    object? result = await cmd.ExecuteScalarAsync();

                    if (result != null && result != DBNull.Value)
                    {
                        totalHours = Convert.ToDecimal(result);
                    }
                }

                // ==========================================
                // 4. DAILY ATTENDANCE RECORDS
                // ==========================================

                var attendance = new List<object>();

                string attendanceSql = @"
                    SELECT
                        attendance_date,
                        check_in,
                        check_out,
                        status,

                        CASE
                            WHEN check_in IS NOT NULL
                             AND check_out IS NOT NULL
                            THEN TIME_FORMAT(
                                TIMEDIFF(check_out, check_in),
                                '%H:%i'
                            )
                            ELSE NULL
                        END AS duration

                    FROM attendance

                    WHERE user_id = @UserId
                      AND attendance_date >= @StartDate
                      AND attendance_date < @EndDate

                    ORDER BY attendance_date DESC";

                using (var cmd = new MySqlCommand(
                    attendanceSql, connection))
                {
                    cmd.Parameters.AddWithValue("@UserId", userId);
                    cmd.Parameters.AddWithValue("@StartDate", startDate);
                    cmd.Parameters.AddWithValue("@EndDate", endDate);

                    using var reader = await cmd.ExecuteReaderAsync();

                    while (await reader.ReadAsync())
                    {
                        attendance.Add(new
                        {
                            attendanceDate = Convert.ToDateTime(
                                reader["attendance_date"]
                            ).ToString("yyyy-MM-dd"),

                            checkIn = reader["check_in"] == DBNull.Value
                                ? null
                                : reader["check_in"].ToString(),

                            checkOut = reader["check_out"] == DBNull.Value
                                ? null
                                : reader["check_out"].ToString(),

                            status = reader["status"] == DBNull.Value
                                ? "Not Marked"
                                : reader["status"].ToString(),

                            duration = reader["duration"] == DBNull.Value
                                ? null
                                : reader["duration"].ToString()
                        });
                    }
                }

                // ==========================================
                // 5. EMPLOYEE TASK HISTORY
                // Include tasks assigned OR completed
                // during the selected month.
                // ==========================================

                var tasks = new List<object>();

                string tasksSql = @"
                    SELECT
                        ta.assignment_id,
                        t.task_name,
                        ta.assigned_date,
                        ta.due_date,
                        ta.completion_date,
                        ta.task_status,
                        ta.approval_status,
                        ta.manager_remarks

                    FROM task_assignments ta

                    INNER JOIN tasks t
                        ON ta.task_id = t.task_id

                    WHERE ta.user_id = @UserId

                      AND (
                          (
                              ta.assigned_date >= @StartDate
                              AND ta.assigned_date < @EndDate
                          )

                          OR

                          (
                              ta.completion_date >= @StartDate
                              AND ta.completion_date < @EndDate
                          )
                      )

                    ORDER BY
                        COALESCE(
                            ta.completion_date,
                            ta.assigned_date
                        ) DESC";

                using (var cmd = new MySqlCommand(
                    tasksSql, connection))
                {
                    cmd.Parameters.AddWithValue("@UserId", userId);
                    cmd.Parameters.AddWithValue("@StartDate", startDate);
                    cmd.Parameters.AddWithValue("@EndDate", endDate);

                    using var reader = await cmd.ExecuteReaderAsync();

                    while (await reader.ReadAsync())
                    {
                        tasks.Add(new
                        {
                            assignmentId = Convert.ToInt32(
                                reader["assignment_id"]
                            ),

                            taskName = reader["task_name"].ToString(),

                            assignedDate = Convert.ToDateTime(
                                reader["assigned_date"]
                            ).ToString("yyyy-MM-dd"),

                            dueDate = reader["due_date"] == DBNull.Value
                                ? null
                                : Convert.ToDateTime(
                                    reader["due_date"]
                                ).ToString("yyyy-MM-dd"),

                            completionDate =
                                reader["completion_date"] == DBNull.Value
                                ? null
                                : Convert.ToDateTime(
                                    reader["completion_date"]
                                ).ToString("yyyy-MM-dd"),

                            taskStatus = reader["task_status"].ToString(),

                            approvalStatus =
                                reader["approval_status"] == DBNull.Value
                                ? "Pending"
                                : reader["approval_status"].ToString(),

                            managerRemarks =
                                reader["manager_remarks"] == DBNull.Value
                                ? ""
                                : reader["manager_remarks"].ToString()
                        });
                    }
                }

                // ==========================================
                // 6. DAILY WORKING HOURS
                // ==========================================

                var dailyHours = new List<object>();

                string dailyHoursSql = @"
                    SELECT
                        log_date,
                        COALESCE(SUM(hours_worked), 0) AS hours

                    FROM time_logs

                    WHERE user_id = @UserId
                      AND log_date >= @StartDate
                      AND log_date < @EndDate

                    GROUP BY log_date

                    ORDER BY log_date";

                using (var cmd = new MySqlCommand(
                    dailyHoursSql, connection))
                {
                    cmd.Parameters.AddWithValue("@UserId", userId);
                    cmd.Parameters.AddWithValue("@StartDate", startDate);
                    cmd.Parameters.AddWithValue("@EndDate", endDate);

                    using var reader = await cmd.ExecuteReaderAsync();

                    while (await reader.ReadAsync())
                    {
                        dailyHours.Add(new
                        {
                            date = Convert.ToDateTime(
                                reader["log_date"]
                            ).ToString("yyyy-MM-dd"),

                            hours = Convert.ToDecimal(
                                reader["hours"]
                            )
                        });
                    }
                }

                // ==========================================
                // 7. RETURN COMPLETE EMPLOYEE REPORT
                // ==========================================

                return Ok(new
                {
                    month = startDate.ToString("yyyy-MM"),

                    summary = new
                    {
                        totalTasks,
                        completedTasks,
                        pendingTasks,
                        totalHours,
                        presentDays,
                        absentDays,
                        halfDays,
                        attendancePercentage
                    },

                    attendance,
                    tasks,
                    dailyHours
                });
            }
            catch (Exception ex)
            {
                return StatusCode(500, new
                {
                    message = "Unable to load employee report.",
                    error = ex.Message
                });
            }
        }
    }
}
