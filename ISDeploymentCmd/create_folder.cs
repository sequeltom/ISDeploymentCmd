using System;
using System.Data;
using System.Data.SqlClient;

namespace ISDeploymentCmd
{
    public partial class CatalogProc
    {
        // "The folder already exists or you have not been granted the appropriate permissions to create it."
        private const int FolderExistsOrNoPermission = 27190;

        /// <summary>
        /// Creates a folder in the catalog. A folder that already exists counts as success.
        /// </summary>
        public void CreateFolder(string folderName)
        {
            using (var connection = OpenConnection())
            {
                if (!EnsureFolder(connection, folderName))
                    _output.WriteLine("Folder already exists.");
            }
        }

        /// <summary>
        /// Creates the folder unless it exists. Looking first means a login that can deploy to an existing
        /// folder doesn't need permission to create one. catalog.folders only lists folders the login can
        /// read, but deploy_project needs that permission too.
        /// </summary>
        /// <returns>False if the folder already existed.</returns>
        private bool EnsureFolder(SqlConnection connection, string folderName)
        {
            if (FolderIsVisible(connection, folderName))
                return false;

            try
            {
                ExecuteCreateFolder(connection, folderName);
                return true;
            }
            catch (SqlException ex)
            {
                // Only a success if someone else created the folder since we looked
                if (ex.Number != FolderExistsOrNoPermission || !FolderIsVisible(connection, folderName))
                    throw;
                return false;
            }
        }

        private bool FolderIsVisible(SqlConnection connection, string folderName)
        {
            using (var cmd = NewCommand(connection,
                "SELECT COUNT(*) FROM catalog.folders WHERE name = @folder_name", CommandType.Text))
            {
                cmd.Parameters.Add("@folder_name", SqlDbType.NVarChar).Value = folderName;
                return Convert.ToInt32(cmd.ExecuteScalar()) > 0;
            }
        }

        private void ExecuteCreateFolder(SqlConnection connection, string folderName)
        {
            using (var cmd = NewCommand(connection, "catalog.create_folder", CommandType.StoredProcedure))
            {
                cmd.Parameters.Add("@folder_name", SqlDbType.NVarChar).Value = folderName;
                cmd.Parameters.Add("@folder_id", SqlDbType.BigInt).Direction = ParameterDirection.Output;
                cmd.ExecuteNonQuery();
            }
        }
    }
}
