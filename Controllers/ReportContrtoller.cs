using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using MySqlConnector;
using System.Globalization;
using System.Security.Claims;

namespace TimeManagementSystem.Controllers
{
    [ApiController]
    [Route("api/[controller]")]
    public class ReportController : ControllerBase
    {
        private readonly IConfiguration _configuration;

        public ReportController(IConfiguration configuration)
        {
            _configuration = configuration;
        }

        // DATABASE CONNECTION
        private MySqlConnection GetConnection()
        {
            return new MySqlConnection(
                _configuration.GetConnectionString("DefaultConnection"));
        }

        // GET LOGGED-IN USER ID FROM JWT
        private int? GetUserId()
        {
            string? id = User.FindFirstValue(ClaimTypes.NameIdentifier);

            return int.TryParse(id, out int userId)
                ? userId
                : null;
        }

        // =====================================================
        // 1. MANAGER - TEAM WORK HOURS REPORT
        // GET: api/Report/team
        // =====================================================

        [HttpGet("team")]
        [Authorize(Roles = "Manager1,Manager2")]
        public async Task<IActionResult> GetTeamReports(
            DateTime? fromDate,
            DateTime? toDate,
            string? status)
        {
            int? managerId = GetUserId();

            if (managerId == null)
                return Unauthorized();

            await using var connection = GetConnection();
            await connection.OpenAsync();

            string sql = @"
                SELECT
                    tl.log_id,
                    tl.user_id,
                    u.full_name,
                    tl.task_id,
                    t.task_name,
                    tl.log_date,
                    tl.hours_worked,
                    tl.status,
                    tl.notes
                FROM time_logs tl
                INNER JOIN users u ON tl.user_id = u.user_id
                INNER JOIN tasks t ON tl.task_id = t.task_id
                WHERE u.manager_id = @ManagerId";

            if (fromDate.HasValue)
                sql += " AND tl.log_date >= @FromDate";

            if (toDate.HasValue)
                sql += " AND tl.log_date < @ToDate";

            if (!string.IsNullOrWhiteSpace(status))
                sql += " AND tl.status = @Status";

            sql += " ORDER BY tl.log_date DESC";

            await using var command = new MySqlCommand(sql, connection);

            command.Parameters.AddWithValue("@ManagerId", managerId.Value);

            if (fromDate.HasValue)
                command.Parameters.AddWithValue(
                    "@FromDate", fromDate.Value.Date);

            if (toDate.HasValue)
                command.Parameters.AddWithValue(
                    "@ToDate", toDate.Value.Date.AddDays(1));

            if (!string.IsNullOrWhiteSpace(status))
                command.Parameters.AddWithValue("@Status", status);

            await using var reader = await command.ExecuteReaderAsync();

            var reports = new List<object>();

            while (await reader.ReadAsync())
            {
                reports.Add(new
                {
                    logId = reader.GetInt32("log_id"),
                    userId = reader.GetInt32("user_id"),
                    fullName = reader.GetString("full_name"),
                    taskId = reader.GetInt32("task_id"),
                    taskName = reader.GetString("task_name"),
                    logDate = reader.GetDateTime("log_date")
                        .ToString("yyyy-MM-dd"),
                    hoursWorked = reader.GetDecimal("hours_worked"),
                    status = reader.IsDBNull(reader.GetOrdinal("status"))
                        ? "Pending"
                        : reader.GetString("status"),
                    notes = reader.IsDBNull(reader.GetOrdinal("notes"))
                        ? ""
                        : reader.GetString("notes")
                });
            }

            return Ok(reports);
        }

        // =====================================================
        // 2. MANAGER - TEAM TASK PROGRESS
        // GET: api/Report/team-tasks
        // =====================================================

        [HttpGet("team-tasks")]
        [Authorize(Roles = "Manager1,Manager2")]
        public async Task<IActionResult> GetTeamTasks()
        {
            int? managerId = GetUserId();

            if (managerId == null)
                return Unauthorized();

            await using var connection = GetConnection();
            await connection.OpenAsync();

            const string sql = @"
                SELECT
                    ta.assignment_id,
                    ta.user_id,
                    u.full_name,
                    t.task_id,
                    t.task_name,
                    t.task_description,
                    ta.assigned_date,
                    ta.due_date,
                    ta.completion_date,
                    ta.approval_status,
                    ta.task_status,
                    ta.manager_remarks
                FROM task_assignments ta
                INNER JOIN users u ON ta.user_id = u.user_id
                INNER JOIN tasks t ON ta.task_id = t.task_id
                WHERE u.manager_id = @ManagerId
                  AND u.role = 'Employee'
                ORDER BY ta.assignment_id DESC";

            await using var command = new MySqlCommand(sql, connection);

            command.Parameters.AddWithValue("@ManagerId", managerId.Value);

            await using var reader = await command.ExecuteReaderAsync();

            var reports = new List<object>();

            while (await reader.ReadAsync())
            {
                bool isCompleted = !reader.IsDBNull(
                    reader.GetOrdinal("completion_date"));

                reports.Add(new
                {
                    assignmentId = reader.GetInt32("assignment_id"),
                    userId = reader.GetInt32("user_id"),
                    fullName = reader.GetString("full_name"),
                    taskId = reader.GetInt32("task_id"),
                    taskName = reader.GetString("task_name"),

                    taskDescription = reader.IsDBNull(
                        reader.GetOrdinal("task_description"))
                        ? ""
                        : reader.GetString("task_description"),

                    assignedDate = reader.GetDateTime("assigned_date")
                        .ToString("yyyy-MM-dd"),

                    dueDate = reader.IsDBNull(reader.GetOrdinal("due_date"))
                        ? null
                        : reader.GetDateTime("due_date")
                            .ToString("yyyy-MM-dd"),

                    completionDate = isCompleted
                        ? reader.GetDateTime("completion_date")
                            .ToString("yyyy-MM-dd")
                        : null,

                    taskStatus = reader.IsDBNull(
                        reader.GetOrdinal("task_status"))
                        ? "Pending"
                        : reader.GetString("task_status"),

                    approvalStatus = reader.IsDBNull(
                        reader.GetOrdinal("approval_status"))
                        ? "Pending"
                        : reader.GetString("approval_status"),

                    managerRemarks = reader.IsDBNull(
                        reader.GetOrdinal("manager_remarks"))
                        ? ""
                        : reader.GetString("manager_remarks")
                });
            }

            return Ok(reports);
        }

        // =====================================================
        // 3. MANAGER - COMPANY HOLIDAYS
        // GET: api/Report/team-holidays
        // =====================================================

        [HttpGet("team-holidays")]
        [Authorize(Roles = "Manager1,Manager2")]
        public async Task<IActionResult> GetTeamHolidays(
            DateTime? fromDate,
            DateTime? toDate)
        {
            await using var connection = GetConnection();
            await connection.OpenAsync();

            string sql = @"
                SELECT holiday_date, holiday_name
                FROM company_holidays
                WHERE 1 = 1";

            if (fromDate.HasValue)
                sql += " AND holiday_date >= @FromDate";

            if (toDate.HasValue)
                sql += " AND holiday_date < @ToDate";

            sql += " ORDER BY holiday_date ASC";

            await using var command = new MySqlCommand(sql, connection);

            if (fromDate.HasValue)
                command.Parameters.AddWithValue(
                    "@FromDate", fromDate.Value.Date);

            if (toDate.HasValue)
                command.Parameters.AddWithValue(
                    "@ToDate", toDate.Value.Date.AddDays(1));

            await using var reader = await command.ExecuteReaderAsync();

            var holidays = new List<object>();

            while (await reader.ReadAsync())
            {
                holidays.Add(new
                {
                    holidayDate = reader.GetDateTime("holiday_date")
                        .ToString("yyyy-MM-dd"),
                    holidayName = reader.GetString("holiday_name")
                });
            }

            return Ok(holidays);
        }

        // =====================================================
        // 4. EMPLOYEE - MONTHLY WORK REPORT
        // GET: api/Report/my-report?month=2026-12
        // =====================================================

        [HttpGet("my-report")]
        [Authorize(Roles = "Employee")]
        public async Task<IActionResult> GetMyReport(
            [FromQuery] string month)
        {
            int? userId = GetUserId();

            if (userId == null)
                return Unauthorized();

            if (!DateTime.TryParseExact(
                month,
                "yyyy-MM",
                CultureInfo.InvariantCulture,
                DateTimeStyles.None,
                out DateTime selectedMonth))
            {
                return BadRequest(new
                {
                    message = "Select a valid month in yyyy-MM format."
                });
            }

            DateTime startDate = new DateTime(
                selectedMonth.Year, selectedMonth.Month, 1);

            DateTime endDate = startDate.AddMonths(1);

            await using var connection = GetConnection();
            await connection.OpenAsync();

            const string sql = @"
                SELECT
                    t.task_name,
                    ta.due_date,
                    ta.completion_date,
                    ta.approval_status,
                    ta.task_status,
                    ta.manager_remarks
                FROM task_assignments ta
                INNER JOIN tasks t ON ta.task_id = t.task_id
                WHERE ta.user_id = @UserId
                AND (
                    (ta.due_date >= @StartDate
                     AND ta.due_date < @EndDate)
                    OR
                    (ta.completion_date >= @StartDate
                     AND ta.completion_date < @EndDate)
                )
                ORDER BY ta.assignment_id DESC";

            var tasks = new List<object>();

            int totalTasks = 0;
            int completedTasks = 0;
            int pendingTasks = 0;

            await using (var command = new MySqlCommand(sql, connection))
            {
                command.Parameters.AddWithValue("@UserId", userId.Value);
                command.Parameters.AddWithValue("@StartDate", startDate);
                command.Parameters.AddWithValue("@EndDate", endDate);

                await using var reader = await command.ExecuteReaderAsync();

                while (await reader.ReadAsync())
                {
                    bool isCompleted = !reader.IsDBNull(
                        reader.GetOrdinal("completion_date"));

                    string approvalStatus = reader.IsDBNull(
                        reader.GetOrdinal("approval_status"))
                        ? "Pending"
                        : reader.GetString("approval_status");

                    string taskStatus = reader.IsDBNull(
                        reader.GetOrdinal("task_status"))
                        ? (isCompleted ? "Completed" : "Pending")
                        : reader.GetString("task_status");

                    totalTasks++;

                    if (taskStatus == "Completed")
                        completedTasks++;
                    else
                        pendingTasks++;

                    tasks.Add(new
                    {
                        taskName = reader.GetString("task_name"),

                        dueDate = reader.IsDBNull(reader.GetOrdinal("due_date"))
                            ? null
                            : reader.GetDateTime("due_date")
                                .ToString("yyyy-MM-dd"),

                        completionDate = isCompleted
                            ? reader.GetDateTime("completion_date")
                                .ToString("yyyy-MM-dd")
                            : null,

                        taskStatus,
                        approvalStatus,

                        managerRemarks = reader.IsDBNull(
                            reader.GetOrdinal("manager_remarks"))
                            ? ""
                            : reader.GetString("manager_remarks")
                    });
                }
            }

            return Ok(new
            {
                summary = new
                {
                    totalTasks,
                    completedTasks,
                    pendingTasks
                },
                tasks
            });
        }

        // =====================================================
        // 5. ADMIN - ALL EMPLOYEE WORK-HOUR REPORTS
        // GET: api/Report/all
        // =====================================================

        [HttpGet("all")]
        [Authorize(Roles = "Admin")]
        public async Task<IActionResult> GetAllReports()
        {
            await using var connection = GetConnection();
            await connection.OpenAsync();

            const string sql = @"
                SELECT
                    tl.log_id,
                    tl.user_id,
                    u.full_name,
                    tl.task_id,
                    t.task_name,
                    tl.log_date,
                    tl.hours_worked,
                    tl.status,
                    tl.notes
                FROM time_logs tl
                INNER JOIN users u ON tl.user_id = u.user_id
                INNER JOIN tasks t ON tl.task_id = t.task_id
                ORDER BY tl.log_date DESC";

            await using var command = new MySqlCommand(sql, connection);
            await using var reader = await command.ExecuteReaderAsync();

            var reports = new List<object>();

            while (await reader.ReadAsync())
            {
                reports.Add(new
                {
                    logId = reader.GetInt32("log_id"),
                    userId = reader.GetInt32("user_id"),
                    fullName = reader.GetString("full_name"),
                    taskId = reader.GetInt32("task_id"),
                    taskName = reader.GetString("task_name"),
                    logDate = reader.GetDateTime("log_date")
                        .ToString("yyyy-MM-dd"),
                    hoursWorked = reader.GetDecimal("hours_worked"),
                    status = reader.IsDBNull(reader.GetOrdinal("status"))
                        ? "Pending"
                        : reader.GetString("status"),
                    notes = reader.IsDBNull(reader.GetOrdinal("notes"))
                        ? ""
                        : reader.GetString("notes")
                });
            }

            return Ok(reports);
        }

        // =====================================================
        // 6. ADMIN - ANALYTICS / VISUALISATION
        // GET: api/Report/visualisation
        // =====================================================

        [HttpGet("visualisation")]
        [Authorize(Roles = "Admin")]
        public async Task<IActionResult> GetVisualisation(
            [FromQuery] int? employeeId,
            [FromQuery] int? taskId,
            [FromQuery] string? month)
        {
            DateTime? monthStart = null;
            DateTime? monthEnd = null;

            if (!string.IsNullOrWhiteSpace(month))
            {
                if (!DateTime.TryParseExact(
                    month,
                    "yyyy-MM",
                    CultureInfo.InvariantCulture,
                    DateTimeStyles.None,
                    out DateTime selectedMonth))
                {
                    return BadRequest(new
                    {
                        message = "Invalid month. Use yyyy-MM format."
                    });
                }

                monthStart = new DateTime(
                    selectedMonth.Year, selectedMonth.Month, 1);

                monthEnd = monthStart.Value.AddMonths(1);
            }

            if (employeeId.HasValue && employeeId.Value <= 0)
                return BadRequest(new { message = "Invalid employee ID." });

            if (taskId.HasValue && taskId.Value <= 0)
                return BadRequest(new { message = "Invalid task ID." });

            await using var connection = GetConnection();
            await connection.OpenAsync();

            string filter = " WHERE 1 = 1";

            if (employeeId.HasValue)
                filter += " AND tl.user_id = @EmployeeId";

            if (taskId.HasValue)
            {
                filter += @"
                    AND tl.task_id IN
                    (
                        SELECT task_id
                        FROM tasks
                        WHERE LOWER(TRIM(task_name)) =
                        (
                            SELECT LOWER(TRIM(task_name))
                            FROM tasks
                            WHERE task_id = @TaskId
                        )
                    )";
            }

            if (monthStart.HasValue)
            {
                filter += @"
                    AND tl.log_date >= @MonthStart
                    AND tl.log_date < @MonthEnd";
            }

            // TOTAL WORKING HOURS
            string totalHoursSql = @"
                SELECT COALESCE(SUM(tl.hours_worked), 0)
                FROM time_logs tl" + filter;

            decimal totalHours;

            await using (var command =
                new MySqlCommand(totalHoursSql, connection))
            {
                AddAnalyticsFilters(
                    command, employeeId, taskId, monthStart, monthEnd);

                totalHours = Convert.ToDecimal(
                    await command.ExecuteScalarAsync());
            }

            // TOTAL EMPLOYEES
            string employeeCountSql = @"
                SELECT COUNT(DISTINCT tl.user_id)
                FROM time_logs tl
                INNER JOIN users u ON tl.user_id = u.user_id"
                + filter + @"
                AND u.role = 'Employee'";

            int totalEmployees;

            await using (var command =
                new MySqlCommand(employeeCountSql, connection))
            {
                AddAnalyticsFilters(
                    command, employeeId, taskId, monthStart, monthEnd);

                totalEmployees = Convert.ToInt32(
                    await command.ExecuteScalarAsync());
            }

            // TOTAL UNIQUE TASKS
            string taskCountSql = @"
                SELECT COUNT(DISTINCT LOWER(TRIM(t.task_name)))
                FROM time_logs tl
                INNER JOIN tasks t ON tl.task_id = t.task_id"
                + filter + @"
                AND t.task_name IS NOT NULL
                AND TRIM(t.task_name) <> ''";

            int totalTasks;

            await using (var command =
                new MySqlCommand(taskCountSql, connection))
            {
                AddAnalyticsFilters(
                    command, employeeId, taskId, monthStart, monthEnd);

                totalTasks = Convert.ToInt32(
                    await command.ExecuteScalarAsync());
            }

            // DAILY WORKING HOURS - LAST 7 DAYS
            string dailySql = @"
                SELECT
                    DATE(tl.log_date) AS workDate,
                    SUM(tl.hours_worked) AS totalHours
                FROM time_logs tl"
                + filter + @"
                AND tl.log_date >= DATE_SUB(CURDATE(), INTERVAL 6 DAY)
                GROUP BY DATE(tl.log_date)
                ORDER BY workDate";

            var dailyHours = new List<object>();

            await using (var command =
                new MySqlCommand(dailySql, connection))
            {
                AddAnalyticsFilters(
                    command, employeeId, taskId, monthStart, monthEnd);

                await using var reader = await command.ExecuteReaderAsync();

                while (await reader.ReadAsync())
                {
                    dailyHours.Add(new
                    {
                        date = reader.GetDateTime("workDate")
                            .ToString("yyyy-MM-dd"),
                        hours = reader.GetDecimal("totalHours")
                    });
                }
            }

            // MONTHLY WORKING HOURS - LAST 6 MONTHS
            string monthlySql = @"
                SELECT
                    DATE_FORMAT(tl.log_date, '%Y-%m') AS workMonth,
                    SUM(tl.hours_worked) AS totalHours
                FROM time_logs tl"
                + filter + @"
                AND tl.log_date >= DATE_SUB(
                    CAST(DATE_FORMAT(CURDATE(), '%Y-%m-01') AS DATE),
                    INTERVAL 5 MONTH
                )
                GROUP BY DATE_FORMAT(tl.log_date, '%Y-%m')
                ORDER BY workMonth";

            var monthlyHours = new List<object>();

            await using (var command =
                new MySqlCommand(monthlySql, connection))
            {
                AddAnalyticsFilters(
                    command, employeeId, taskId, monthStart, monthEnd);

                await using var reader = await command.ExecuteReaderAsync();

                while (await reader.ReadAsync())
                {
                    monthlyHours.Add(new
                    {
                        month = reader.GetString("workMonth"),
                        hours = reader.GetDecimal("totalHours")
                    });
                }
            }

            // WORKING HOURS BY EMPLOYEE
            string employeeSql = @"
                SELECT
                    u.full_name AS employeeName,
                    SUM(tl.hours_worked) AS totalHours
                FROM time_logs tl
                INNER JOIN users u ON tl.user_id = u.user_id"
                + filter + @"
                AND u.role = 'Employee'
                GROUP BY u.user_id, u.full_name
                ORDER BY totalHours DESC"; 

            var employeeHours = new List<object>();

            await using (var command =
                new MySqlCommand(employeeSql, connection))
            {
                AddAnalyticsFilters(
                    command, employeeId, taskId, monthStart, monthEnd);

                await using var reader = await command.ExecuteReaderAsync();

                while (await reader.ReadAsync())
                {
                    employeeHours.Add(new
                    {
                        employeeName = reader.GetString("employeeName"),
                        hours = reader.GetDecimal("totalHours")
                    });
                }
            }

            // WORKING HOURS BY TASK
            string taskSql = @"
                SELECT
                    MIN(TRIM(t.task_name)) AS taskName,
                    SUM(tl.hours_worked) AS totalHours
                FROM time_logs tl
                INNER JOIN tasks t ON tl.task_id = t.task_id"
                + filter + @"
                AND t.task_name IS NOT NULL
                AND TRIM(t.task_name) <> ''
                GROUP BY LOWER(TRIM(t.task_name))
                ORDER BY totalHours DESC";

            var taskHours = new List<object>();

            await using (var command =
                new MySqlCommand(taskSql, connection))
            {
                AddAnalyticsFilters(
                    command, employeeId, taskId, monthStart, monthEnd);

                await using var reader = await command.ExecuteReaderAsync();

                while (await reader.ReadAsync())
                {
                    taskHours.Add(new
                    {
                        taskName = reader.GetString("taskName"),
                        hours = reader.GetDecimal("totalHours")
                    });
                }
            }

            // TASK ASSIGNMENT ANALYTICS
            string assignmentSql = @"
                SELECT
                    MIN(TRIM(t.task_name)) AS taskName,
                    COUNT(DISTINCT ta.user_id) AS totalEmployees
                FROM tasks t
                LEFT JOIN task_assignments ta
                    ON t.task_id = ta.task_id";

            if (employeeId.HasValue)
                assignmentSql += " AND ta.user_id = @EmployeeId";

            if (monthStart.HasValue)
            {
                assignmentSql += @"
                    AND ta.assigned_date >= @MonthStart
                    AND ta.assigned_date < @MonthEnd";
            }

            assignmentSql += @"
                WHERE t.task_name IS NOT NULL
                AND TRIM(t.task_name) <> ''";

            if (taskId.HasValue)
            {
                assignmentSql += @"
                    AND LOWER(TRIM(t.task_name)) =
                    (
                        SELECT LOWER(TRIM(task_name))
                        FROM tasks
                        WHERE task_id = @TaskId
                    )";
            }

            assignmentSql += @"
                GROUP BY LOWER(TRIM(t.task_name))
                ORDER BY taskName";

            var taskAssignmentAnalytics = new List<object>();

            await using (var command =
                new MySqlCommand(assignmentSql, connection))
            {
                AddAnalyticsFilters(
                    command, employeeId, taskId, monthStart, monthEnd);

                await using var reader = await command.ExecuteReaderAsync();

                while (await reader.ReadAsync())
                {
                    taskAssignmentAnalytics.Add(new
                    {
                        taskName = reader.GetString("taskName"),
                        totalEmployees = reader.GetInt32("totalEmployees")
                    });
                }
            }

            // EMPLOYEE DROPDOWN LIST
            const string employeeListSql = @"
                SELECT user_id, full_name
                FROM users
                WHERE role = 'Employee'
                AND is_active = 1
                ORDER BY full_name ASC";

            var employeeList = new List<object>();

            await using (var command =
                new MySqlCommand(employeeListSql, connection))
            await using (var reader = await command.ExecuteReaderAsync())
            {
                while (await reader.ReadAsync())
                {
                    employeeList.Add(new
                    {
                        employeeId = reader.GetInt32("user_id"),
                        employeeName = reader.GetString("full_name")
                    });
                }
            }

            // TASK DROPDOWN LIST
            const string taskListSql = @"
                SELECT
                    MIN(task_id) AS task_id,
                    MIN(TRIM(task_name)) AS task_name
                FROM tasks
                WHERE task_name IS NOT NULL
                AND TRIM(task_name) <> ''
                GROUP BY LOWER(TRIM(task_name))
                ORDER BY task_name ASC";

            var taskList = new List<object>();

            await using (var command =
                new MySqlCommand(taskListSql, connection))
            await using (var reader = await command.ExecuteReaderAsync())
            {
                while (await reader.ReadAsync())
                {
                    taskList.Add(new
                    {
                        taskId = reader.GetInt32("task_id"),
                        taskName = reader.GetString("task_name")
                    });
                }
            }

            return Ok(new
            {
                totalHours,
                totalEmployees,
                totalTasks,
                employeeList,
                taskList,
                dailyHours,
                monthlyHours,
                employeeHours,
                taskHours,
                taskAssignmentAnalytics
            });
        }

        // =====================================================
        // 7. MANAGER - TEAM ATTENDANCE REPORT
        // GET: api/Report/team-attendance
        // =====================================================

        [HttpGet("team-attendance")]
        [Authorize(Roles = "Manager1,Manager2")]
        public async Task<IActionResult> GetTeamAttendance()
        {
            int? managerId = GetUserId();

            if (managerId == null)
                return Unauthorized();

            await using var connection = GetConnection();
            await connection.OpenAsync();

            const string sql = @"
                SELECT
                    u.full_name,
                    a.attendance_date,
                    a.check_in,
                    a.check_out,
                    a.status
                FROM attendance a
                INNER JOIN users u
                    ON a.user_id = u.user_id
                WHERE u.manager_id = @ManagerId
                  AND u.role = 'Employee'
                ORDER BY a.attendance_date DESC, u.full_name ASC";

            await using var command = new MySqlCommand(sql, connection);

            command.Parameters.AddWithValue("@ManagerId", managerId.Value);

            await using var reader = await command.ExecuteReaderAsync();

            var attendanceRecords = new List<object>();

            while (await reader.ReadAsync())
            {
                attendanceRecords.Add(new
                {
                    fullName = reader.GetString("full_name"),

                    attendanceDate = reader.GetDateTime("attendance_date")
                        .ToString("yyyy-MM-dd"),

                    checkIn = reader.IsDBNull(reader.GetOrdinal("check_in"))
                        ? null
                        : reader.GetTimeSpan("check_in")
                            .ToString(@"hh\:mm\:ss"),

                    checkOut = reader.IsDBNull(reader.GetOrdinal("check_out"))
                        ? null
                        : reader.GetTimeSpan("check_out")
                            .ToString(@"hh\:mm\:ss"),

                    status = reader.IsDBNull(reader.GetOrdinal("status"))
                        ? "Absent"
                        : reader.GetString("status")
                });
            }

            return Ok(attendanceRecords);
        }

        // =====================================================
        // HELPER - ADD ANALYTICS FILTER PARAMETERS
        // =====================================================

        private void AddAnalyticsFilters(
            MySqlCommand command,
            int? employeeId,
            int? taskId,
            DateTime? monthStart,
            DateTime? monthEnd)
        {
            if (employeeId.HasValue)
            {
                command.Parameters.AddWithValue(
                    "@EmployeeId", employeeId.Value);
            }

            if (taskId.HasValue)
            {
                command.Parameters.AddWithValue(
                    "@TaskId", taskId.Value);
            }

            if (monthStart.HasValue && monthEnd.HasValue)
            {
                command.Parameters.AddWithValue(
                    "@MonthStart", monthStart.Value);

                command.Parameters.AddWithValue(
                    "@MonthEnd", monthEnd.Value);
            }
        }
    }
}
