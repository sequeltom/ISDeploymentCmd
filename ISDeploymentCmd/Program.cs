using System;
using System.Data.SqlClient;
using System.Diagnostics;
using System.IO;

namespace ISDeploymentCmd
{
    public static class Program
    {
        public const int ExitSuccess = 0;
        public const int ExitFailed = 1;
        public const int ExitInvalidArguments = 2;

        private const int SqlTimeoutError = -2;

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
                var builder = new SqlConnectionStringBuilder
                {
                    DataSource = options.DestinationServer,
                    IntegratedSecurity = true,
                    InitialCatalog = "SSISDB"
                };
                var catalog = new CatalogProc(builder.ConnectionString, options.TimeoutSeconds, output);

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
                    catalog.DeployProject(options.FolderName, options.ProjectName,
                        File.ReadAllBytes(options.SourcePath));
                }
            }
            catch (Exception ex)
            {
                output.WriteLine("Error: " + ex.Message);

                var sqlException = ex as SqlException;
                if (sqlException != null && sqlException.Number == SqlTimeoutError)
                    output.WriteLine("If the server was still working, allow more time with /Timeout:<seconds>.");

                output.WriteLine("Deploy failed");
                return ExitFailed;
            }

            output.WriteLine("Deployed successfully");
            return ExitSuccess;
        }
    }
}
