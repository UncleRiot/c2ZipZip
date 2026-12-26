# Logs and warnings

Every run ends as **Successful**, **With warnings**, **Failed** or **Canceled** and writes an HTML log.

![Log of a run](images/log.png)

Similar messages are grouped, for example *Skipped files and folders*. Click a group to fold it out.

## Ignoring warnings

Some warnings are expected, for example files that a running program keeps open. Each job can ignore them:

- In the log, choose **Ignore warnings…** and select the entries. Shift-click selects a range.
- Or use **Edit → Warnings** in the backup options to enter folders and patterns, or to stop warnings about open files.

![Ignore warnings](images/ignore-warnings.png)

| Pattern | Meaning |
|---|---|
| `*\Firefox\Profiles\` | folder anywhere |
| `*.db-wal` | file type |
| `C:\Data\Archive` | exactly this folder |

Ignored entries are still listed in the log under **Ignored**. A file that could not be read is **still missing from the backup**.

## Storage and ZIP files

The second tab of the log window shows the storage that was used and which ZIP files belong to the full backup and its incrementals.

![Storage and ZIP files of a backup](images/log-storage.png)

## Verify

A verify job is a row below its backup job. It runs after each backup or by hand.

- **Folder or drive:** choose what happens after each backup. Only the new backup is checked.
  - **Off**
  - **Quick:** the files are there, their size is right and the directory of each ZIP can be read. Takes little time, but does not find damaged data inside a ZIP.
  - **Checksums:** the backup is read completely and compared with the checksums taken while writing.
  - Started by hand, the last full backup and its incrementals are always compared with checksums: what is needed to restore the newest state.
- **Cloud:** rcloneWinLE (0.7.25 or newer) compares the checksum the cloud stores and downloads one ZIP per run as a sample, or everything.

The job shows a green mark only if the upload is confirmed and the verify passed. **Not completely verified** (yellow) means that something could not be checked; it is retried. In the cloud, backups made before the first verify stay yellow until they have been downloaded once or a new full backup replaces them.

A verify that was waiting or running when the program was closed does not start again by itself. It is shown as not completely verified; start it by hand, or it is made up for after the next backup.

