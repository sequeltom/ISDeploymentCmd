using System.Data;
using System.Data.SqlClient;
using System.IO;

namespace ISDeploymentCmd
{
    /// <summary>
    /// Calls stored procedures in the SSIS catalog. Every method throws if the operation fails.
    /// </summary>
    public partial class CatalogProc
    {
        private readonly string _connectionString;
        private readonly int _timeoutSeconds;
        private readonly TextWriter _output;

        public CatalogProc(string connectionString, int timeoutSeconds, TextWriter output)
        {
            _connectionString = connectionString;
            _timeoutSeconds = timeoutSeconds;
            _output = output;
        }

        private SqlConnection OpenConnection()
        {
            var connection = new SqlConnection(_connectionString);
            try
            {
                connection.Open();
                return connection;
            }
            catch
            {
                connection.Dispose();
                throw;
            }
        }

        private SqlCommand NewCommand(SqlConnection connection, string text, CommandType type)
        {
            return new SqlCommand(text, connection) { CommandType = type, CommandTimeout = _timeoutSeconds };
        }
    }
}
