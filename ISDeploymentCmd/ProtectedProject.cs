using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Xml;

namespace ISDeploymentCmd
{
    /// <summary>
    /// Removes the password protection from an .ispac file, because the SSIS catalog can't be given a project
    /// password. The catalog encrypts the sensitive values again with its own keys.
    /// </summary>
    public static class ProtectedProject
    {
        private const string ManifestName = "@Project.manifest";
        private const string SsisNamespace = "www.microsoft.com/SqlServer/SSIS";
        private const string DtsNamespace = "www.microsoft.com/SqlServer/Dts";
        private const string XmlEncryptionNamespace = "http://www.w3.org/2001/04/xmlenc#";
        private const string Aes256 = XmlEncryptionNamespace + "aes256-cbc";
        private const string TripleDes = XmlEncryptionNamespace + "tripledes-cbc";

        // What the catalog itself uses, as the name in the manifest and the number everywhere else
        private const string ServerStorage = "ServerStorage";
        private const int ServerStorageNumber = 5;

        /// <summary>
        /// Returns the project without password protection, or the same bytes if it has none.
        /// </summary>
        public static byte[] RemovePassword(byte[] ispac, string password)
        {
            using (var source = new ZipArchive(new MemoryStream(ispac), ZipArchiveMode.Read))
            {
                var level = GetProtectionLevel(source);
                if (level == "EncryptSensitiveWithUserKey" || level == "EncryptAllWithUserKey")
                    throw new NotSupportedException("The project is protected with a user key (" + level +
                        "), not a password. Only the person who saved it can open it, on the same computer. " +
                        "Save it with a different protection level.");
                if (!IsPasswordLevel(level))
                    return ispac;

                using (var result = new MemoryStream())
                {
                    using (var target = new ZipArchive(result, ZipArchiveMode.Create, true))
                    {
                        // The manifest holds a value for checking the password, so it goes first
                        foreach (var entry in source.Entries.OrderBy(e => e.FullName == ManifestName ? 0 : 1))
                            CopyEntry(entry, target, password);
                    }
                    return result.ToArray();
                }
            }
        }

        /// <summary>
        /// True if the project has values that can't be used without its password. False for a file that can't be
        /// read, because the catalog explains what is wrong with it.
        /// </summary>
        public static bool HasPasswordProtectedValues(byte[] ispac)
        {
            try
            {
                using (var archive = new ZipArchive(new MemoryStream(ispac), ZipArchiveMode.Read))
                    return IsPasswordLevel(GetProtectionLevel(archive)) &&
                        archive.Entries.Where(IsProjectFile).Any(entry => FindEncrypted(Load(entry))
                            .Any(e => e.GetAttribute("Name", SsisNamespace) != "PasswordVerifier"));
            }
            catch (Exception ex) when (ex is InvalidDataException || ex is XmlException)
            {
                return false;
            }
        }

        private static bool IsPasswordLevel(string level)
        {
            return level == "EncryptSensitiveWithPassword" || level == "EncryptAllWithPassword";
        }

        /// <summary>True for the files that can hold encrypted values.</summary>
        private static bool IsProjectFile(ZipArchiveEntry entry)
        {
            var extension = Path.GetExtension(entry.FullName).ToLowerInvariant();
            return extension == ".manifest" || extension == ".params" || extension == ".conmgr" || extension == ".dtsx";
        }

        private static string GetProtectionLevel(ZipArchive archive)
        {
            var manifest = archive.GetEntry(ManifestName);
            if (manifest == null)
                throw new InvalidDataException("The file is not an SSIS project: it has no " + ManifestName + ".");

            return Load(manifest).DocumentElement.GetAttribute("ProtectionLevel", SsisNamespace);
        }

        private static void CopyEntry(ZipArchiveEntry entry, ZipArchive target, string password)
        {
            using (var output = target.CreateEntry(entry.FullName).Open())
            {
                if (IsProjectFile(entry))
                {
                    var document = Load(entry);
                    Decrypt(document, password);
                    SetProtectionLevel(document);
                    Save(document, output);
                }
                else
                {
                    using (var input = entry.Open())
                        input.CopyTo(output);
                }
            }
        }

        private static void Decrypt(XmlDocument document, string password)
        {
            foreach (var element in FindEncrypted(document))
            {
                var decrypted = document.ImportNode(DecryptElement(element, password), true);

                element.ParentNode.ReplaceChild(decrypted, element);
            }
        }

        private static List<XmlElement> FindEncrypted(XmlDocument document)
        {
            return document.SelectNodes("//*").OfType<XmlElement>().Where(IsEncrypted).ToList();
        }

        private static bool IsEncrypted(XmlElement element)
        {
            return element.HasAttribute("Salt", SsisNamespace) || IsEncryptedData(element);
        }

        /// <summary>Packages use the XML Encryption format. The other files keep the details in attributes.</summary>
        private static bool IsEncryptedData(XmlElement element)
        {
            return element.LocalName == "EncryptedData" && element.NamespaceURI == XmlEncryptionNamespace &&
                element.HasAttribute("Salt");
        }

        private static XmlElement DecryptElement(XmlElement element, string password)
        {
            string algorithm, cipherText;

            // Packages have these attributes without a namespace
            var ns = IsEncryptedData(element) ? "" : SsisNamespace;
            var salt = Convert.FromBase64String(element.GetAttribute("Salt", ns));
            var iv = Convert.FromBase64String(element.GetAttribute("IV", ns));
            var keyAlgorithm = element.GetAttribute("KeyAlgorithm", ns);
            var keyIterations = element.GetAttribute("KeyIterations", ns);

            if (IsEncryptedData(element))
            {
                var method = element["EncryptionMethod", XmlEncryptionNamespace];
                algorithm = method == null ? "" : method.GetAttribute("Algorithm");
                cipherText = element["CipherData", XmlEncryptionNamespace].InnerText;
            }
            else
            {
                algorithm = element.GetAttribute("Algorithm", SsisNamespace);
                cipherText = element.InnerText;
            }

            var data = Convert.FromBase64String(cipherText);
            try
            {
                using (var cipher = CreateCipher(algorithm, keyAlgorithm, keyIterations, password, salt, iv))
                using (var decryptor = cipher.CreateDecryptor())
                {
                    // XML Encryption repeats the IV at the start of the data
                    var start = IsEncryptedData(element) ? iv.Length : 0;
                    var xml = decryptor.TransformFinalBlock(data, start, data.Length - start);
                    return Load(new MemoryStream(xml)).DocumentElement;
                }
            }
            catch (Exception ex) when (ex is CryptographicException || ex is XmlException)
            {
                // A wrong password gives bad padding, or now and then bytes that aren't XML
                throw new InvalidDataException("The project password is wrong, or the project file is damaged.", ex);
            }
        }

        private static SymmetricAlgorithm CreateCipher(string algorithm, string keyAlgorithm, string keyIterations,
            string password, byte[] salt, byte[] iv)
        {
            SymmetricAlgorithm cipher;
            switch (algorithm)
            {
                case Aes256:
                    cipher = new AesCryptoServiceProvider();
                    using (var key = CreateAesKey(keyAlgorithm, keyIterations, password, salt))
                        cipher.Key = key.GetBytes(32);
                    break;
                case TripleDes:
                case "": // Older versions only had Triple DES, so they don't always name it
                    cipher = new TripleDESCryptoServiceProvider();
                    using (var key = new PasswordDeriveBytes(password, salt))
                    {
                        // CryptDeriveKey overwrites the IV it is given, so don't give it the real one
                        cipher.Key = key.CryptDeriveKey("TripleDES", "SHA1", 192, new byte[iv.Length]);
                    }
                    break;
                default:
                    throw new NotSupportedException("The project uses an unsupported encryption algorithm: " + algorithm);
            }

            cipher.IV = iv;
            cipher.Mode = CipherMode.CBC;
            // Packages use ISO 10126 padding and the other files PKCS #7. This mode reads both.
            cipher.Padding = PaddingMode.ISO10126;
            return cipher;
        }

        private static Rfc2898DeriveBytes CreateAesKey(string algorithm, string iterations, string password, byte[] salt)
        {
            switch (algorithm)
            {
                case "": // Before SQL Server 2025 updates started to name it
                    return new Rfc2898DeriveBytes(password, salt, 1000, HashAlgorithmName.SHA1);
                case "PBKDF2-SHA256":
                    return new Rfc2898DeriveBytes(password, salt, int.Parse(iterations, CultureInfo.InvariantCulture),
                        HashAlgorithmName.SHA256);
                default:
                    throw new NotSupportedException("The project uses an unsupported key algorithm: " + algorithm);
            }
        }

        private static void SetProtectionLevel(XmlDocument document)
        {
            var number = ServerStorageNumber.ToString(CultureInfo.InvariantCulture);
            var root = document.DocumentElement;

            if (root.LocalName == "Project" && root.NamespaceURI == SsisNamespace)
            {
                root.SetAttribute("ProtectionLevel", SsisNamespace, ServerStorage);

                foreach (var property in root.GetElementsByTagName("Property", SsisNamespace).OfType<XmlElement>().ToList())
                {
                    var name = property.GetAttribute("Name", SsisNamespace);
                    if (name == "ProtectionLevel")
                        property.InnerText = number;
                    else if (name == "PasswordVerifier")
                        property.ParentNode.RemoveChild(property);
                }
            }
            else if (root.LocalName == "Executable" && root.NamespaceURI == DtsNamespace)
            {
                root.SetAttribute("ProtectionLevel", DtsNamespace, number);
            }
        }

        private static XmlDocument Load(ZipArchiveEntry entry)
        {
            using (var stream = entry.Open())
                return Load(stream);
        }

        private static XmlDocument Load(Stream stream)
        {
            var document = new XmlDocument { PreserveWhitespace = true, XmlResolver = null };
            var settings = new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null };
            using (var reader = XmlReader.Create(stream, settings))
                document.Load(reader);
            return document;
        }

        private static void Save(XmlDocument document, Stream stream)
        {
            var settings = new XmlWriterSettings
            {
                Encoding = new UTF8Encoding(false),
                // Keeps line breaks in values exactly as they are
                NewLineHandling = NewLineHandling.Entitize,
                OmitXmlDeclaration = !(document.FirstChild is XmlDeclaration)
            };
            using (var writer = XmlWriter.Create(stream, settings))
                document.Save(writer);
        }
    }
}
