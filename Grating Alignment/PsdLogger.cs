using System;
using System.Globalization;
using System.IO;
using System.Threading;
using MccDaq;

public class PsdLogger
{
    // ========= USER SETTINGS =========
    private const int BoardNum = 0;                  // must match InstaCal board number
    private const int SamplePeriodMs = 100;          // 100 ms -> 10 Hz logging
    // Edited the output such taht it is unique for each run, to avoid overwriting previous logs.  The date/time stamp is added to the filename.
    private static readonly DateTime RunStart = DateTime.Now;

    private static readonly string DateStamp = RunStart.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
    private static readonly string RunId = RunStart.ToString("yyyy-MM-dd-HH:mm:ss", CultureInfo.InvariantCulture);
    private static readonly string OutFile = $"psd_{DateStamp}.txt";   // set this to your MATLAB filename if desired
    private const bool Append = true;               // false = overwrite, true = append

    // Backup directory for PSD logs
    private const string BackupDir = @"C:\Users\zayna\Downloads\Grating Alignment Code - EDITED\Backup";   // change to your folder
    static void BackupFiles(params string[] paths)
    {
        string dir = Path.Combine(BackupDir, DateStamp);
        Directory.CreateDirectory(dir);
        foreach (var p in paths)
            if (File.Exists(p))
                File.Copy(p, Path.Combine(dir, Path.GetFileName(p)), overwrite: true);
    }

    // PSD scale lengths (from your original C# timer code)
    private const double L_PSDR = 10.04; // "PSPD1" in your old code
    private const double L_PSDD = 10.07; // "PSPD2"
    private const double L_PSDN = 10.03; // "PSPD3"

    // Protect divide-by-zero (low light)
    private const double MinSumVolts = 1e-9;

    // ========= CHANNEL MAPPING (from excel wiring table) =========
    // Interpreting A,B,C as PSDR, PSDD, PSDN respectively:
    // PSDR (A): X=ACH3, Y=ACH2, SUM=ACH1
    // PSDD (B): X=ACH0, Y=ACH7, SUM=ACH6
    // PSDN (C): X=ACH9, Y=ACH11, SUM=ACH10
    private const int PSDR_X_CH = 3;
    private const int PSDR_Y_CH = 2;
    private const int PSDR_S_CH = 1;

    private const int PSDD_X_CH = 0;
    private const int PSDD_Y_CH = 7;
    private const int PSDD_S_CH = 6;

    private const int PSDN_X_CH = 9;
    private const int PSDN_Y_CH = 11;
    private const int PSDN_S_CH = 10;

    public static void Main()
    {
        // Ensure '.' decimal separator in output (MATLAB-friendly)
        CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;

        var board = new MccBoard(BoardNum);
        var range = Range.Bip10Volts;
        
        
        FileMode mode = Append ? FileMode.Append : FileMode.Create;
        using var fs = new FileStream(OutFile, mode, FileAccess.Write, FileShare.Read);
        using var w = new StreamWriter(fs);

        // EXACTLY TWO HEADER LINES (because MATLAB uses importdata(...,2))
        // This uses header-logic to avoid duplicate headers
        {
            bool writeHeaders = !Append || !File.Exists(OutFile) || new FileInfo(OutFile).Length == 0;
            if (writeHeaders)
            {
                w.WriteLine("PSD scan log for MATLAB importdata(...,' ',2)  (Col1=Index; Col2-10 match legacy script)");
                w.WriteLine("Index PSDR_X PSDR_Y PSDR_SUM PSDD_X PSDD_Y PSDD_SUM PSDN_X PSDN_Y PSDN_SUM RunID");
            }

            Console.WriteLine("Logging started.");
            Console.WriteLine($"Output: {Path.GetFullPath(OutFile)}");
            Console.WriteLine("Press Ctrl+C to stop.");

            long idx = 0;

            Console.CancelKeyPress += (s, e) =>
            {
                e.Cancel = true; // keep control to flush/close
                _stopRequested = true;
            };

            while (!_stopRequested)
            {
                idx++;

                // Read raw voltages (engineering units)
                double PSDR_Xv = ReadVolts(board, range, PSDR_X_CH);
                double PSDR_Yv = ReadVolts(board, range, PSDR_Y_CH);
                double PSDR_Sv = ReadVolts(board, range, PSDR_S_CH);

                double PSDD_Xv = ReadVolts(board, range, PSDD_X_CH);
                double PSDD_Yv = ReadVolts(board, range, PSDD_Y_CH);
                double PSDD_Sv = ReadVolts(board, range, PSDD_S_CH);

                double PSDN_Xv = ReadVolts(board, range, PSDN_X_CH);
                double PSDN_Yv = ReadVolts(board, range, PSDN_Y_CH);
                double PSDN_Sv = ReadVolts(board, range, PSDN_S_CH);

                // Convert to "position" using legacy formula:
                // x = L * engX * 0.5 / engSum
                // y = L * engY * 0.5 / engSum
                double PSDR_X = (Math.Abs(PSDR_Sv) > MinSumVolts) ? (L_PSDR * PSDR_Xv * 0.5 / PSDR_Sv) : double.NaN;
                double PSDR_Y = (Math.Abs(PSDR_Sv) > MinSumVolts) ? (L_PSDR * PSDR_Yv * 0.5 / PSDR_Sv) : double.NaN;

                double PSDD_X = (Math.Abs(PSDD_Sv) > MinSumVolts) ? (L_PSDD * PSDD_Xv * 0.5 / PSDD_Sv) : double.NaN;
                double PSDD_Y = (Math.Abs(PSDD_Sv) > MinSumVolts) ? (L_PSDD * PSDD_Yv * 0.5 / PSDD_Sv) : double.NaN;

                double PSDN_X = (Math.Abs(PSDN_Sv) > MinSumVolts) ? (L_PSDN * PSDN_Xv * 0.5 / PSDN_Sv) : double.NaN;
                double PSDN_Y = (Math.Abs(PSDN_Sv) > MinSumVolts) ? (L_PSDN * PSDN_Yv * 0.5 / PSDN_Sv) : double.NaN;

                // WRITE DATA IN THE EXACT COLUMN ORDER MATLAB EXPECTS:
                // Col1 = index
                // Col2-4 = PSDR_X, PSDR_Y, PSDR_SUM
                // Col5-7 = PSDD_X, PSDD_Y, PSDD_SUM
                // Col8-10 = PSDN_X, PSDN_Y, PSDN_SUM
                w.WriteLine(
                    $"{idx} " +
                    $"{PSDR_X:F6} {PSDR_Y:F6} {PSDR_Sv:F6} " +
                    $"{PSDD_X:F6} {PSDD_Y:F6} {PSDD_Sv:F6} " +
                    $"{PSDN_X:F6} {PSDN_Y:F6} {PSDN_Sv:F6} " +
                    $"{runId}"
                );

                // Flush so MATLAB can read while running (optional but handy)
                w.Flush();

                // Console status
                if (idx % 10 == 0)
                {
                    Console.WriteLine(
                        $"n={idx}  " +
                        $"PSDR({PSDR_X:F3},{PSDR_Y:F3},S={PSDR_Sv:F3})  " +
                        $"PSDD({PSDD_X:F3},{PSDD_Y:F3},S={PSDD_Sv:F3})  " +
                        $"PSDN({PSDN_X:F3},{PSDN_Y:F3},S={PSDN_Sv:F3})"
                    );
                }

                Thread.Sleep(SamplePeriodMs);
            }   
        
            Console.WriteLine("Stopping. File closed cleanly.");
        }
        
        BackupFiles(outPath);
    }

    private static volatile bool _stopRequested = false;

    private static double ReadVolts(MccBoard board, Range range, int channel)
    {
        ushort raw;
        float volts;

        ErrorInfo st = board.AIn(channel, range, out raw);
        if (st.Value != ErrorInfo.ErrorCode.NoErrors)
        {
            // If desired, throw instead. For logging, we return NaN.
            return double.NaN;
        }

        board.ToEngUnits(range, raw, out volts);
        return volts;
    }
}