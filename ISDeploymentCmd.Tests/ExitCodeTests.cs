using System.Diagnostics;
using System.IO;
using System.Linq;
using Xunit;

namespace ISDeploymentCmd.Tests
{
    /// <summary>Runs the real exe, because build scripts depend on its exit code.</summary>
    internal static class Exe
    {
        // A named pipe that doesn't exist, so nothing touches the network
        public const string NoServer = @"/DS:np:\\.\pipe\isdeploymentcmd-tests-no-such-server";

        public static string Run(int expectedExitCode, params string[] args)
        {
            var start = new ProcessStartInfo(typeof(Program).Assembly.Location,
                string.Join(" ", args.Select(a => "\"" + a + "\"")))
            {
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardOutput = true
            };
            using (var process = Process.Start(start))
            {
                var output = process.StandardOutput.ReadToEnd();
                process.WaitForExit();
                Assert.True(expectedExitCode == process.ExitCode, "Exit code " + process.ExitCode + ": " + output);
                return output;
            }
        }
    }

    public class ExitCodeTests
    {
        [Fact]
        public void Help_is_0()
        {
            Assert.Contains("Usage:", Exe.Run(0, "/?"));
        }

        [Theory]
        [InlineData("/Nope", "Unknown option '/Nope'")]
        [InlineData("/Timeout:ten", "/Timeout must be")]
        public void Help_with_a_bad_option_is_2(string argument, string error)
        {
            var output = Exe.Run(2, "/?", argument);

            Assert.Contains(error, output);
            Assert.Contains("Usage:", output);
        }

        [Fact]
        public void Value_option_written_as_a_flag_is_2()
        {
            Assert.Contains("Unknown option '/SP+'", Exe.Run(2, "/SP+", Exe.NoServer, "/DP:/SSISDB/F/P"));
        }

        [Fact]
        public void No_arguments_is_2()
        {
            Assert.Contains("Usage:", Exe.Run(2));
        }

        [Fact]
        public void Unknown_option_is_2()
        {
            Assert.Contains("Unknown option '/Nope'", Exe.Run(2, "/Nope"));
        }

        [Fact]
        public void Missing_source_file_is_1()
        {
            Assert.Contains("Deploy failed", Exe.Run(1, "/SP:no-such-file.ispac", Exe.NoServer, "/DP:/SSISDB/F/P"));
        }

        [Fact]
        public void Wrong_project_password_is_1_and_is_not_printed()
        {
            var output = Exe.Run(1, "/SP:" + ProtectedProjectTests.PathTo("Sensitive-Aes"), "/PP:hunter2",
                Exe.NoServer, "/DP:/SSISDB/F/P");

            Assert.Contains("password is wrong", output);
            Assert.DoesNotContain("hunter2", output);
        }
    }

    // Connecting takes about 15 seconds to fail. xUnit runs classes in parallel, so each of these has its own.
    public class UnreachableServerDeployTests
    {
        [Fact]
        public void Unreachable_server_is_1_for_a_deploy()
        {
            Assert.Contains("Deploy failed", Exe.Run(1, "/Silent", "/ModelType:Project",
                "/SP:" + typeof(Program).Assembly.Location, Exe.NoServer, "/DP:/SSISDB/F/P"));
        }
    }

    public class UnreachableServerProtectedProjectTests
    {
        [Fact]
        public void A_missing_project_password_is_a_warning()
        {
            Assert.Contains("/ProjectPassword", Exe.Run(1, "/SP:" + ProtectedProjectTests.PathTo("Sensitive-Aes"),
                Exe.NoServer, "/DP:/SSISDB/F/P"));
        }
    }

    public class UnreachableServerFolderTests
    {
        [Fact]
        public void Unreachable_server_is_1_for_a_folder()
        {
            Assert.Contains("Deploy failed", Exe.Run(1, "/CreateFolder", "/FolderName:F", Exe.NoServer));
        }
    }
}
