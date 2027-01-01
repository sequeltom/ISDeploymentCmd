using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;

namespace ISDeploymentCmd
{
    /// <summary>
    /// The parsed command line. Switch names match ISDeploymentWizard.exe and are not case-sensitive.
    /// </summary>
    public class CommandLineOptions
    {
        public const int DefaultTimeoutSeconds = 600;

        private const string CatalogName = "SSISDB";

        private CommandLineOptions()
        {
            TimeoutSeconds = DefaultTimeoutSeconds;
            Errors = new List<string>();
        }

        public string SourcePath { get; private set; }
        public string DestinationServer { get; private set; }
        public string DestinationPath { get; private set; }

        /// <summary>From /FolderName with /CreateFolder, otherwise from /DestinationPath.</summary>
        public string FolderName { get; private set; }

        public string ProjectName { get; private set; }

        /// <summary>Null if there isn't one. Never print this.</summary>
        public string ProjectPassword { get; private set; }

        /// <summary>Only matters with a project password, because other deployments don't check the certificate.</summary>
        public bool TrustServerCertificate { get; private set; }

        public bool CreateFolder { get; private set; }
        public int TimeoutSeconds { get; private set; }
        public bool ShowHelp { get; private set; }

        /// <summary>Everything wrong with the command line. Nothing should run unless this is empty.</summary>
        public IList<string> Errors { get; private set; }

        public static CommandLineOptions Parse(string[] arguments)
        {
            var options = new CommandLineOptions();

            foreach (var argument in arguments)
                options.ParseArgument(argument);

            if (!options.ShowHelp)
                options.Validate();

            return options;
        }

        private void ParseArgument(string argument)
        {
            if (!argument.StartsWith("/") && !argument.StartsWith("-"))
            {
                Errors.Add("Unexpected argument '" + argument + "'. Put quotes around values that contain spaces.");
                return;
            }

            var colon = argument.IndexOf(':');
            var name = colon < 0 ? argument.Substring(1) : argument.Substring(1, colon - 1);
            var value = colon < 0 ? null : argument.Substring(colon + 1);

            // Flags can also be written /Silent+ and /Silent-
            if (value == null && (name.EndsWith("+") || name.EndsWith("-")) &&
                IsFlag(name.Substring(0, name.Length - 1)))
            {
                value = name.Substring(name.Length - 1);
                name = name.Substring(0, name.Length - 1);
            }

            switch (name.ToUpperInvariant())
            {
                case "?":
                case "HELP":
                    ShowHelp = true;
                    break;
                case "SILENT":
                case "S":
                    // This tool never prompts, so there is nothing to turn on or off
                    break;
                case "SOURCEPATH":
                case "SP":
                    SourcePath = value;
                    break;
                case "DESTINATIONSERVER":
                case "DS":
                    DestinationServer = value;
                    break;
                case "DESTINATIONPATH":
                case "DP":
                    DestinationPath = value;
                    break;
                case "FOLDERNAME":
                case "DF":
                    FolderName = value;
                    break;
                case "CREATEFOLDER":
                case "CF":
                    // Up to v0.3 this only worked with a value, and any value turned it on
                    CreateFolder = IsOn(value);
                    break;
                case "PROJECTPASSWORD":
                case "PP":
                    if (string.IsNullOrEmpty(value))
                        Errors.Add("/ProjectPassword needs a value.");
                    ProjectPassword = value;
                    break;
                case "TRUSTSERVERCERTIFICATE":
                case "TSC":
                    TrustServerCertificate = IsOn(value);
                    break;
                case "TIMEOUT":
                case "TO":
                    ParseTimeout(value);
                    break;
                case "MODELTYPE":
                case "MT":
                    if (!IsValue(value, "Project"))
                        Errors.Add("/ModelType only supports Project.");
                    break;
                case "SOURCETYPE":
                case "ST":
                    if (!IsValue(value, "File"))
                        Errors.Add("/SourceType only supports File.");
                    break;
                case "SOURCESERVER":
                case "SS":
                case "PACKAGES":
                case "PK":
                case "DESTINATIONAUTHENTICATIONTYPE":
                case "DAT":
                case "DESTINATIONUSERNAME":
                case "DUN":
                case "DESTINATIONPASSWORD":
                case "DPD":
                case "AZURECLOUD":
                case "AC":
                case "SKIPSOURCE":
                    // Name only: the value may be a password
                    Errors.Add("/" + name + " is an ISDeploymentWizard option that ISDeploymentCmd does not support.");
                    break;
                default:
                    Errors.Add("Unknown option '/" + name + "'.");
                    break;
            }
        }

        /// <summary>True for options that don't need a value.</summary>
        private static bool IsFlag(string name)
        {
            switch (name.ToUpperInvariant())
            {
                case "?":
                case "HELP":
                case "SILENT":
                case "S":
                case "CREATEFOLDER":
                case "CF":
                case "TRUSTSERVERCERTIFICATE":
                case "TSC":
                    return true;
                default:
                    return false;
            }
        }

        private static bool IsOn(string flagValue)
        {
            return flagValue != "-" && !IsValue(flagValue, "false");
        }

        private void ParseTimeout(string value)
        {
            int seconds;
            if (int.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out seconds))
                TimeoutSeconds = seconds;
            else
                Errors.Add("/Timeout must be a whole number of seconds, or 0 for no limit.");
        }

        private void Validate()
        {
            if (string.IsNullOrWhiteSpace(DestinationServer))
                Errors.Add("/DestinationServer is required.");

            if (CreateFolder)
            {
                if (string.IsNullOrWhiteSpace(FolderName))
                    Errors.Add("/FolderName is required with /CreateFolder.");
                return;
            }

            if (string.IsNullOrWhiteSpace(SourcePath))
                Errors.Add("/SourcePath is required.");

            if (string.IsNullOrWhiteSpace(DestinationPath))
                Errors.Add("/DestinationPath is required.");
            else
                ParseDestinationPath();
        }

        private void ParseDestinationPath()
        {
            // "/SSISDB/Folder/Project" splits into "", "SSISDB", "Folder", "Project"
            var parts = DestinationPath.TrimEnd('/').Split('/');

            if (parts.Length != 4 || parts[0] != "" || !IsValue(parts[1], CatalogName) ||
                string.IsNullOrWhiteSpace(parts[2]) || string.IsNullOrWhiteSpace(parts[3]))
            {
                Errors.Add("/DestinationPath must look like /SSISDB/Folder/Project, but was '" + DestinationPath + "'.");
                return;
            }

            FolderName = parts[2];
            ProjectName = parts[3];
        }

        private static bool IsValue(string value, string expected)
        {
            return string.Equals(value, expected, StringComparison.OrdinalIgnoreCase);
        }

        public static void WriteUsage(TextWriter output)
        {
            output.WriteLine(@"Usage:
  Deploy a project:
    {0} /SourcePath:<file> /DestinationServer:<server> /DestinationPath:/SSISDB/<folder>/<project>
  Create a folder only:
    {0} /CreateFolder /FolderName:<folder> /DestinationServer:<server>

Options (names are not case-sensitive):
  /SourcePath:<string>         /SP  The .ispac file to deploy
  /DestinationServer:<string>  /DS  The SQL Server instance (Windows authentication)
  /DestinationPath:<string>    /DP  Where to deploy; the folder is created if needed
  /ProjectPassword:<string>    /PP  The password, if the project is protected with one
  /TrustServerCertificate      /TSC With /ProjectPassword, don't check the server's certificate
  /CreateFolder                /CF  Only create a folder, don't deploy
  /FolderName:<string>         /DF  The folder to create, with /CreateFolder
  /Timeout:<seconds>           /TO  Limit for each catalog command; 0 is no limit (default {1})
  /ModelType:Project           /MT  Accepted for ISDeploymentWizard compatibility
  /SourceType:File             /ST  Accepted for ISDeploymentWizard compatibility
  /Silent                      /S   Accepted for ISDeploymentWizard compatibility
  /Help                        /?   Show this help

Exit codes: 0 success, 1 the operation failed, 2 invalid command line

Example:
  {0} /SourcePath:""C:\Packages\MyProject.ispac"" /DestinationServer:""Server\Instance"" /DestinationPath:""/SSISDB/MyFolder/MyProject""",
                "ISDeploymentCmd.exe", DefaultTimeoutSeconds);
        }
    }
}
