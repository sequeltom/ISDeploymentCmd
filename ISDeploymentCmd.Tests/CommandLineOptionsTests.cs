using System.Data.SqlClient;
using System.Linq;
using Xunit;

namespace ISDeploymentCmd.Tests
{
    public class CommandLineOptionsTests
    {
        private static readonly string[] ValidDeploy = { "/SP:a.ispac", "/DS:srv", "/DP:/SSISDB/Folder/Project" };

        private static CommandLineOptions ParseValidDeployWith(params string[] extra)
        {
            return CommandLineOptions.Parse(ValidDeploy.Concat(extra).ToArray());
        }

        [Theory]
        [InlineData("/Silent", @"/SourcePath:C:\a b\x.ispac", @"/DestinationServer:srv\inst", "/DestinationPath:/SSISDB/Folder/Project")]
        [InlineData("/silent", @"/sourcepath:C:\a b\x.ispac", @"/destinationserver:srv\inst", "/destinationpath:/SSISDB/Folder/Project")]
        [InlineData("/S", @"/SP:C:\a b\x.ispac", @"/DS:srv\inst", "/DP:/SSISDB/Folder/Project")]
        [InlineData("-Silent", @"-sp:C:\a b\x.ispac", @"-ds:srv\inst", "-dp:/ssisdb/Folder/Project/")]
        public void Deploy_switches_are_read(params string[] args)
        {
            var options = CommandLineOptions.Parse(args);

            Assert.Empty(options.Errors);
            Assert.Equal(@"C:\a b\x.ispac", options.SourcePath);
            Assert.Equal(@"srv\inst", options.DestinationServer);
            Assert.Equal("Folder", options.FolderName);
            Assert.Equal("Project", options.ProjectName);
            Assert.False(options.CreateFolder);
        }

        [Theory]
        [InlineData("/ModelType:Project")]
        [InlineData("/mt:project")]
        [InlineData("/SourceType:File")]
        [InlineData("/Silent+")]
        [InlineData("/Silent-")]
        [InlineData("/Silent:true")]
        public void Wizard_defaults_are_accepted(string argument)
        {
            Assert.Empty(ParseValidDeployWith(argument).Errors);
        }

        [Theory]
        [InlineData("/ModelType:Package")]
        [InlineData("/SourceType:Server")]
        [InlineData("/SourceServer:other")]
        [InlineData("/DestinationAuthenticationType:x")]
        [InlineData("/NoSuchOption")]
        [InlineData("/")]
        [InlineData("stray")]
        [InlineData("")]
        public void Anything_else_is_an_error(string argument)
        {
            Assert.Single(ParseValidDeployWith(argument).Errors);
        }

        [Theory]
        [InlineData("/SP+")]
        [InlineData("/DS-")]
        [InlineData("/DP+")]
        [InlineData("/DF-")]
        [InlineData("/Timeout+")]
        public void Only_flags_can_end_in_plus_or_minus(string argument)
        {
            Assert.Equal("Unknown option '" + argument + "'.", Assert.Single(ParseValidDeployWith(argument).Errors));
        }

        [Theory]
        [InlineData("/ProjectPasword:hunter2")]
        [InlineData("/DPD:hunter2")]
        [InlineData("/Pasword:hunter2")]
        public void Errors_do_not_repeat_passwords(string argument)
        {
            Assert.DoesNotContain("hunter2", Assert.Single(ParseValidDeployWith(argument).Errors));
        }

        [Theory]
        [InlineData("/ProjectPassword:a:b /c ", "a:b /c ")]
        [InlineData("/pp:hunter2", "hunter2")]
        [InlineData("/Silent", null)]
        public void ProjectPassword_is_read(string argument, string expected)
        {
            var options = ParseValidDeployWith(argument);

            Assert.Empty(options.Errors);
            Assert.Equal(expected, options.ProjectPassword);
        }

        [Theory]
        [InlineData("/ProjectPassword")]
        [InlineData("/PP:")]
        public void ProjectPassword_needs_a_value(string argument)
        {
            Assert.Equal("/ProjectPassword needs a value.", Assert.Single(ParseValidDeployWith(argument).Errors));
        }

        [Theory]
        [InlineData("/TrustServerCertificate", true)]
        [InlineData("/tsc", true)]
        [InlineData("/TSC+", true)]
        [InlineData("/TSC-", false)]
        [InlineData("/TSC:false", false)]
        [InlineData("/Silent", false)]
        public void The_certificate_is_only_trusted_on_request(string argument, bool trusted)
        {
            var options = ParseValidDeployWith(argument, "/PP:x");

            Assert.Empty(options.Errors);
            var connection = new SqlConnectionStringBuilder(Program.GetConnectionString(options));
            Assert.True(connection.Encrypt);
            Assert.Equal(trusted, connection.TrustServerCertificate);
        }

        [Fact]
        public void Without_a_project_password_the_connection_is_the_same_as_before()
        {
            Assert.Equal("Data Source=srv;Initial Catalog=SSISDB;Integrated Security=True",
                Program.GetConnectionString(ParseValidDeployWith()));
        }

        [Theory]
        [InlineData("/CreateFolder")]
        [InlineData("/cf")]
        [InlineData("/CF:x")]
        [InlineData("/CF:")]
        [InlineData("/CF+")]
        public void CreateFolder_works_with_or_without_a_value(string argument)
        {
            var options = CommandLineOptions.Parse(new[] { argument, "/DF:Folder", "/DS:srv" });

            Assert.Empty(options.Errors);
            Assert.True(options.CreateFolder);
            Assert.Equal("Folder", options.FolderName);
        }

        [Theory]
        [InlineData("/CF-")]
        [InlineData("/CF:false")]
        public void CreateFolder_can_be_turned_off(string argument)
        {
            Assert.False(ParseValidDeployWith(argument).CreateFolder);
        }

        [Theory]
        [InlineData("/SSISDB/Folder")]
        [InlineData("/SSISDB/Folder/")]
        [InlineData("/SSISDB//Project")]
        [InlineData("/SSISDB/Folder/Project/Extra")]
        [InlineData("SSISDB/Folder/Project")]
        [InlineData("x/SSISDB/Folder/Project")]
        [InlineData("/OtherDb/Folder/Project")]
        public void Bad_destination_paths_are_errors(string path)
        {
            var options = CommandLineOptions.Parse(new[] { "/SP:a.ispac", "/DS:srv", "/DP:" + path });

            Assert.Contains("/SSISDB/Folder/Project", Assert.Single(options.Errors));
        }

        [Fact]
        public void Every_missing_deploy_option_is_reported()
        {
            Assert.Equal(3, CommandLineOptions.Parse(new string[0]).Errors.Count);
            Assert.Equal(3, CommandLineOptions.Parse(new[] { "/SP:", "/DS", "/DP: " }).Errors.Count);
        }

        [Fact]
        public void Every_missing_folder_option_is_reported()
        {
            Assert.Equal(2, CommandLineOptions.Parse(new[] { "/CreateFolder" }).Errors.Count);
        }

        [Theory]
        [InlineData("/Timeout:0", 0)]
        [InlineData("/to:1200", 1200)]
        [InlineData("/Silent", CommandLineOptions.DefaultTimeoutSeconds)]
        public void Timeout_is_read(string argument, int expected)
        {
            var options = ParseValidDeployWith(argument);

            Assert.Empty(options.Errors);
            Assert.Equal(expected, options.TimeoutSeconds);
        }

        [Theory]
        [InlineData("/Timeout")]
        [InlineData("/Timeout:")]
        [InlineData("/Timeout:-1")]
        [InlineData("/Timeout:ten")]
        [InlineData("/Timeout:99999999999")]
        public void Bad_timeouts_are_errors(string argument)
        {
            Assert.Single(ParseValidDeployWith(argument).Errors);
        }
    }
}
