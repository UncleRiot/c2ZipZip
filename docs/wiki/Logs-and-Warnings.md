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
