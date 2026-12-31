using System;
using System.Data;
using System.Data.SqlClient;
using System.Globalization;
using System.Text.RegularExpressions;

namespace ISDeploymentCmd
{
    public partial class CatalogProc
    {
        // "Failed to deploy project. For more information, query the operation_messages view
        // for the operation identifier '%I64d'."
        private const int DeployFailedSeeOperation = 27203;

        /// <summary>
        /// Deploys a project, creating its folder first if needed.
        /// </summary>
        public void DeployProject(string folderName, string projectName, byte[] projectStream)
        {
            using (var connection = OpenConnection())
            {
                EnsureFolder(connection, folderName);

                using (var cmd = NewCommand(connection, "catalog.deploy_project", CommandType.StoredProcedure))
                {
                    cmd.Parameters.Add("@folder_name", SqlDbType.NVarChar).Value = folderName;
                    cmd.Parameters.Add("@project_name", SqlDbType.NVarChar).Value = projectName;
                    cmd.Parameters.Add("@project_stream", SqlDbType.VarBinary, -1).Value = projectStream;
                    cmd.Parameters.Add("@operation_id", SqlDbType.BigInt).Direction = ParameterDirection.Output;
                    var returnCode = cmd.Parameters.Add("@return_code", SqlDbType.Int);
                    returnCode.Direction = ParameterDirection.ReturnValue;

                    try
                    {
                        cmd.ExecuteNonQuery();
                    }
                    catch (SqlException ex)
                    {
                        WriteOperationMessages(connection, ex);
                        throw;
                    }

                    if ((int) returnCode.Value != 0)
                        throw new InvalidOperationException("catalog.deploy_project returned " + returnCode.Value + ".");
                }
            }
        }

        /// <summary>
        /// Prints why a deployment failed. Output parameters aren't set when a procedure raises an error,
        /// so the operation identifier has to come from the message.
        /// </summary>
        private void WriteOperationMessages(SqlConnection connection, SqlException deployError)
        {
            foreach (SqlError error in deployError.Errors)
            {
                if (error.Number != DeployFailedSeeOperation)
                    continue;

                var match = Regex.Match(error.Message, @"[0-9]+", RegexOptions.RightToLeft);
                long operationId;
                if (!long.TryParse(match.Value, NumberStyles.None, CultureInfo.InvariantCulture, out operationId))
                    continue;

                try
                {
                    WriteOperationMessages(connection, operationId);
                }
                catch (Exception ex)
                {
                    // Don't let this hide the deployment error
                    if (!(ex is SqlException) && !(ex is InvalidOperationException))
                        throw;
                    _output.WriteLine("Could not read the messages for operation {0}: {1}", operationId, ex.Message);
                }
                return;
            }
        }

        private void WriteOperationMessages(SqlConnection connection, long operationId)
        {
            // 110 is a warning, 120 an error, 130 a failed task
            using (var cmd = NewCommand(connection,
                @"SELECT message_type, message FROM catalog.operation_messages
                  WHERE operation_id = @operation_id AND message_type IN (110, 120, 130)
                  ORDER BY operation_message_id", CommandType.Text))
            {
                cmd.Parameters.Add("@operation_id", SqlDbType.BigInt).Value = operationId;
                using (var reader = cmd.ExecuteReader())
                {
                    while (reader.Read())
                    {
                        var label = Convert.ToInt32(reader[0]) == 110 ? "Warning" : "Error";
                        _output.WriteLine("{0}: {1}", label, reader[1]);
                    }
                }
            }
        }
    }
}
