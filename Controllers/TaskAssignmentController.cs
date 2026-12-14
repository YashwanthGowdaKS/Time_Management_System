using System;
using System.IO;
using System.Collections.Generic;
using System.Linq;
using System.Security.Claims;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.Configuration;
using MySqlConnector;

namespace TimeManagementSystem.Controllers
{
    [Route("api/[controller]")]
    [ApiController]
    [Authorize]
    public class TaskAssignmentController : ControllerBase
    {
        private readonly IConfiguration _configuration;
        private readonly IWebHostEnvironment _environment;

        private const long MaxFileSize = 10 * 1024 * 1024;
        private const int MaxFileCount = 5;

        private static readonly HashSet<string> AllowedExtensions =
            new(StringComparer.OrdinalIgnoreCase)
            {
                ".pdf", ".png", ".jpg", ".jpeg",
                ".doc", ".docx", ".xls", ".xlsx", ".txt"
            };

        public TaskAssignmentController(
            IConfiguration configuration,
            IWebHostEnvironment environment)
        {
            _configuration = configuration;
            _environment = environment;
        }

        // =========================================================
        // DATABASE CONNECTION
        // =========================================================

        private MySqlConnection GetConnection()
        {
            return new MySqlConnection(
                _configuration.GetConnectionString("DefaultConnection"));
        }

        // =========================================================
        // USER DETAILS
        // =========================================================

        private int GetCurrentUserId()
        {
            string? userId =
                User.FindFirst(ClaimTypes.NameIdentifier)?.Value ??
                User.FindFirst("sub")?.Value ??
                User.FindFirst("user_id")?.Value;

            if (!int.TryParse(userId, out int id))
                throw new UnauthorizedAccessException("Invalid user ID.");

            return id;
        }

        private string GetCurrentRole()
        {
            return User.FindFirst(ClaimTypes.Role)?.Value ??
                   User.FindFirst("role")?.Value ?? "";
        }

        private string GetCurrentUserName()
        {
            return User.FindFirst(ClaimTypes.Name)?.Value ??
                   "Unknown User";
        }

        // =========================================================
        // FILE HELPERS
        // =========================================================

        private static string MakeSafeFilePart(string value)
        {
            var result = new System.Text.StringBuilder();

            foreach (char character in value.Trim())
            {
                if (char.IsLetterOrDigit(character))
                    result.Append(character);
                else if (character == ' ' ||
                         character == '-' ||
                         character == '_')
                    result.Append('_');
            }

            return result.Length == 0 ? "File" : result.ToString();
        }

        // Employee-submitted files remain in this existing folder.
        private string GetUploadDirectory()
        {
            return Path.Combine(
                _environment.ContentRootPath,
                "Uploads",
                "TaskSubmissions");
        }

        // Manager-provided reference files use a separate folder.
        private string GetManagerUploadDirectory()
        {
            return Path.Combine(
                _environment.ContentRootPath,
                "Uploads",
                "TaskAssignments",
                "ManagerAttachedFiles");
        }

        private static string GetSafeStoredPath(
            string contentRootPath,
            string relativePath,
            string expectedDirectory)
        {
            string fullPath = Path.GetFullPath(
                Path.Combine(contentRootPath, relativePath));

            string uploadRoot = Path.GetFullPath(expectedDirectory);

            string expectedPrefix =
                uploadRoot.TrimEnd(Path.DirectorySeparatorChar) +
                Path.DirectorySeparatorChar;

            if (!fullPath.StartsWith(
                    expectedPrefix,
                    StringComparison.OrdinalIgnoreCase))
            {
                throw new InvalidOperationException("Invalid file path.");
            }

            return fullPath;
        }

        private IActionResult ValidateFiles(List<IFormFile> files)
        {
            if (files.Count > MaxFileCount)
            {
                return BadRequest(new
                {
                    message = $"You can upload a maximum of {MaxFileCount} files."
                });
            }

            foreach (var file in files)
            {
                if (file == null || file.Length == 0)
                {
                    return BadRequest(new
                    {
                        message = "One of the selected files is empty."
                    });
                }

                if (file.Length > MaxFileSize)
                {
                    return BadRequest(new
                    {
                        message = "Each file must be 10 MB or smaller."
                    });
                }

                string originalName = Path.GetFileName(file.FileName);
                string extension = Path.GetExtension(originalName);

                if (!AllowedExtensions.Contains(extension))
                {
                    return BadRequest(new
                    {
                        message = $"File type '{extension}' is not allowed."
                    });
                }

                if (originalName.Length > 255)
                {
                    return BadRequest(new
                    {
                        message = "File name is too long."
                    });
                }
            }

            return null!;
        }

        // =========================================================
        // INSERT NOTIFICATION
        // =========================================================

        private async Task InsertNotificationAsync(
            MySqlConnection connection,
            MySqlTransaction transaction,
            int userId,
            string message,
            string notificationType)
        {
            const string sql = @"
                INSERT INTO notifications
                    (user_id, message, notification_type, is_read, created_at)
                VALUES
                    (@UserId, @Message, @NotificationType, 0, NOW());";

            using var command =
                new MySqlCommand(sql, connection, transaction);

            command.Parameters.AddWithValue("@UserId", userId);
            command.Parameters.AddWithValue("@Message", message);
            command.Parameters.AddWithValue("@NotificationType", notificationType);

            await command.ExecuteNonQueryAsync();
        }

        // =========================================================
        // INSERT ACTIVITY LOG
        // =========================================================

        private async Task LogActivityAsync(
            MySqlConnection connection,
            MySqlTransaction transaction,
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

            using var command =
                new MySqlCommand(sql, connection, transaction);

            command.Parameters.AddWithValue(
                "@UserId",
                userId.HasValue ? (object)userId.Value : DBNull.Value);

            command.Parameters.AddWithValue("@UserName", userName);
            command.Parameters.AddWithValue("@UserRole", userRole);
            command.Parameters.AddWithValue("@ActivityType", activityType);
            command.Parameters.AddWithValue("@Description", description);

            await command.ExecuteNonQueryAsync();
        }

        // =========================================================
        // 1. MANAGER ASSIGNS TASK WITH OPTIONAL REFERENCE FILES
        // POST: api/TaskAssignment/assign-task
        // Content-Type: multipart/form-data
        // Form fields: EmployeeId, TaskName, TaskDescription, DueDate, files
        // =========================================================

        [HttpPost("assign-task")]
        [Authorize(Roles = "Manager1,Manager2")]
        [Consumes("multipart/form-data")]
        public async Task<IActionResult> AssignTask(
            [FromForm] AssignTaskModel model,
            [FromForm] List<IFormFile>? files)
        {
            files ??= new List<IFormFile>();

            if (model == null ||
                model.EmployeeId <= 0 ||
                string.IsNullOrWhiteSpace(model.TaskName))
            {
                return BadRequest(new
                {
                    message = "Please provide valid task details."
                });
            }

            if (model.DueDate == default)
            {
                return BadRequest(new
                {
                    message = "Please provide a valid due date."
                });
            }

            if (model.TaskName.Trim().Length > 150)
            {
                return BadRequest(new
                {
                    message = "Task name cannot exceed 150 characters."
                });
            }

            if (model.TaskDescription?.Length > 5000)
            {
                return BadRequest(new
                {
                    message = "Task description cannot exceed 5000 characters."
                });
            }

            IActionResult? fileValidation = ValidateFiles(files);
            if (fileValidation != null)
                return fileValidation;

            int managerId = GetCurrentUserId();

            using var connection = GetConnection();
            await connection.OpenAsync();

            const string employeeSql = @"
                SELECT full_name
                FROM users
                WHERE user_id = @EmployeeId
                  AND manager_id = @ManagerId
                  AND role = 'Employee'
                  AND is_active = 1
                LIMIT 1;";

            string? employeeName = null;

            using (var employeeCommand =
                   new MySqlCommand(employeeSql, connection))
            {
                employeeCommand.Parameters.AddWithValue(
                    "@EmployeeId", model.EmployeeId);

                employeeCommand.Parameters.AddWithValue(
                    "@ManagerId", managerId);

                object? result =
                    await employeeCommand.ExecuteScalarAsync();

                if (result != null && result != DBNull.Value)
                    employeeName = Convert.ToString(result);
            }

            if (employeeName == null)
            {
                return BadRequest(new
                {
                    message = "This employee is not assigned to you or is inactive."
                });
            }

            string uploadDirectory = GetManagerUploadDirectory();
            var savedFilePaths = new List<string>();

            // Do not create an upload directory when no files are attached.
            if (files.Count > 0)
                Directory.CreateDirectory(uploadDirectory);

            using var transaction =
                await connection.BeginTransactionAsync();

            try
            {
                const string taskSql = @"
                    INSERT INTO tasks
                        (task_name, task_description)
                    VALUES
                        (@TaskName, @TaskDescription);";

                int taskId;

                using (var taskCommand =
                       new MySqlCommand(taskSql, connection, transaction))
                {
                    taskCommand.Parameters.AddWithValue(
                        "@TaskName", model.TaskName.Trim());

                    taskCommand.Parameters.AddWithValue(
                        "@TaskDescription",
                        string.IsNullOrWhiteSpace(model.TaskDescription)
                            ? DBNull.Value
                            : model.TaskDescription.Trim());

                    await taskCommand.ExecuteNonQueryAsync();
                    taskId = (int)taskCommand.LastInsertedId;
                }

                const string assignmentSql = @"
                    INSERT INTO task_assignments
                    (
                        user_id,
                        task_id,
                        assigned_date,
                        due_date,
                        task_status,
                        completion_date,
                        approval_status,
                        manager_remarks,
                        approved_by,
                        approved_at
                    )
                    VALUES
                    (
                        @EmployeeId,
                        @TaskId,
                        CURDATE(),
                        @DueDate,
                        'Pending',
                        NULL,
                        'Pending',
                        NULL,
                        NULL,
                        NULL
                    );";

                int assignmentId;

                using (var assignmentCommand =
                       new MySqlCommand(assignmentSql, connection, transaction))
                {
                    assignmentCommand.Parameters.AddWithValue(
                        "@EmployeeId", model.EmployeeId);

                    assignmentCommand.Parameters.AddWithValue(
                        "@TaskId", taskId);

                    assignmentCommand.Parameters.AddWithValue(
                        "@DueDate", model.DueDate.Date);

                    await assignmentCommand.ExecuteNonQueryAsync();
                    assignmentId = (int)assignmentCommand.LastInsertedId;
                }

                // Store manager attachments separately from employee submissions.
                foreach (var file in files)
                {
                    string originalFileName = Path.GetFileName(file.FileName);
                    string extension = Path.GetExtension(originalFileName);

                    string uniqueId = Guid.NewGuid().ToString("N");

                    string storedFileName =
                        $"Manager_{managerId}_Assignment_{assignmentId}_{uniqueId}{extension}";

                    string fullPath =
                        Path.Combine(uploadDirectory, storedFileName);

                    string relativePath = Path.Combine(
                        "Uploads",
                        "TaskAssignments",
                        "ManagerAttachedFiles",
                        storedFileName);

                    await using (var stream = new FileStream(
                        fullPath,
                        FileMode.CreateNew,
                        FileAccess.Write,
                        FileShare.None))
                    {
                        await file.CopyToAsync(stream);
                    }

                    savedFilePaths.Add(fullPath);

                    const string attachmentSql = @"
                        INSERT INTO task_assignment_attachments
                        (
                            assignment_id,
                            uploaded_by,
                            original_file_name,
                            stored_file_name,
                            file_path,
                            content_type,
                            file_size,
                            uploaded_at
                        )
                        VALUES
                        (
                            @AssignmentId,
                            @UploadedBy,
                            @OriginalFileName,
                            @StoredFileName,
                            @FilePath,
                            @ContentType,
                            @FileSize,
                            NOW()
                        );";

                    using var attachmentCommand =
                        new MySqlCommand(
                            attachmentSql,
                            connection,
                            transaction);

                    attachmentCommand.Parameters.AddWithValue(
                        "@AssignmentId", assignmentId);

                    attachmentCommand.Parameters.AddWithValue(
                        "@UploadedBy", managerId);

                    attachmentCommand.Parameters.AddWithValue(
                        "@OriginalFileName", originalFileName);

                    attachmentCommand.Parameters.AddWithValue(
                        "@StoredFileName", storedFileName);

                    attachmentCommand.Parameters.AddWithValue(
                        "@FilePath", relativePath);

                    attachmentCommand.Parameters.AddWithValue(
                        "@ContentType",
                        string.IsNullOrWhiteSpace(file.ContentType)
                            ? "application/octet-stream"
                            : file.ContentType);

                    attachmentCommand.Parameters.AddWithValue(
                        "@FileSize", file.Length);

                    await attachmentCommand.ExecuteNonQueryAsync();
                }

                string fileMessage = files.Count > 0
                    ? $" Reference files attached: {files.Count}."
                    : " No reference files were attached.";

                await InsertNotificationAsync(
                    connection,
                    transaction,
                    model.EmployeeId,
                    $"A new task '{model.TaskName.Trim()}' has been assigned to you.{fileMessage}",
                    "TaskAssigned");

                await InsertNotificationAsync(
                    connection,
                    transaction,
                    managerId,
                    $"Task '{model.TaskName.Trim()}' was assigned to {employeeName}.",
                    "TaskAssigned");

                await LogActivityAsync(
                    connection,
                    transaction,
                    managerId,
                    GetCurrentUserName(),
                    GetCurrentRole(),
                    "Task Assigned",
                    $"Assigned task '{model.TaskName.Trim()}' to employee '{employeeName}' with {files.Count} manager attachment(s).");

                await transaction.CommitAsync();

                return Ok(new
                {
                    message = files.Count > 0
                        ? "Task assigned successfully with reference files."
                        : "Task assigned successfully without attachments.",
                    taskId,
                    assignmentId,
                    uploadedFiles = files.Count
                });
            }
            catch
            {
                try
                {
                    await transaction.RollbackAsync();
                }
                catch
                {
                    // Preserve the original error.
                }

                foreach (string path in savedFilePaths)
                {
                    try
                    {
                        if (System.IO.File.Exists(path))
                            System.IO.File.Delete(path);
                    }
                    catch
                    {
                        // File cleanup can be retried separately.
                    }
                }

                throw;
            }
        }

        // =========================================================
        // 2. EMPLOYEE GETS ASSIGNED TASKS
        // GET: api/TaskAssignment/my-tasks
        // =========================================================

        [HttpGet("my-tasks")]
        [Authorize(Roles = "Employee")]
        public async Task<IActionResult> GetMyTasks()
        {
            int employeeId = GetCurrentUserId();

            using var connection = GetConnection();
            await connection.OpenAsync();

            const string sql = @"
                SELECT
                    ta.assignment_id,
                    ta.user_id,
                    ta.task_id,
                    t.task_name,
                    t.task_description,
                    ta.assigned_date,
                    ta.due_date,
                    ta.task_status,
                    ta.completion_date,
                    ta.approval_status,
                    ta.manager_remarks
                FROM task_assignments ta
                INNER JOIN tasks t ON ta.task_id = t.task_id
                WHERE ta.user_id = @EmployeeId
                ORDER BY ta.assignment_id DESC;";

            using var command = new MySqlCommand(sql, connection);
            command.Parameters.AddWithValue("@EmployeeId", employeeId);

            using var reader = await command.ExecuteReaderAsync();

            var tasks = new List<object>();

            while (await reader.ReadAsync())
            {
                DateTime? completionDate =
                    reader["completion_date"] == DBNull.Value
                        ? null
                        : Convert.ToDateTime(reader["completion_date"]);

                tasks.Add(new
                {
                    assignmentId = Convert.ToInt32(reader["assignment_id"]),
                    userId = Convert.ToInt32(reader["user_id"]),
                    taskId = Convert.ToInt32(reader["task_id"]),
                    taskName = Convert.ToString(reader["task_name"]),

                    taskDescription =
                        reader["task_description"] == DBNull.Value
                            ? null
                            : Convert.ToString(reader["task_description"]),

                    assignedDate =
                        reader["assigned_date"] == DBNull.Value
                            ? null
                            : Convert.ToDateTime(reader["assigned_date"])
                                .ToString("yyyy-MM-dd"),

                    dueDate =
                        reader["due_date"] == DBNull.Value
                            ? null
                            : Convert.ToDateTime(reader["due_date"])
                                .ToString("yyyy-MM-dd"),

                    taskStatus = Convert.ToString(reader["task_status"]),

                    completionDate =
                        completionDate?.ToString("yyyy-MM-dd HH:mm:ss"),

                    approvalStatus =
                        Convert.ToString(reader["approval_status"]),

                    managerRemarks =
                        reader["manager_remarks"] == DBNull.Value
                            ? null
                            : Convert.ToString(reader["manager_remarks"])
                });
            }

            return Ok(tasks);
        }

        // =========================================================
        // 3. EMPLOYEE LISTS MANAGER-PROVIDED REFERENCE FILES
        // GET: api/TaskAssignment/my-tasks/{assignmentId}/attachments
        // =========================================================

        [HttpGet("my-tasks/{assignmentId}/attachments")]
        [Authorize(Roles = "Employee")]
        public async Task<IActionResult> GetManagerTaskAttachments(
            int assignmentId)
        {
            if (assignmentId <= 0)
                return BadRequest(new { message = "Invalid assignment ID." });

            int employeeId = GetCurrentUserId();

            using var connection = GetConnection();
            await connection.OpenAsync();

            const string sql = @"
                SELECT
                    a.attachment_id,
                    a.assignment_id,
                    a.original_file_name,
                    a.content_type,
                    a.file_size,
                    a.uploaded_at
                FROM task_assignment_attachments a
                INNER JOIN task_assignments ta
                    ON a.assignment_id = ta.assignment_id
                WHERE a.assignment_id = @AssignmentId
                  AND ta.user_id = @EmployeeId
                ORDER BY a.uploaded_at DESC;";

            using var command = new MySqlCommand(sql, connection);
            command.Parameters.AddWithValue("@AssignmentId", assignmentId);
            command.Parameters.AddWithValue("@EmployeeId", employeeId);

            using var reader = await command.ExecuteReaderAsync();

            var attachments = new List<object>();

            while (await reader.ReadAsync())
            {
                attachments.Add(new
                {
                    attachmentId = Convert.ToInt32(reader["attachment_id"]),
                    assignmentId = Convert.ToInt32(reader["assignment_id"]),
                    originalFileName = Convert.ToString(reader["original_file_name"]),
                    contentType = Convert.ToString(reader["content_type"]),
                    fileSize = Convert.ToInt64(reader["file_size"]),
                    uploadedAt = Convert.ToDateTime(reader["uploaded_at"])
                        .ToString("yyyy-MM-dd HH:mm:ss")
                });
            }

            return Ok(attachments);
        }

        // =========================================================
        // 4. EMPLOYEE DOWNLOADS MANAGER-PROVIDED REFERENCE FILE
        // GET: api/TaskAssignment/my-tasks/attachments/{attachmentId}/download
        // =========================================================

        [HttpGet("my-tasks/attachments/{attachmentId}/download")]
        [Authorize(Roles = "Employee")]
        public async Task<IActionResult> DownloadManagerTaskAttachment(
            int attachmentId)
        {
            if (attachmentId <= 0)
                return BadRequest(new { message = "Invalid attachment ID." });

            int employeeId = GetCurrentUserId();

            using var connection = GetConnection();
            await connection.OpenAsync();

            const string sql = @"
                SELECT
                    a.original_file_name,
                    a.file_path,
                    a.content_type
                FROM task_assignment_attachments a
                INNER JOIN task_assignments ta
                    ON a.assignment_id = ta.assignment_id
                WHERE a.attachment_id = @AttachmentId
                  AND ta.user_id = @EmployeeId
                LIMIT 1;";

            string? originalFileName = null;
            string? relativePath = null;
            string? contentType = null;

            using (var command = new MySqlCommand(sql, connection))
            {
                command.Parameters.AddWithValue("@AttachmentId", attachmentId);
                command.Parameters.AddWithValue("@EmployeeId", employeeId);

                using var reader = await command.ExecuteReaderAsync();

                if (await reader.ReadAsync())
                {
                    originalFileName = Convert.ToString(reader["original_file_name"]);
                    relativePath = Convert.ToString(reader["file_path"]);
                    contentType = Convert.ToString(reader["content_type"]);
                }
            }

            if (string.IsNullOrWhiteSpace(relativePath))
            {
                return NotFound(new
                {
                    message = "Reference file not found for your task."
                });
            }

            string fullPath;

            try
            {
                fullPath = GetSafeStoredPath(
                    _environment.ContentRootPath,
                    relativePath,
                    GetManagerUploadDirectory());
            }
            catch
            {
                return BadRequest(new { message = "Invalid attachment path." });
            }

            if (!System.IO.File.Exists(fullPath))
            {
                return NotFound(new
                {
                    message = "The reference file could not be found on the server."
                });
            }

            return PhysicalFile(
                fullPath,
                string.IsNullOrWhiteSpace(contentType)
                    ? "application/octet-stream"
                    : contentType,
                originalFileName ?? "reference-file");
        }

        // =========================================================
        // 5. EMPLOYEE COMPLETES TASK AND OPTIONALLY UPLOADS FILES
        // PUT: api/TaskAssignment/my-tasks/{assignmentId}/complete
        // Content-Type: multipart/form-data
        // =========================================================

        [HttpPut("my-tasks/{assignmentId}/complete")]
        [Authorize(Roles = "Employee")]
        [Consumes("multipart/form-data")]
        public async Task<IActionResult> CompleteTask(
            int assignmentId,
            [FromForm] List<IFormFile>? files)
        {
            files ??= new List<IFormFile>();

            if (assignmentId <= 0)
            {
                return BadRequest(new
                {
                    message = "Invalid assignment ID."
                });
            }

            IActionResult? fileValidation = ValidateFiles(files);
            if (fileValidation != null)
                return fileValidation;

            int employeeId = GetCurrentUserId();

            using var connection = GetConnection();
            await connection.OpenAsync();

            const string selectSql = @"
                SELECT
                    ta.task_status,
                    ta.approval_status,
                    t.task_name,
                    u.full_name,
                    u.manager_id
                FROM task_assignments ta
                INNER JOIN tasks t ON ta.task_id = t.task_id
                INNER JOIN users u ON ta.user_id = u.user_id
                WHERE ta.assignment_id = @AssignmentId
                  AND ta.user_id = @EmployeeId
                LIMIT 1;";

            string? taskStatus = null;
            string? approvalStatus = null;
            string? taskName = null;
            string? employeeName = null;
            int managerId = 0;

            using (var selectCommand =
                   new MySqlCommand(selectSql, connection))
            {
                selectCommand.Parameters.AddWithValue("@AssignmentId", assignmentId);
                selectCommand.Parameters.AddWithValue("@EmployeeId", employeeId);

                using var reader = await selectCommand.ExecuteReaderAsync();

                if (await reader.ReadAsync())
                {
                    taskStatus = Convert.ToString(reader["task_status"]);
                    approvalStatus = Convert.ToString(reader["approval_status"]);
                    taskName = Convert.ToString(reader["task_name"]);
                    employeeName = Convert.ToString(reader["full_name"]);

                    managerId = reader["manager_id"] == DBNull.Value
                        ? 0
                        : Convert.ToInt32(reader["manager_id"]);
                }
            }

            if (taskName == null)
                return NotFound(new { message = "Task assignment not found." });

            if (managerId <= 0)
                return BadRequest(new { message = "No manager is assigned to this employee." });

            if (string.Equals(approvalStatus, "Approved",
                StringComparison.OrdinalIgnoreCase))
            {
                return BadRequest(new
                {
                    message = "This task has already been approved."
                });
            }

            if (string.Equals(taskStatus, "Completed",
                    StringComparison.OrdinalIgnoreCase) &&
                string.Equals(approvalStatus, "Pending",
                    StringComparison.OrdinalIgnoreCase))
            {
                return BadRequest(new
                {
                    message = "This task is already submitted and is waiting for manager approval."
                });
            }

            bool isResubmission = string.Equals(
                approvalStatus,
                "Rejected",
                StringComparison.OrdinalIgnoreCase);

            string uploadDirectory = GetUploadDirectory();

            if (files.Count > 0)
                Directory.CreateDirectory(uploadDirectory);

            var savedFilePaths = new List<string>();

            using var transaction = await connection.BeginTransactionAsync();

            try
            {
                const string updateSql = @"
                    UPDATE task_assignments
                    SET
                        task_status = 'Completed',
                        completion_date = NOW(),
                        approval_status = 'Pending',
                        approved_by = NULL,
                        approved_at = NULL
                    WHERE assignment_id = @AssignmentId
                      AND user_id = @EmployeeId;";

                using (var updateCommand =
                       new MySqlCommand(updateSql, connection, transaction))
                {
                    updateCommand.Parameters.AddWithValue("@AssignmentId", assignmentId);
                    updateCommand.Parameters.AddWithValue("@EmployeeId", employeeId);

                    int rows = await updateCommand.ExecuteNonQueryAsync();

                    if (rows == 0)
                    {
                        await transaction.RollbackAsync();
                        return NotFound(new
                        {
                            message = "Task assignment was not updated."
                        });
                    }
                }

                // Employee uploads continue to use the original task_attachments table
                // and Uploads/TaskSubmissions folder.
                foreach (var file in files)
                {
                    string extension = Path.GetExtension(Path.GetFileName(file.FileName));
                    string uniqueId = Guid.NewGuid().ToString("N")[..8];

                    string storedFileName =
                        $"{MakeSafeFilePart(employeeName ?? "Employee")}_{MakeSafeFilePart(taskName)}_{uniqueId}{extension}";

                    string fullPath = Path.Combine(uploadDirectory, storedFileName);

                    string relativePath = Path.Combine(
                        "Uploads",
                        "TaskSubmissions",
                        storedFileName);

                    await using (var stream = new FileStream(
                        fullPath,
                        FileMode.CreateNew,
                        FileAccess.Write,
                        FileShare.None))
                    {
                        await file.CopyToAsync(stream);
                    }

                    savedFilePaths.Add(fullPath);

                    const string attachmentSql = @"
                        INSERT INTO task_attachments
                        (
                            assignment_id,
                            uploaded_by,
                            original_file_name,
                            stored_file_name,
                            file_path,
                            content_type,
                            file_size,
                            uploaded_at
                        )
                        VALUES
                        (
                            @AssignmentId,
                            @UploadedBy,
                            @OriginalFileName,
                            @StoredFileName,
                            @FilePath,
                            @ContentType,
                            @FileSize,
                            NOW()
                        );";

                    using var attachmentCommand =
                        new MySqlCommand(attachmentSql, connection, transaction);

                    attachmentCommand.Parameters.AddWithValue("@AssignmentId", assignmentId);
                    attachmentCommand.Parameters.AddWithValue("@UploadedBy", employeeId);
                    attachmentCommand.Parameters.AddWithValue(
                        "@OriginalFileName", Path.GetFileName(file.FileName));
                    attachmentCommand.Parameters.AddWithValue("@StoredFileName", storedFileName);
                    attachmentCommand.Parameters.AddWithValue("@FilePath", relativePath);
                    attachmentCommand.Parameters.AddWithValue(
                        "@ContentType",
                        string.IsNullOrWhiteSpace(file.ContentType)
                            ? "application/octet-stream"
                            : file.ContentType);
                    attachmentCommand.Parameters.AddWithValue("@FileSize", file.Length);

                    await attachmentCommand.ExecuteNonQueryAsync();
                }

                string submissionMessage = files.Count > 0
                    ? $"{employeeName} submitted the task '{taskName}' with {files.Count} attachment(s) for your approval."
                    : $"{employeeName} submitted the task '{taskName}' for your approval without attachments.";

                await InsertNotificationAsync(
                    connection, transaction, managerId,
                    submissionMessage, "TaskCompleted");

                await LogActivityAsync(
                    connection,
                    transaction,
                    employeeId,
                    employeeName ?? "Employee",
                    "Employee",
                    isResubmission ? "Task Resubmitted" : "Task Completed",
                    $"Employee '{employeeName}' submitted task '{taskName}' with {files.Count} attachment(s).");

                await transaction.CommitAsync();

                return Ok(new
                {
                    message = isResubmission
                        ? "Task resubmitted successfully. Your manager has been notified."
                        : "Task submitted successfully. Your manager has been notified.",
                    assignmentId,
                    taskStatus = "Completed",
                    approvalStatus = "Pending",
                    uploadedFiles = files.Count
                });
            }
            catch
            {
                try
                {
                    await transaction.RollbackAsync();
                }
                catch
                {
                    // Preserve the original error.
                }

                foreach (string path in savedFilePaths)
                {
                    try
                    {
                        if (System.IO.File.Exists(path))
                            System.IO.File.Delete(path);
                    }
                    catch
                    {
                        // File cleanup can be retried separately.
                    }
                }

                throw;
            }
        }

        // =========================================================
        // 6. MANAGER GETS ALL SUBMISSIONS
        // GET: api/TaskAssignment/manager/approvals
        // =========================================================

        [HttpGet("manager/approvals")]
        [Authorize(Roles = "Manager1,Manager2")]
        public async Task<IActionResult> GetManagerApprovals()
        {
            int managerId = GetCurrentUserId();

            using var connection = GetConnection();
            await connection.OpenAsync();

            const string sql = @"
                SELECT
                    ta.assignment_id,
                    ta.user_id,
                    ta.task_id,
                    u.full_name AS employee_name,
                    u.email AS employee_email,
                    t.task_name,
                    t.task_description,
                    ta.assigned_date,
                    ta.due_date,
                    ta.completion_date,
                    ta.task_status,
                    ta.approval_status,
                    ta.manager_remarks
                FROM task_assignments ta
                INNER JOIN users u ON ta.user_id = u.user_id
                INNER JOIN tasks t ON ta.task_id = t.task_id
                WHERE u.manager_id = @ManagerId
                  AND u.role = 'Employee'
                  AND (
                        ta.task_status = 'Completed'
                        OR ta.approval_status IN ('Approved', 'Rejected')
                      )
                ORDER BY ta.assignment_id DESC;";

            using var command = new MySqlCommand(sql, connection);
            command.Parameters.AddWithValue("@ManagerId", managerId);

            using var reader = await command.ExecuteReaderAsync();

            var approvals = new List<object>();

            while (await reader.ReadAsync())
            {
                DateTime? assignedDate =
                    reader["assigned_date"] == DBNull.Value
                        ? null
                        : Convert.ToDateTime(reader["assigned_date"]);

                DateTime? dueDate =
                    reader["due_date"] == DBNull.Value
                        ? null
                        : Convert.ToDateTime(reader["due_date"]);

                DateTime? completionDate =
                    reader["completion_date"] == DBNull.Value
                        ? null
                        : Convert.ToDateTime(reader["completion_date"]);

                approvals.Add(new
                {
                    assignmentId = Convert.ToInt32(reader["assignment_id"]),
                    userId = Convert.ToInt32(reader["user_id"]),
                    taskId = Convert.ToInt32(reader["task_id"]),
                    employeeName = Convert.ToString(reader["employee_name"]),
                    employeeEmail = Convert.ToString(reader["employee_email"]),
                    taskName = Convert.ToString(reader["task_name"]),
                    taskDescription = reader["task_description"] == DBNull.Value
                        ? null
                        : Convert.ToString(reader["task_description"]),
                    assignedDate = assignedDate?.ToString("yyyy-MM-dd"),
                    dueDate = dueDate?.ToString("yyyy-MM-dd"),
                    completionDate = completionDate?.ToString("yyyy-MM-dd HH:mm:ss"),
                    taskStatus = Convert.ToString(reader["task_status"]),
                    approvalStatus = Convert.ToString(reader["approval_status"]),
                    managerRemarks = reader["manager_remarks"] == DBNull.Value
                        ? null
                        : Convert.ToString(reader["manager_remarks"])
                });
            }

            return Ok(approvals);
        }

        // =========================================================
        // 7. MANAGER GETS EMPLOYEE-SUBMITTED ATTACHMENTS
        // Existing task_attachments table and routes are preserved.
        // =========================================================

        [HttpGet("manager/approvals/{assignmentId}/attachments")]
        [Authorize(Roles = "Manager1,Manager2")]
        public async Task<IActionResult> GetTaskAttachments(int assignmentId)
        {
            if (assignmentId <= 0)
                return BadRequest(new { message = "Invalid assignment ID." });

            int managerId = GetCurrentUserId();

            using var connection = GetConnection();
            await connection.OpenAsync();

            const string sql = @"
                SELECT
                    a.attachment_id,
                    a.assignment_id,
                    a.original_file_name,
                    a.stored_file_name,
                    a.content_type,
                    a.file_size,
                    a.uploaded_at
                FROM task_attachments a
                INNER JOIN task_assignments ta
                    ON a.assignment_id = ta.assignment_id
                INNER JOIN users u
                    ON ta.user_id = u.user_id
                WHERE a.assignment_id = @AssignmentId
                  AND u.manager_id = @ManagerId
                  AND u.role = 'Employee'
                ORDER BY a.uploaded_at DESC;";

            using var command = new MySqlCommand(sql, connection);
            command.Parameters.AddWithValue("@AssignmentId", assignmentId);
            command.Parameters.AddWithValue("@ManagerId", managerId);

            using var reader = await command.ExecuteReaderAsync();

            var attachments = new List<object>();

            while (await reader.ReadAsync())
            {
                attachments.Add(new
                {
                    attachmentId = Convert.ToInt32(reader["attachment_id"]),
                    assignmentId = Convert.ToInt32(reader["assignment_id"]),
                    originalFileName = Convert.ToString(reader["original_file_name"]),
                    storedFileName = Convert.ToString(reader["stored_file_name"]),
                    contentType = Convert.ToString(reader["content_type"]),
                    fileSize = Convert.ToInt64(reader["file_size"]),
                    uploadedAt = Convert.ToDateTime(reader["uploaded_at"])
                        .ToString("yyyy-MM-dd HH:mm:ss")
                });
            }

            return Ok(attachments);
        }

        // =========================================================
        // 8. MANAGER DOWNLOADS EMPLOYEE-SUBMITTED ATTACHMENT
        // =========================================================

        [HttpGet("manager/attachments/{attachmentId}/download")]
        [Authorize(Roles = "Manager1,Manager2")]
        public async Task<IActionResult> DownloadAttachment(int attachmentId)
        {
            if (attachmentId <= 0)
                return BadRequest(new { message = "Invalid attachment ID." });

            int managerId = GetCurrentUserId();

            using var connection = GetConnection();
            await connection.OpenAsync();

            const string sql = @"
                SELECT
                    a.original_file_name,
                    a.file_path,
                    a.content_type
                FROM task_attachments a
                INNER JOIN task_assignments ta
                    ON a.assignment_id = ta.assignment_id
                INNER JOIN users u
                    ON ta.user_id = u.user_id
                WHERE a.attachment_id = @AttachmentId
                  AND u.manager_id = @ManagerId
                  AND u.role = 'Employee'
                LIMIT 1;";

            string? originalFileName = null;
            string? relativePath = null;
            string? contentType = null;

            using (var command = new MySqlCommand(sql, connection))
            {
                command.Parameters.AddWithValue("@AttachmentId", attachmentId);
                command.Parameters.AddWithValue("@ManagerId", managerId);

                using var reader = await command.ExecuteReaderAsync();

                if (await reader.ReadAsync())
                {
                    originalFileName = Convert.ToString(reader["original_file_name"]);
                    relativePath = Convert.ToString(reader["file_path"]);
                    contentType = Convert.ToString(reader["content_type"]);
                }
            }

            if (string.IsNullOrWhiteSpace(relativePath))
            {
                return NotFound(new
                {
                    message = "Attachment not found or it does not belong to your team."
                });
            }

            string fullPath;

            try
            {
                fullPath = GetSafeStoredPath(
                    _environment.ContentRootPath,
                    relativePath,
                    GetUploadDirectory());
            }
            catch
            {
                return BadRequest(new { message = "Invalid attachment path." });
            }

            if (!System.IO.File.Exists(fullPath))
            {
                return NotFound(new
                {
                    message = "The attachment file could not be found on the server."
                });
            }

            return PhysicalFile(
                fullPath,
                string.IsNullOrWhiteSpace(contentType)
                    ? "application/octet-stream"
                    : contentType,
                originalFileName ?? "attachment");
        }

        // =========================================================
        // 9. MANAGER APPROVES OR REJECTS TASK
        // =========================================================

        [HttpPut("manager/approvals/{assignmentId}")]
        [Authorize(Roles = "Manager1,Manager2")]
        public async Task<IActionResult> UpdateApproval(
            int assignmentId,
            [FromBody] ApprovalRequest model)
        {
            if (assignmentId <= 0)
                return BadRequest(new { message = "Invalid assignment ID." });

            if (model == null || string.IsNullOrWhiteSpace(model.ApprovalStatus))
                return BadRequest(new { message = "Approval status is required." });

            string newStatus = model.ApprovalStatus.Trim();

            bool isApproved = newStatus.Equals(
                "Approved", StringComparison.OrdinalIgnoreCase);

            bool isRejected = newStatus.Equals(
                "Rejected", StringComparison.OrdinalIgnoreCase);

            if (!isApproved && !isRejected)
            {
                return BadRequest(new
                {
                    message = "Approval status must be Approved or Rejected."
                });
            }

            if (isRejected && string.IsNullOrWhiteSpace(model.ManagerRemarks))
            {
                return BadRequest(new
                {
                    message = "Please enter a reason before rejecting the task."
                });
            }

            if (model.ManagerRemarks?.Length > 500)
            {
                return BadRequest(new
                {
                    message = "Manager remarks cannot exceed 500 characters."
                });
            }

            int managerId = GetCurrentUserId();

            using var connection = GetConnection();
            await connection.OpenAsync();

            const string selectSql = @"
                SELECT
                    ta.user_id,
                    ta.task_status,
                    ta.approval_status,
                    t.task_name,
                    u.full_name
                FROM task_assignments ta
                INNER JOIN tasks t ON ta.task_id = t.task_id
                INNER JOIN users u ON ta.user_id = u.user_id
                WHERE ta.assignment_id = @AssignmentId
                  AND u.manager_id = @ManagerId
                  AND u.role = 'Employee'
                LIMIT 1;";

            int employeeId = 0;
            string? taskStatus = null;
            string? currentApprovalStatus = null;
            string? taskName = null;
            string? employeeName = null;

            using (var selectCommand = new MySqlCommand(selectSql, connection))
            {
                selectCommand.Parameters.AddWithValue("@AssignmentId", assignmentId);
                selectCommand.Parameters.AddWithValue("@ManagerId", managerId);

                using var reader = await selectCommand.ExecuteReaderAsync();

                if (await reader.ReadAsync())
                {
                    employeeId = Convert.ToInt32(reader["user_id"]);
                    taskStatus = Convert.ToString(reader["task_status"]);
                    currentApprovalStatus = Convert.ToString(reader["approval_status"]);
                    taskName = Convert.ToString(reader["task_name"]);
                    employeeName = Convert.ToString(reader["full_name"]);
                }
            }

            if (employeeId == 0)
            {
                return NotFound(new
                {
                    message = "Task assignment not found or it does not belong to your team."
                });
            }

            if (!string.Equals(taskStatus, "Completed", StringComparison.OrdinalIgnoreCase) ||
                !string.Equals(currentApprovalStatus, "Pending", StringComparison.OrdinalIgnoreCase))
            {
                return BadRequest(new
                {
                    message = "This submission is no longer waiting for approval."
                });
            }

            using var transaction = await connection.BeginTransactionAsync();

            try
            {
                string remarks = string.IsNullOrWhiteSpace(model.ManagerRemarks)
                    ? ""
                    : model.ManagerRemarks.Trim();

                if (isApproved)
                {
                    const string approveSql = @"
                        UPDATE task_assignments
                        SET
                            approval_status = 'Approved',
                            manager_remarks = @Remarks,
                            approved_by = @ManagerId,
                            approved_at = NOW(),
                            task_status = 'Completed'
                        WHERE assignment_id = @AssignmentId
                          AND task_status = 'Completed'
                          AND approval_status = 'Pending';";

                    using (var approveCommand =
                           new MySqlCommand(approveSql, connection, transaction))
                    {
                        approveCommand.Parameters.AddWithValue(
                            "@Remarks",
                            string.IsNullOrWhiteSpace(remarks)
                                ? DBNull.Value
                                : remarks);
                        approveCommand.Parameters.AddWithValue("@ManagerId", managerId);
                        approveCommand.Parameters.AddWithValue("@AssignmentId", assignmentId);

                        int rows = await approveCommand.ExecuteNonQueryAsync();

                        if (rows == 0)
                        {
                            await transaction.RollbackAsync();
                            return BadRequest(new
                            {
                                message = "This task has already been reviewed."
                            });
                        }
                    }

                    await InsertNotificationAsync(
                        connection, transaction, employeeId,
                        $"Your task '{taskName}' has been approved by your manager.",
                        "TaskApproved");

                    await LogActivityAsync(
                        connection, transaction, managerId,
                        GetCurrentUserName(), GetCurrentRole(),
                        "Approved",
                        $"Manager approved task '{taskName}' submitted by '{employeeName}'.");
                }
                else
                {
                    const string rejectSql = @"
                        UPDATE task_assignments
                        SET
                            task_status = 'Pending',
                            approval_status = 'Rejected',
                            completion_date = NULL,
                            manager_remarks = @Remarks,
                            approved_by = @ManagerId,
                            approved_at = NOW()
                        WHERE assignment_id = @AssignmentId
                          AND task_status = 'Completed'
                          AND approval_status = 'Pending';";

                    using (var rejectCommand =
                           new MySqlCommand(rejectSql, connection, transaction))
                    {
                        rejectCommand.Parameters.AddWithValue("@Remarks", remarks);
                        rejectCommand.Parameters.AddWithValue("@ManagerId", managerId);
                        rejectCommand.Parameters.AddWithValue("@AssignmentId", assignmentId);

                        int rows = await rejectCommand.ExecuteNonQueryAsync();

                        if (rows == 0)
                        {
                            await transaction.RollbackAsync();
                            return BadRequest(new
                            {
                                message = "This task has already been reviewed."
                            });
                        }
                    }

                    await InsertNotificationAsync(
                        connection, transaction, employeeId,
                        $"Your task '{taskName}' was rejected by your manager. Reason: {remarks}. Please make the corrections and resubmit it.",
                        "TaskRejected");

                    await LogActivityAsync(
                        connection, transaction, managerId,
                        GetCurrentUserName(), GetCurrentRole(),
                        "Rejected",
                        $"Manager rejected task '{taskName}' submitted by '{employeeName}'. Reason: {remarks}");
                }

                await transaction.CommitAsync();

                return Ok(new
                {
                    message = isApproved
                        ? "Task approved successfully."
                        : "Task rejected successfully.",
                    assignmentId,
                    approvalStatus = newStatus
                });
            }
            catch
            {
                try
                {
                    await transaction.RollbackAsync();
                }
                catch
                {
                    // Preserve the original error.
                }

                throw;
            }
        }

        // =========================================================
        // 10. GET NOTIFICATIONS
        // =========================================================

        [HttpGet("notifications")]
        public async Task<IActionResult> GetNotifications()
        {
            int userId = GetCurrentUserId();
            string role = GetCurrentRole();

            using var connection = GetConnection();
            await connection.OpenAsync();

            const string sql = @"
                SELECT
                    notification_id,
                    user_id,
                    message,
                    notification_type,
                    is_read,
                    created_at
                FROM notifications
                WHERE user_id = @UserId
                ORDER BY created_at DESC, notification_id DESC;";

            using var command = new MySqlCommand(sql, connection);
            command.Parameters.AddWithValue("@UserId", userId);

            using var reader = await command.ExecuteReaderAsync();

            var notifications = new List<object>();

            while (await reader.ReadAsync())
            {
                string type = Convert.ToString(reader["notification_type"]) ?? "";
                string actionUrl = "";

                bool isManager =
                    role.Equals("Manager1", StringComparison.OrdinalIgnoreCase) ||
                    role.Equals("Manager2", StringComparison.OrdinalIgnoreCase);

                if (isManager)
                {
                    if (type.Equals("TaskCompleted", StringComparison.OrdinalIgnoreCase) ||
                        type.Equals("TaskResubmitted", StringComparison.OrdinalIgnoreCase) ||
                        type.Equals("TaskCompletion", StringComparison.OrdinalIgnoreCase) ||
                        type.Equals("TaskResubmission", StringComparison.OrdinalIgnoreCase))
                    {
                        actionUrl =
                            role.Equals("Manager1", StringComparison.OrdinalIgnoreCase)
                                ? "/manager1/approvals.html"
                                : "/manager2/approvals.html";
                    }
                }
                else if (role.Equals("Employee", StringComparison.OrdinalIgnoreCase))
                {
                    if (type.Equals("TaskRejected", StringComparison.OrdinalIgnoreCase) ||
                        type.Equals("TaskApproved", StringComparison.OrdinalIgnoreCase) ||
                        type.Equals("TaskAssigned", StringComparison.OrdinalIgnoreCase))
                    {
                        actionUrl = "/employee/my-tasks.html";
                    }
                }

                notifications.Add(new
                {
                    notificationId = Convert.ToInt32(reader["notification_id"]),
                    userId = Convert.ToInt32(reader["user_id"]),
                    message = Convert.ToString(reader["message"]),
                    notificationType = type,
                    isRead = Convert.ToInt32(reader["is_read"]) == 1,
                    createdAt = reader["created_at"] == DBNull.Value
                        ? null
                        : Convert.ToDateTime(reader["created_at"])
                            .ToString("yyyy-MM-dd HH:mm:ss"),
                    actionUrl
                });
            }

            return Ok(notifications);
        }

        // =========================================================
        // 11. GET UNREAD NOTIFICATION COUNT
        // =========================================================

        [HttpGet("unread-count")]
        public async Task<IActionResult> GetUnreadCount()
        {
            int userId = GetCurrentUserId();

            using var connection = GetConnection();
            await connection.OpenAsync();

            const string sql = @"
                SELECT COUNT(*)
                FROM notifications
                WHERE user_id = @UserId
                  AND is_read = 0;";

            using var command = new MySqlCommand(sql, connection);
            command.Parameters.AddWithValue("@UserId", userId);

            int count = Convert.ToInt32(await command.ExecuteScalarAsync());

            return Ok(new { unreadCount = count });
        }

        // =========================================================
        // 12. MARK NOTIFICATION AS READ
        // =========================================================

        [HttpPut("notifications/{notificationId}/read")]
        public async Task<IActionResult> MarkNotificationRead(int notificationId)
        {
            return await SetNotificationReadStatus(notificationId, true);
        }

        // =========================================================
        // 13. MARK NOTIFICATION AS UNREAD
        // =========================================================

        [HttpPut("notifications/{notificationId}/unread")]
        public async Task<IActionResult> MarkNotificationUnread(int notificationId)
        {
            return await SetNotificationReadStatus(notificationId, false);
        }

        private async Task<IActionResult> SetNotificationReadStatus(
            int notificationId,
            bool isRead)
        {
            int userId = GetCurrentUserId();

            using var connection = GetConnection();
            await connection.OpenAsync();

            const string sql = @"
                UPDATE notifications
                SET is_read = @IsRead
                WHERE notification_id = @NotificationId
                  AND user_id = @UserId;";

            using var command = new MySqlCommand(sql, connection);
            command.Parameters.AddWithValue("@IsRead", isRead ? 1 : 0);
            command.Parameters.AddWithValue("@NotificationId", notificationId);
            command.Parameters.AddWithValue("@UserId", userId);

            int rows = await command.ExecuteNonQueryAsync();

            if (rows == 0)
                return NotFound(new { message = "Notification not found." });

            return Ok(new
            {
                message = isRead
                    ? "Notification marked as read."
                    : "Notification marked as unread."
            });
        }

        // =========================================================
        // 14. DELETE NOTIFICATION
        // =========================================================

        [HttpDelete("notifications/{notificationId}")]
        public async Task<IActionResult> DeleteNotification(int notificationId)
        {
            int userId = GetCurrentUserId();

            using var connection = GetConnection();
            await connection.OpenAsync();

            const string sql = @"
                DELETE FROM notifications
                WHERE notification_id = @NotificationId
                  AND user_id = @UserId;";

            using var command = new MySqlCommand(sql, connection);
            command.Parameters.AddWithValue("@NotificationId", notificationId);
            command.Parameters.AddWithValue("@UserId", userId);

            int rows = await command.ExecuteNonQueryAsync();

            if (rows == 0)
                return NotFound(new { message = "Notification not found." });

            return Ok(new { message = "Notification deleted successfully." });
        }
    }

    // =============================================================
    // REQUEST MODELS
    // =============================================================

    public class AssignTaskModel
    {
        public int EmployeeId { get; set; }
        public string TaskName { get; set; } = "";
        public string? TaskDescription { get; set; }
        public DateTime DueDate { get; set; }
    }

    public class ApprovalRequest
    {
        public string ApprovalStatus { get; set; } = "";
        public string? ManagerRemarks { get; set; }
    }
}
