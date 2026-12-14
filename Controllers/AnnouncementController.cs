
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using MySqlConnector;
using System.Security.Claims;

namespace TimeManagementSystem.Controllers
{
    [ApiController]
    [Route("api/[controller]")]
    [Authorize]
    public class AnnouncementController : ControllerBase
    {
        private readonly IConfiguration _configuration;

        public AnnouncementController(IConfiguration configuration)
        {
            _configuration = configuration;
        }

        private MySqlConnection GetConnection()
        {
            return new MySqlConnection(
                _configuration.GetConnectionString("DefaultConnection"));
        }

        private int GetCurrentUserId()
        {
            string? value =
                User.FindFirst(ClaimTypes.NameIdentifier)?.Value;

            if (!int.TryParse(value, out int id))
                throw new UnauthorizedAccessException("Invalid user ID.");

            return id;
        }

        // ==========================================
        // 1. ADMIN CREATES ANNOUNCEMENT
        // POST: api/Announcement
        // ==========================================

        [HttpPost]
        [Authorize(Roles = "Admin")]
        public async Task<IActionResult> CreateAnnouncement(
            [FromBody] AnnouncementRequest model)
        {
            if (model == null ||
                string.IsNullOrWhiteSpace(model.Title) ||
                string.IsNullOrWhiteSpace(model.Message))
            {
                return BadRequest(new
                {
                    message = "Title and message are required."
                });
            }

            string audience = model.Audience.Trim();
            string priority = model.Priority.Trim();

            if (!new[] { "Everyone", "Employees", "Managers" }
                .Contains(audience, StringComparer.OrdinalIgnoreCase))
            {
                return BadRequest(new
                {
                    message = "Invalid audience."
                });
            }

            if (!new[] { "Normal", "Important" }
                .Contains(priority, StringComparer.OrdinalIgnoreCase))
            {
                return BadRequest(new
                {
                    message = "Priority must be Normal or Important."
                });
            }

            audience = new[] { "Everyone", "Employees", "Managers" }
                .First(x => x.Equals(audience, StringComparison.OrdinalIgnoreCase));

            priority = new[] { "Normal", "Important" }
                .First(x => x.Equals(priority, StringComparison.OrdinalIgnoreCase));

            int adminId = GetCurrentUserId();

            using var connection = GetConnection();
            await connection.OpenAsync();

            using var transaction = await connection.BeginTransactionAsync();

            try
            {
                const string insertAnnouncementSql = @"
                    INSERT INTO announcements
                    (
                        title,
                        message,
                        audience,
                        priority,
                        created_by,
                        created_at
                    )
                    VALUES
                    (
                        @Title,
                        @Message,
                        @Audience,
                        @Priority,
                        @CreatedBy,
                        NOW()
                    );";

                int announcementId;

                using (var command = new MySqlCommand(
                    insertAnnouncementSql, connection, transaction))
                {
                    command.Parameters.AddWithValue(
                        "@Title", model.Title.Trim());

                    command.Parameters.AddWithValue(
                        "@Message", model.Message.Trim());

                    command.Parameters.AddWithValue(
                        "@Audience", audience);

                    command.Parameters.AddWithValue(
                        "@Priority", priority);

                    command.Parameters.AddWithValue(
                        "@CreatedBy", adminId);

                    await command.ExecuteNonQueryAsync();

                    announcementId = (int)command.LastInsertedId;
                }

                string recipientCondition = audience switch
                {
                    "Employees" => "role = 'Employee'",
                    "Managers" => "role IN ('Manager1', 'Manager2')",
                    _ => "role IN ('Employee', 'Manager1', 'Manager2')"
                };

                string notificationMessage =
                    $"{(priority == "Important" ? "IMPORTANT ANNOUNCEMENT: " : "COMPANY ANNOUNCEMENT: ")}" +
                    $"{model.Title.Trim()} - {model.Message.Trim()}";

                string notificationSql = $@"
                    INSERT INTO notifications
                    (
                        user_id,
                        message,
                        notification_type,
                        is_read,
                        created_at
                    )
                    SELECT
                        user_id,
                        @NotificationMessage,
                        'Announcement',
                        0,
                        NOW()
                    FROM users
                    WHERE is_active = 1
                      AND {recipientCondition};";

                int notifiedUsers;

                using (var notificationCommand = new MySqlCommand(
                    notificationSql, connection, transaction))
                {
                    notificationCommand.Parameters.AddWithValue(
                        "@NotificationMessage", notificationMessage);

                    notifiedUsers =
                        await notificationCommand.ExecuteNonQueryAsync();
                }

                await transaction.CommitAsync();

                return Ok(new
                {
                    message = "Announcement published successfully.",
                    announcementId,
                    audience,
                    priority,
                    notifiedUsers
                });
            }
            catch
            {
                await transaction.RollbackAsync();
                throw;
            }
        }

        // ==========================================
        // 2. ADMIN VIEWS ALL ANNOUNCEMENTS
        // GET: api/Announcement
        // ==========================================

        [HttpGet]
        [Authorize(Roles = "Admin")]
        public async Task<IActionResult> GetAnnouncements()
        {
            using var connection = GetConnection();
            await connection.OpenAsync();

            const string sql = @"
                SELECT
                    announcement_id,
                    title,
                    message,
                    audience,
                    priority,
                    created_by,
                    created_at,
                    updated_at
                FROM announcements
                ORDER BY created_at DESC, announcement_id DESC;";

            using var command = new MySqlCommand(sql, connection);
            using var reader = await command.ExecuteReaderAsync();

            var announcements = new List<object>();

            while (await reader.ReadAsync())
            {
                announcements.Add(new
                {
                    announcementId =
                        Convert.ToInt32(reader["announcement_id"]),

                    title = Convert.ToString(reader["title"]),
                    message = Convert.ToString(reader["message"]),
                    audience = Convert.ToString(reader["audience"]),
                    priority = Convert.ToString(reader["priority"]),

                    createdAt = Convert.ToDateTime(reader["created_at"])
                        .ToString("yyyy-MM-dd HH:mm:ss"),

                    updatedAt = Convert.ToDateTime(reader["updated_at"])
                        .ToString("yyyy-MM-dd HH:mm:ss")
                });
            }

            return Ok(announcements);
        }

        // ==========================================
        // 3. ADMIN DELETES ANNOUNCEMENT
        // DELETE: api/Announcement/{id}
        // ==========================================

        [HttpDelete("{id}")]
        [Authorize(Roles = "Admin")]
        public async Task<IActionResult> DeleteAnnouncement(int id)
        {
            if (id <= 0)
            {
                return BadRequest(new
                {
                    message = "Invalid announcement ID."
                });
            }

            using var connection = GetConnection();
            await connection.OpenAsync();

            const string sql = @"
                DELETE FROM announcements
                WHERE announcement_id = @Id;";

            using var command = new MySqlCommand(sql, connection);
            command.Parameters.AddWithValue("@Id", id);

            int rows = await command.ExecuteNonQueryAsync();

            if (rows == 0)
            {
                return NotFound(new
                {
                    message = "Announcement not found."
                });
            }

            return Ok(new
            {
                message = "Announcement deleted successfully."
            });
        }
    }

    public class AnnouncementRequest
    {
        public string Title { get; set; } = "";
        public string Message { get; set; } = "";
        public string Audience { get; set; } = "Everyone";
        public string Priority { get; set; } = "Normal";
    }
}
