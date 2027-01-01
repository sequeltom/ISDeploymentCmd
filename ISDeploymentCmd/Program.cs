using System;
using System.Data.SqlClient;
using System.Diagnostics;
using System.IO;
using System.Linq;

namespace ISDeploymentCmd
{
    public static class Program
    {
        public const int ExitSuccess = 0;
        public const int ExitFailed = 1;
        public const int ExitInvalidArguments = 2;

        private const int SqlTimeoutError = -2;

        // Windows error codes for a certificate that is untrusted, for another name, or expired
        private static readonly int[] CertificateErrors = { -2146893019, -2146893022, -2146893016 };

        public static int Main(string[] args)
        {
            var exitCode = Run(args, Console.Out);

            if (Debugger.IsAttached)
                Console.ReadKey();

            return exitCode;
        }

        private static int Run(string[] args, TextWriter output)
        {
            var options = CommandLineOptions.Parse(args);

            if (options.Errors.Count > 0)
            {
                foreach (var error in options.Errors)
                    output.WriteLine("Error: " + error);
                output.WriteLine();
                CommandLineOptions.WriteUsage(output);
                return ExitInvalidArguments;
            }

            if (options.ShowHelp)
            {
                CommandLineOptions.WriteUsage(output);
                return ExitSuccess;
            }

            try
            {
                var catalog = new CatalogProc(GetConnectionString(options), options.TimeoutSeconds, output);

                if (options.CreateFolder)
                {
                    output.WriteLine("Deploy Folder Started at " + DateTime.Now);
                    output.WriteLine("Server: {0}", options.DestinationServer);
                    output.WriteLine("Destination Folder: {0}", options.FolderName);
                    catalog.CreateFolder(options.FolderName);
                }
                else
                {
                    output.WriteLine("Deploy Started at " + DateTime.Now);
                    output.WriteLine("Source File: {0}", options.SourcePath);
                    output.WriteLine("Server: {0}", options.DestinationServer);
                    output.WriteLine("Destination Path: {0}", options.DestinationPath);

                    var project = File.ReadAllBytes(options.SourcePath);
                    if (options.ProjectPassword != null)
                        project = ProtectedProject.RemovePassword(project, options.ProjectPassword);
                    else if (ProtectedProject.HasPasswordProtectedValues(project))
                        output.WriteLine("Warning: The project has values that are encrypted with a password. " +
                            "Without /ProjectPassword, packages that use them will fail.");
                    catalog.DeployProject(options.FolderName, options.ProjectName, project);
                }
            }
            catch (Exception ex)
            {
                output.WriteLine("Error: " + ex.Message);

                var sqlException = ex as SqlException;
                if (sqlException != null && sqlException.Number == SqlTimeoutError)
                    output.WriteLine("If the server was still working, allow more time with /Timeout:<seconds>.");
                if (sqlException != null && CertificateErrors.Contains(sqlException.Number))
                    output.WriteLine("The project was not sent, because the server's certificate could not be verified. " +
                        "If you trust this server and network, add /TrustServerCertificate.");

                output.WriteLine("Deploy failed");
                return ExitFailed;
            }

            output.WriteLine("Deployed successfully");
            return ExitSuccess;
        }

        public static string GetConnectionString(CommandLineOptions options)
        {
            var builder = new SqlConnectionStringBuilder
            {
                DataSource = options.DestinationServer,
                IntegratedSecurity = true,
                InitialCatalog = "SSISDB"
            };

            // With a password, the project is sent decrypted. Don't let others read it on the network,
            // and don't send it to a server that only pretends to be the right one.
            if (options.ProjectPassword != null)
            {
                builder.Encrypt = true;
                builder.TrustServerCertificate = options.TrustServerCertificate;
            }

            return builder.ConnectionString;
        }
    }
}
