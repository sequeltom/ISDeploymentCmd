using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Xml.Linq;
using Xunit;

namespace ISDeploymentCmd.Tests
{
    /// <summary>
    /// The files in Projects were saved by Microsoft's SSIS library: TripleDes by SQL Server 2016, Aes by SSMS 22
    /// and Sha256, which also uses AES, by SQL Server 2025.
    /// </summary>
    public class ProtectedProjectTests
    {
        public const string Password = "Pa ss\"w\u00f6rd1!";
        private const string Secret = " s3cret<&>\u00e9\u4e2d";

        private static readonly XNamespace Ssis = "www.microsoft.com/SqlServer/SSIS";
        private static readonly XNamespace Dts = "www.microsoft.com/SqlServer/Dts";

        public static string PathTo(string name)
        {
            return Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "Projects", name + ".ispac");
        }

        private static byte[] Read(string name)
        {
            return File.ReadAllBytes(PathTo(name));
        }

        private static Dictionary<string, XDocument> Unzip(byte[] ispac)
        {
            using (var archive = new ZipArchive(new MemoryStream(ispac)))
                return archive.Entries.ToDictionary(e => e.FullName, e =>
                {
                    using (var stream = e.Open())
                        return XDocument.Load(stream, LoadOptions.PreserveWhitespace);
                });
        }

        [Theory]
        [InlineData("Sensitive-Aes")]
        [InlineData("All-Aes")]
        [InlineData("Sensitive-TripleDes")]
        [InlineData("All-TripleDes")]
        [InlineData("Sensitive-Sha256")]
        [InlineData("All-Sha256")]
        public void Every_secret_is_decrypted(string name)
        {
            var source = Read(name);
            var files = Unzip(ProtectedProject.RemovePassword(source, Password));

            Assert.Equal(Unzip(source).Keys.OrderBy(k => k), files.Keys.OrderBy(k => k));
            var elements = files.Values.SelectMany(f => f.Descendants()).ToList();
            Assert.DoesNotContain(elements, e => e.Name.LocalName == "EncryptedData");
            Assert.DoesNotContain(elements.Attributes(), a => a.Name.LocalName == "Salt");
            Assert.DoesNotContain(elements.Attributes(), a => a.Value == "PasswordVerifier");

            Func<string, string[]> secrets = file => files[file].Descendants()
                .Where(e => !e.HasElements && e.Value != "" &&
                    (e.Attributes().Any(a => a.Name.LocalName == "Sensitive") ||
                     (string)e.Attribute(Dts + "Name") == "ParameterValue"))
                .Select(e => e.Value).OrderBy(v => v, StringComparer.Ordinal).ToArray();
            Assert.Equal(new[] { "project" + Secret }, secrets("Project.params"));
            Assert.Equal(new[] { "package" + Secret }, secrets("@Project.manifest"));
            Assert.Equal(new[] { "shared-pw" }, secrets("Shared.conmgr"));
            Assert.Equal(new[] { "local-pw", "package" + Secret }, secrets("My%20package.dtsx"));
        }

        [Theory]
        [InlineData("Sensitive-Aes")]
        [InlineData("All-Aes")]
        public void The_rest_of_the_project_is_kept(string name)
        {
            var files = Unzip(ProtectedProject.RemovePassword(Read(name), Password));

            var manifest = files["@Project.manifest"].Root;
            Assert.Equal("ServerStorage", (string)manifest.Attribute(Ssis + "ProtectionLevel"));
            Assert.Equal("5", manifest.Descendants(Ssis + "Property")
                .Single(p => (string)p.Attribute(Ssis + "Name") == "ProtectionLevel").Value);

            var package = files["My%20package.dtsx"].Root;
            Assert.Equal("5", (string)package.Attribute(Dts + "ProtectionLevel"));
            Assert.Equal("Package", (string)package.Attribute(Dts + "ObjectName"));
            Assert.Equal("  two\nlines <x> ",
                package.Descendants(Dts + "VariableValue").Single().Value.Replace("\r\n", "\n"));
            Assert.Equal("Shared", (string)files["Shared.conmgr"].Root.Attribute(Dts + "ObjectName"));
        }

        [Theory]
        [InlineData("Sensitive-Aes")]
        [InlineData("All-Aes")]
        [InlineData("Sensitive-TripleDes")]
        [InlineData("All-TripleDes")]
        [InlineData("Sensitive-Sha256")]
        [InlineData("All-Sha256")]
        public void Wrong_passwords_are_rejected(string name)
        {
            var source = Read(name);

            // Some wrong passwords give valid padding by chance, so one isn't enough
            for (var i = 0; i < 20; i++)
            {
                var error = Assert.Throws<InvalidDataException>(() => ProtectedProject.RemovePassword(source, "wrong" + i));
                Assert.Contains("password is wrong", error.Message);
            }
        }

        [Theory]
        [InlineData("Sensitive-Aes", true)]
        [InlineData("All-Aes", true)]
        [InlineData("All-TripleDes", true)]
        [InlineData("Sensitive-Sha256", true)]
        [InlineData("Unprotected", false)]
        public void Encrypted_values_are_found(string name, bool expected)
        {
            Assert.Equal(expected, ProtectedProject.HasPasswordProtectedValues(Read(name)));
        }

        [Fact]
        public void A_password_that_protects_nothing_is_not_needed()
        {
            const string manifest = "<SSIS:Project SSIS:ProtectionLevel=\"EncryptSensitiveWithPassword\" " +
                "xmlns:SSIS=\"www.microsoft.com/SqlServer/SSIS\"><SSIS:Property SSIS:Name=\"PasswordVerifier\" " +
                "SSIS:Salt=\"AAAA\">AAAA</SSIS:Property></SSIS:Project>";

            Assert.False(ProtectedProject.HasPasswordProtectedValues(Zip("@Project.manifest", manifest)));
            Assert.False(ProtectedProject.HasPasswordProtectedValues(new byte[] { 1, 2, 3 }));
        }

        [Fact]
        public void An_unprotected_project_is_not_changed()
        {
            var source = Read("Unprotected");

            Assert.Same(source, ProtectedProject.RemovePassword(source, Password));
        }

        [Theory]
        [InlineData("EncryptSensitiveWithUserKey")]
        [InlineData("EncryptAllWithUserKey")]
        public void A_user_key_cannot_be_removed(string level)
        {
            var source = Zip("@Project.manifest",
                "<SSIS:Project SSIS:ProtectionLevel=\"" + level + "\" xmlns:SSIS=\"" + Ssis + "\" />");

            var error = Assert.Throws<NotSupportedException>(() => ProtectedProject.RemovePassword(source, Password));
            Assert.Contains("user key", error.Message);
        }

        [Fact]
        public void A_file_that_is_not_a_project_is_an_error()
        {
            Assert.Throws<InvalidDataException>(() => ProtectedProject.RemovePassword(new byte[] { 1, 2, 3 }, Password));
            Assert.Throws<InvalidDataException>(() => ProtectedProject.RemovePassword(Zip("a.txt", "a"), Password));
        }

        private static byte[] Zip(string name, string content)
        {
            using (var stream = new MemoryStream())
            {
                using (var archive = new ZipArchive(stream, ZipArchiveMode.Create, true))
                using (var writer = new StreamWriter(archive.CreateEntry(name).Open()))
                    writer.Write(content);
                return stream.ToArray();
            }
        }
    }
}
