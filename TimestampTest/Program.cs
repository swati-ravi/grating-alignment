using System;
using System.Globalization;
using System.IO;

class Program
{
    private const bool Append = true;                 // false = overwrite, true = append
    private const string OutDir = ".";

    // Order matters: RunStart first, then DateStamp and RunId, then everything that uses them.
    private static readonly DateTime RunStart = DateTime.Now;
    private static readonly string DateStamp = RunStart.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
    private static readonly string RunId = RunStart.ToString("yyyy-MM-dd-HH:mm:ss", CultureInfo.InvariantCulture);

    private static readonly string OutFile = $"psd_{DateStamp}.txt";
    private static readonly string PsdFileName = $"psd_scan_{DateStamp}.txt";
    private static readonly string AngFileName = $"psd_angles_{DateStamp}.txt";

    private static readonly string OutPath = Path.Combine(OutDir, OutFile);
    private static readonly string PsdPath = Path.Combine(OutDir, PsdFileName);
    private static readonly string AngPath = Path.Combine(OutDir, AngFileName);

    // For the test, the backup folder sits inside the project folder.
    // In the real programs, use your full path instead.
    private static readonly string BackupDir = Path.Combine(OutDir, "Backup");

    static void Main()
    {
        TestPsdLogger();
        BackupFiles(OutPath);                 // writers are closed by now

        TestPsdLoggerWithCalc();
        BackupFiles(PsdPath, AngPath);        // writers are closed by now
    }

    static void BackupFiles(params string[] paths)
    {
        try
        {
            string dir = Path.Combine(BackupDir, DateStamp);
            Directory.CreateDirectory(dir);
            foreach (var p in paths)
            {
                if (File.Exists(p))
                {
                    string dest = Path.Combine(dir, Path.GetFileName(p));
                    File.Copy(p, dest, overwrite: true);
                    Console.WriteLine($"  Backed up: {Path.GetFullPath(dest)}");
                }
            }
        }
        catch (Exception ex)
        {
            Console.WriteLine($"  WARNING: backup failed: {ex.Message}");
        }
    }

    // Mirrors PsdLogger.cs: single output file
    static void TestPsdLogger()
    {
        bool writeHeaders = !Append || !File.Exists(OutPath) || new FileInfo(OutPath).Length == 0;
        FileMode mode = Append ? FileMode.Append : FileMode.Create;
        using var fs = new FileStream(OutPath, mode, FileAccess.Write, FileShare.Read);
        using var w = new StreamWriter(fs);

        if (writeHeaders)
        {
            w.WriteLine("PSD scan log for MATLAB readtable (Col1=Index; Col2-10 match legacy script; Col11=RunID)");
            w.WriteLine("Index PSDR_X PSDR_Y PSDR_SUM PSDD_X PSDD_Y PSDD_SUM PSDN_X PSDN_Y PSDN_SUM RunID");
        }

        Console.WriteLine("PsdLogger test");
        Console.WriteLine($"  Output: {Path.GetFullPath(OutPath)}");
        Console.WriteLine($"  RunId:  {RunId}");

        for (int i = 0; i < 5; i++)
            w.WriteLine($"{i} 0.1 0.2 0.3 0.1 0.2 0.3 0.1 0.2 0.3 {RunId}");
    }

    // Mirrors psdloggerwithcalc.cs: PSD file + Angles file
    static void TestPsdLoggerWithCalc()
    {
        bool writePsdHeader = !Append || !File.Exists(PsdPath) || new FileInfo(PsdPath).Length == 0;
        bool writeAngHeader = !Append || !File.Exists(AngPath) || new FileInfo(AngPath).Length == 0;
        FileMode mode = Append ? FileMode.Append : FileMode.Create;

        using (var fsPsd = new FileStream(PsdPath, mode, FileAccess.Write, FileShare.Read))
        using (var wPsd = new StreamWriter(fsPsd))
        using (var fsAng = new FileStream(AngPath, mode, FileAccess.Write, FileShare.Read))
        using (var wAng = new StreamWriter(fsAng))
        {
            if (writePsdHeader)
            {
                wPsd.WriteLine("PSD scan log for MATLAB readtable");
                wPsd.WriteLine("Index PSDR_X PSDR_Y PSDR_SUM PSDD_X PSDD_Y PSDD_SUM PSDN_X PSDN_Y PSDN_SUM RunID");
            }
            if (writeAngHeader)
            {
                wAng.WriteLine("Derived angles from PSD stream (arcmin). Baseline = first valid sample.");
                wAng.WriteLine("Index dYaw_arcmin dPitch_arcmin dRoll_arcmin RunID");
            }

            Console.WriteLine("PsdLoggerWithCalc test");
            Console.WriteLine($"  PSD file:    {Path.GetFullPath(PsdPath)}");
            Console.WriteLine($"  Angles file: {Path.GetFullPath(AngPath)}");
            Console.WriteLine($"  RunId:       {RunId}");

            for (int i = 0; i < 5; i++)
            {
                wPsd.WriteLine($"{i} 0.1 0.2 0.3 0.1 0.2 0.3 0.1 0.2 0.3 {RunId}");
                wAng.WriteLine($"{i} 0.0 0.0 0.0 {RunId}");
            }
        }   // all four writers/streams are closed here
    }
}