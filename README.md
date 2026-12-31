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
| `/CreateFolder` | `/CF` | Only create a folder, don't deploy |
| `/FolderName:<string>` | `/DF` | The folder to create, with `/CreateFolder` |
| `/Timeout:<seconds>` | `/TO` | Limit for each catalog command; 0 is no limit. The default is 600 |
| `/ModelType:Project` | `/MT` | Accepted for ISDeploymentWizard compatibility |
| `/SourceType:File` | `/ST` | Accepted for ISDeploymentWizard compatibility |
| `/Silent` | `/S` | Accepted for ISDeploymentWizard compatibility |
| `/Help` | `/?` | Show help |

Option names are not case-sensitive.

### Exit codes
| Code | Meaning |
| --- | --- |
| 0 | Success |
| 1 | The deployment or folder creation failed |
| 2 | The command line is invalid; nothing was attempted |

Version 0.3 and earlier always exited with 0, even when a deployment failed.

### Compatibility
Built on .NET 4.0.
Works for deploys against SQL Server 2012 or higher

### Known Issues

Not at feature parity with ISDeploymentWizard.exe. Unsupported wizard options are reported as errors.
- Only supports File Source Type
- Only supports the Project Model Type
- No project password option
- Only supports Windows authentication

## Tests
    dotnet test ISDeploymentCmd.Tests
