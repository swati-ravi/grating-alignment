# Grating Alignment Code
Grating alignment code for REDSoX and GOSoX 

Authors: Swati Ravi, Zaynab Abdul-Kareem

---
# Overview
This C# logging program is used as part of the  Laser Metrology System used to test grating alignment for the REDSoX instrument. It has been edited such that both programs append to existing data instead of overwriting it, timestamp every run, and back up each day's data.
 
## Contents
 
- [Programs](#programs)
- [What changed](#what-changed)
- [Configuration](#configuration)
- [Output files](#output-files)
- [Header-once logic](#header-once-logic)
- [Backups](#backups)
- [Using the data in MATLAB](#using-the-data-in-matlab)
- [Testing](#testing)
- [Known limitations](#known-limitations)
 
## Programs
 
| File | What it does |
|---|---|
| `PsdLogger.cs` | Reads voltages from different positions on the PSD as decimal values, converts them to positions, and writes the position data in a format MATLAB can read. |
| `psdloggerwithcalc.cs` | Calculates angles using trigonometry and logs them to an **Angles file**. Logs the PSD data to a **PSD file**. |
 
## What changed
 
### Both programs
 
| Change | Description |
|---|---|
| Append mode | Data is added after past data. Nothing is wiped when `Append = true`. |
| Header-once logic | Headers are written only when a file is new or empty, so appended runs have no repeated headers. See [below](#header-once-logic). |
| `RunStart` | Captures the start time once, so all other timestamps come from the same instant. |
| `DateStamp` | Built from `RunStart`. Format: `yyyy-MM-dd`. Used in data filenames and to name the daily backup folder. |
| `RunId` | Built from `RunStart`. Format: `yyyy-MM-dd-HH:mm:ss` (24-hour time). Added as the **last column** of every data row and header line, so each run can be told apart. |
| `BackupFiles` helper | Copies the day's files into a dated folder inside a backup folder. See [Backups](#backups). |
 
### `PsdLogger.cs`
 
- `OutFile`: changed from `const` to `static readonly`.
 
### `psdloggerwithcalc.cs`
 
- `PsdFileName`: changed from `const` to `static readonly`.
- `AngFileName`: changed from `const` to `static readonly`.
 
### Why `const` became `static readonly`
 
A `const` is fixed at compile time, so it cannot hold a value that is only known when the program runs, such as today's date. A `static readonly` field is assigned once at startup and cannot change afterward, so it behaves like a constant but can be calculated. That is what allows the run date to appear in the filenames.
 
```csharp
// Order matters: static fields initialize top to bottom.
private static readonly DateTime RunStart = DateTime.Now;
private static readonly string DateStamp = RunStart.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
private static readonly string RunId     = RunStart.ToString("yyyy-MM-dd-HH:mm:ss", CultureInfo.InvariantCulture);
 
// Fields that use DateStamp must come after it.
private static readonly string PsdFileName = $"psd_scan_{DateStamp}.txt";
private static readonly string AngFileName = $"psd_angles_{DateStamp}.txt";
```
 
`using System.Globalization;` is required. `InvariantCulture` keeps the colons in the time format independent of the computer's regional settings.
 
## Configuration
 
| Setting | Where | Meaning |
|---|---|---|
| `Append` | top of each program | `false` = overwrite the files each run, `true` = append. Keep it set the same way in both programs so their files stay aligned. |
| `OutDir` | top of each program | Folder the data files are written to. |
| `BackupDir` | top of each program | Folder the daily backups are written to. Choose any folder you like. |
 
## Output files
 
One set of files is created per day, and every run that day is appended to it.
 
| Program | File | Columns |
|---|---|---|
| `PsdLogger.cs` | `psd_<yyyy-MM-dd>.txt` (name set by `OutFile`) | `Index PSDR_X PSDR_Y PSDR_SUM PSDD_X PSDD_Y PSDD_SUM PSDN_X PSDN_Y PSDN_SUM RunID` (11) |
| `psdloggerwithcalc.cs` | `psd_scan_<yyyy-MM-dd>.txt` | `Index PSDR_X PSDR_Y PSDR_SUM PSDD_X PSDD_Y PSDD_SUM PSDN_X PSDN_Y PSDN_SUM RunID` (11) |
| `psdloggerwithcalc.cs` | `psd_angles_<yyyy-MM-dd>.txt` | `Index dYaw_arcmin dPitch_arcmin dRoll_arcmin RunID` (5) |
 
Each file starts with two header lines (a description, then the column names), followed by space-delimited data rows. The `RunID` column is the same for every row in a run and differs between runs.
 
Filenames use the date only. Windows does not allow `:` in filenames, so the time appears only inside the files, in `RunID`.
 
Example rows:
 
```
0 0.1 0.2 0.3 0.1 0.2 0.3 0.1 0.2 0.3 2026-11-26-14:19:48
1 0.1 0.2 0.3 0.1 0.2 0.3 0.1 0.2 0.3 2026-11-26-14:19:48
```

## Header-once logic
 
Headers are written only when the file is new or empty. Each program computes a boolean for each file (`writeHeaders`, `writePsdHeaders`, `writeAngHeaders`) **before** the file is opened:
 
```csharp
bool writeHeaders = !Append || !File.Exists(OutPath) || new FileInfo(OutPath).Length == 0;
```
 
The header is written if **any** of the three conditions is true:
 
| Condition | True when | Why |
|---|---|---|
| `!Append` | Overwrite mode is on | The file is wiped each run, so it always needs a header. |
| `!File.Exists(path)` | The file does not exist | A new file, such as the first run of a new day, needs a header. |
| `new FileInfo(path).Length == 0` | The file exists but is empty | An empty file needs a header. |
 
Conditions are checked left to right and stop at the first true one. If `!Append` is true, the other two are not checked, and if the file does not exist, the `FileInfo` check is never reached. That order is required: calling `FileInfo.Length` on a missing file throws an error.
 
The boolean must be computed before the file is opened, because opening in `FileMode.Create` empties the file, and an emptied file would then look new.
 
## Backups
 
`BackupFiles` is a helper added to each program. It copies that day's data files into a dated subfolder of the backup folder:
 
```
Backup/
  2026-11-26/
    psd_2026-11-26.txt          (PsdLogger.cs)
    psd_scan_2026-11-26.txt     (psdloggerwithcalc.cs)
    psd_angles_2026-11-26.txt   (psdloggerwithcalc.cs)
  2026-11-27/
    ...
```
 
- The call runs **after the file writers are closed**, so the copy contains every row.
- Running the program again on the same day **overwrites** that day's backup with the updated file, so each daily folder holds the latest version of the day's data.
- Each day gets its own folder. Both programs share the same folder, since their filenames differ.
- A run that crosses midnight is backed up under the date it started, because `DateStamp` is fixed at startup.
- If the backup fails (for example, the folder's drive is unavailable), a warning is printed and the program does not crash.
 
## Using the data in MATLAB
 
`RunID` is text, not a number. `importdata(file, ' ', 2)` is built for all-numeric data and will not read these files correctly. Use `readtable` instead, which handles mixed columns:
 
```matlab
T = readtable('psd_scan_2026-11-26.txt', 'NumHeaderLines', 1, 'Delimiter', ' ');
size(T)                                   % [rows 11]
vals = T{:, 1:10};                        % numeric columns as a matrix
runs = unique(string(T.RunID))            % one entry per run
t = datetime(runs, 'InputFormat', 'yyyy-MM-dd-HH:mm:ss')   % start times as datetimes
oneRun = T(string(T.RunID) == runs(1), :);                  % rows from the first run
 
B = readtable('psd_angles_2026-11-26.txt', 'NumHeaderLines', 1, 'Delimiter', ' ');
angles = B{:, 1:4};                       % Index, dYaw, dPitch, dRoll
```
 
`NumHeaderLines` is `1` because the second header line (the column names) is used as the variable names.
 
If the columns look wrong, check `T.Properties.VariableNames` and `head(T)`. A column-count mismatch usually means a data row is missing its `RunId`.
 
## Testing
 
No PSD or board was available, so the file logic was tested with throwaway console projects that write fake rows. The sensor reading and angle calculations were not exercised.
 
**HeaderTest**
 
- Covers the PSD and Angles files (`psdloggerwithcalc.cs`) and the single output file (`PsdLogger.cs`).
- With `Append = true`, repeated runs added data after the previous data, with headers only at the top of each file.
- With `Append = false`, each run replaced all earlier data.
- Checked that the appended file imports in MATLAB with the expected size and run boundaries.
 
**TimestampTest**
 
- Same as HeaderTest, plus `RunID` and the dated filenames and backup helper.
- Confirmed one dated file set per day, runs appended with different `RunID` values, and the files readable in MATLAB (size and per-run timestamps).
- Ran on different days: each new day created a new set of dated files, and runs within a day appended to that day's files.
- The `BackupFiles` helper was tested here.
 
## Known limitations
 
- **Index restarts each run.** The `Index` column starts over at the beginning of every run, so use `RunID` (not `Index`) to tell runs apart.
- **Stopping with Ctrl+C.** If the process is killed before the writers close, the last buffered rows may be missing and the backup step is skipped for that run. A `Console.CancelKeyPress` handler that lets the loop exit cleanly would avoid this.
- **Same-drive backups.** A backup on the same drive as the data does not protect against drive failure. Keep a second copy elsewhere (cloud folder, external drive, or network drive) for data that cannot be repeated.
