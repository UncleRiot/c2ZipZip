# Getting started

## Build and run

You need Windows and the [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0).

```powershell
dotnet build c2ZipZip.slnx -c Release
```

Start `c2ZipZip.exe` from the build output folder. The program is portable: by default it keeps settings, catalog and logs next to itself, so use a folder you may write to.

## Your first backup

1. **Create a storage.** Open **Storage**, choose **Add** and follow the three steps, see [Storage](Storage).
2. **Create a job.** Open **Job Monitor** and choose **Backup** under **New Job**. Give it a name, pick the sources and check the backup settings, see [Backup jobs](Backup-Jobs).
3. **Run it.** Expand the job, select the row ending in *-Full* and choose **Run**.
4. **Read the log.** Select the entry under **Job Histories** and choose **Log**, see [Logs and warnings](Logs-and-Warnings).

The program menu (icon at the top left) holds **Settings**, the selection lists, backup and restore of the settings, and **About**.
