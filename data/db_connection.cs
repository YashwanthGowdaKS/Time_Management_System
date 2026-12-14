
using MySqlConnector;

namespace TimeManagementSystem.Data
{
    public class DbConnection
    {
        private readonly IConfiguration _configuration;

        public DbConnection(IConfiguration configuration)
        {
            _configuration = configuration;
        }

        public MySqlConnection CreateConnection()
        {
            string connectionString =
                _configuration.GetConnectionString("DefaultConnection")
                ?? throw new InvalidOperationException(
                    "MySQL connection string is missing.");

            return new MySqlConnection(connectionString);
        }
    }
}
