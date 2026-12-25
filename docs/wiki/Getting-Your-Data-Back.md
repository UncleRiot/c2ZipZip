# Getting your data back

c2ZipZip has no restore function yet. The backups are ordinary files and ZIP archives, so you do not need the program to read them.

## Where the files are

```
<storage>\<job folder>\<date>_<time>_<type>\
```

The job folder also holds `c2zipzip-catalog.db`, a copy of the catalog. To find out which set holds a file, double-click the storage and open **Contents**.

## Plain copies (compression off)

Copy the files back with Explorer. The path below the run folder mirrors the original one: `D:\Data\a.txt` is stored as `D\Data\a.txt`.

## ZIP backups

Open the ZIP files with Explorer or a tool such as 7-Zip. A run may consist of several files (`…_001.zip`, `…_002.zip`); extract all of them.

**To get the latest state back:**

1. Extract all ZIPs of the newest **full** backup into an empty folder.
2. Extract each later **incremental** backup of that full backup, oldest first, and overwrite existing files.

Files that you deleted between these runs reappear this way.

## Very large files

A file that is too big for one ZIP is split into `name.001`, `name.002`, … Extract all parts into one folder and join them in a command prompt (`cmd`):

```
copy /b "name.iso.001"+"name.iso.002" "name.iso"
```

## Check your backups

Try a restore now and then. The written data is not verified automatically.
