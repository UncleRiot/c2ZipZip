# Storage

A storage is a target for backups: a folder, a hard disk or a mounted cloud drive.

## Add a storage

![Choosing the type of storage](images/storage-wizard.png)

Choose **Storage → Add**, then:

1. **Type**: *Folder*, *Hard disk* or *Cloud*
2. **Name** and description
3. **Path** (or drive) and **maximum ZIP size** (0.1 to 100 GB). The size applies to compressed backups; a change only affects new ZIP files.

The list shows whether a storage is *Online*, *Offline* or has the *Wrong target* (a different target is at this path; nothing is written then).

## Change or move a storage

**Edit** opens the storage. **Change path…** offers two ways:

- **Take the data along**: copies everything to the new place, checks the copy and only then deletes the old one
- **Change the path only**: the data is already there, for example after a drive letter changed

Removing a storage does not delete existing backups.

## Backup sets

Double-click a storage to see what it holds.

![Backup sets of a storage](images/backup-sets.png)

- **Contents** shows the files of a set
- **Expire** permanently deletes the selected sets. If other sets depend on them, you are asked what to delete, and you are warned if no complete full backup would remain.

## Inventory

**Inventory** reads the backups on a storage and completes the catalog, for example on a new computer. It takes the catalog copy from the target or rebuilds it from the files. Nothing is changed at the target. After a rebuild, the next run is a full backup.
