# ISDeploymentCmd
*Integration Services Deployment Command Line Utility*  
Deploy ISPAC files to the SQL Server Integration Services Catalog

## Purpose
ISDeploymentCmd deploys project files the way ISDeploymentWizard.exe does in silent mode, using the same switches, but requires no local SQL Server assemblies.
This is helpful in that it alleviates the dependency on SQL Server / SSDT installed on the deploy machine.

## Usage
Deploy a project. The folder is created if it doesn't exist:

    ISDeploymentCmd.exe /SourcePath:"C:\Packages\MyProject.ispac" /DestinationServer:"Server\Instance" /DestinationPath:"/SSISDB/MyFolder/MyProject"

Create a folder only:

    ISDeploymentCmd.exe /CreateFolder /FolderName:"MyFolder" /DestinationServer:"Server\Instance"

| Option | Short | |
| --- | --- | --- |
| `/SourcePath:<string>` | `/SP` | The .ispac file to deploy |
| `/DestinationServer:<string>` | `/DS` | The SQL Server instance |
| `/DestinationPath:<string>` | `/DP` | `/SSISDB/<folder>/<project>` |
| `/ProjectPassword:<string>` | `/PP` | The password, if the project is protected with one |
| `/TrustServerCertificate` | `/TSC` | With `/ProjectPassword`, don't check the server's certificate |
| `/CreateFolder` | `/CF` | Only create a folder, don't deploy |
| `/FolderName:<string>` | `/DF` | The folder to create, with `/CreateFolder` |
| `/Timeout:<seconds>` | `/TO` | Limit for each catalog command; 0 is no limit. The default is 600 |
| `/ModelType:Project` | `/MT` | Accepted for ISDeploymentWizard compatibility |
| `/SourceType:File` | `/ST` | Accepted for ISDeploymentWizard compatibility |
| `/Silent` | `/S` | Accepted for ISDeploymentWizard compatibility |
| `/Help` | `/?` | Show help |

Option names are not case-sensitive.

### Project passwords
For a project saved with `EncryptSensitiveWithPassword` or `EncryptAllWithPassword`, pass its password with `/ProjectPassword`. ISDeploymentCmd decrypts the project in memory and sends it over an encrypted connection, and the catalog encrypts the sensitive values again with its own keys. If you leave the password out of a project that needs it, you get a warning or an error.

With a project password, the server needs a certificate that this computer trusts, because the secrets are readable to the server that receives them. Many servers only have a self-signed certificate, which gives an error. If you trust the server and the network, add `/TrustServerCertificate` to skip the check.

Other programs on the computer can see a password on the command line while the tool runs. Projects protected with a user key can't be decrypted this way, so save them with a different protection level.

### Exit codes
| Code | Meaning |
| --- | --- |
| 0 | Success |
| 1 | The deployment or folder creation failed |
| 2 | The command line is invalid; nothing was attempted |

Version 0.3 and earlier always exited with 0, even when a deployment failed.

### Compatibility
Requires .NET Framework 4.8, which is included in Windows 10 (version 1903 and later), Windows 11 and Windows Server 2022 and later.  
Works for deploys against SQL Server 2012 or higher

### Known Issues

Not at feature parity with ISDeploymentWizard.exe. Unsupported wizard options are reported as errors.
- Only supports File Source Type
- Only supports the Project Model Type
- Only supports Windows authentication

## Building
Needs Windows and the .NET SDK, or Visual Studio 2022 or later:

    dotnet build -c Release
    dotnet test

GitHub Actions builds and tests every pull request and every change to `master`.

To release, push a version tag such as `v0.4.0`. That signs the exe and creates a draft release with `ISDeploymentCmd.zip` attached, to review and publish on GitHub. To test signing without a release, run the Build workflow by hand on `master`.
