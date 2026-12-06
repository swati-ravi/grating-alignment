using System;
using System.Globalization;
using System.IO;
using System.Threading;
using MccDaq;

public class PsdLogger
{
    // ========= USER SETTINGS =========
    private const int BoardNum = 0;
    private const int SamplePeriodMs = 100;

    private const string OutDir = @"C:\Users\Public\Documents\MCC_PSD_Logs";
    private const bool Append = true;

    private static readonly DateTime RunStart = DateTime.Now;

    private static readonly string DateStamp = RunStart.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
    private static readonly string RunId = RunStart.ToString("yyyy-MM-dd-HH:mm:ss", CultureInfo.InvariantCulture);

    private static readonly string PsdFileName = $"psd_scan_{DateStamp}.txt";
    private static readonly string AngFileName = $"psd_angles_{DateStamp}.txt";


    // Backup files to a timestamped subdirectory
    private const string BackupDir = @"C:\Users\zayna\Downloads\Grating Alignment Code - EDITED\Backup";   // change to your folder
    static void BackupFiles(params string[] paths)
    {
        string dir = Path.Combine(BackupDir, DateStamp);
        Directory.CreateDirectory(dir);
        foreach (var p in paths)
            if (File.Exists(p))
                File.Copy(p, Path.Combine(dir, Path.GetFileName(p)), overwrite: true);
    }

    // PSD scale lengths (same as your legacy C# GUI)
    private const double L_PSDR = 10.04;
    private const double L_PSDD = 10.07;
    private const double L_PSDN = 10.03;

    private const double MinSumVolts = 1e-9;

    // ========= GEOMETRY CONSTANTS (MATCH YOUR MATLAB BLOCK) =========
    // Example values — replace with your chosen configuration:
    private const double thetad_deg = 57.99;
    private const double thetai_deg = 50.94;
    private const double Rd = 226.1;
    private const double Rn = 238.8;

    // ========= CHANNEL MAPPING (your baked-in mapping) =========
    private const int PSDR_X_CH = 3, PSDR_Y_CH = 2, PSDR_S_CH = 1;
    private const int PSDD_X_CH = 0, PSDD_Y_CH = 7, PSDD_S_CH = 6;
    private const int PSDN_X_CH = 9, PSDN_Y_CH = 11, PSDN_S_CH = 10;

    private static volatile bool _stopRequested = false;

    public static void Main()
    {
        CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
        Directory.CreateDirectory(OutDir);

        string psdPath = Path.Combine(OutDir, PsdFileName);
        string angPath = Path.Combine(OutDir, AngFileName);

        var board = new MccBoard(BoardNum);
        var range = Range.Bip10Volts;

        Console.CancelKeyPress += (s, e) =>
        {
            e.Cancel = true;
            _stopRequested = true;
        };

        FileMode mode = Append ? FileMode.Append : FileMode.Create;

        // Precompute trig factors used in roll formula
        double thetad = Deg2Rad(thetad_deg);
        double thetai = Deg2Rad(thetai_deg);

        double cosSum = Math.Cos(thetai) + Math.Cos(thetad);
        double sinSum = Math.Sin(thetai) + Math.Sin(thetad);

        // Baselines (match MATLAB's "...(i) - ...(1)" structure)
        bool baselineSet = false;
        double PSDN_X0 = double.NaN, PSDN_Y0 = double.NaN, PSDD_Y0 = double.NaN;

        using (var fsPsd = new FileStream(psdPath, mode, FileAccess.Write, FileShare.Read))
        using (var wPsd = new StreamWriter(fsPsd))
        using (var fsAng = new FileStream(angPath, mode, FileAccess.Write, FileShare.Read))
        using (var wAng = new StreamWriter(fsAng))

        // This uses header-onece-logic to avoid duplicate headers when appending to existing files
        {
            bool writePsdHeaders = !Append || !File.Exists(psdPath) || new FileInfo(psdPath).Length == 0;
            bool writeAngHeaders = !Append || !File.Exists(angPath) || new FileInfo(angPath).Length == 0;

            if (writePsdHeaders)
            {
                wPsd.WriteLine("PSD scan log for MATLAB importdata(...,' ',2)");
                wPsd.WriteLine("Index PSDR_X PSDR_Y PSDR_SUM PSDD_X PSDD_Y PSDD_SUM PSDN_X PSDN_Y PSDN_SUM RunID");
                wPsd.Flush();
            }

            if (writeAngHeaders)
            {
                wAng.WriteLine("Derived angles from PSD stream (arcmin). Baseline = first valid sample.");
                wAng.WriteLine("Index dYaw_arcmin dPitch_arcmin dRoll_arcmin RunID");
                wAng.Flush();
            }

            Console.WriteLine("Logging started.");
            Console.WriteLine("PSD file:   " + psdPath);
            Console.WriteLine("Angles file:" + angPath);
            Console.WriteLine("Press Ctrl+C to stop.");

            long idx = 0;

            while (!_stopRequested)
            {
                idx++;

                // --- Read volts ---
                double rXv = ReadVolts(board, range, PSDR_X_CH);
                double rYv = ReadVolts(board, range, PSDR_Y_CH);
                double rSv = ReadVolts(board, range, PSDR_S_CH);

                double dXv = ReadVolts(board, range, PSDD_X_CH);
                double dYv = ReadVolts(board, range, PSDD_Y_CH);
                double dSv = ReadVolts(board, range, PSDD_S_CH);

                double nXv = ReadVolts(board, range, PSDN_X_CH);
                double nYv = ReadVolts(board, range, PSDN_Y_CH);
                double nSv = ReadVolts(board, range, PSDN_S_CH);

                // --- Convert to "position" (same as your legacy code) ---
                double rX = (Math.Abs(rSv) > MinSumVolts) ? (L_PSDR * rXv * 0.5 / rSv) : double.NaN;
                double rY = (Math.Abs(rSv) > MinSumVolts) ? (L_PSDR * rYv * 0.5 / rSv) : double.NaN;

                double dX = (Math.Abs(dSv) > MinSumVolts) ? (L_PSDD * dXv * 0.5 / dSv) : double.NaN;
                double dY = (Math.Abs(dSv) > MinSumVolts) ? (L_PSDD * dYv * 0.5 / dSv) : double.NaN;

                double nX = (Math.Abs(nSv) > MinSumVolts) ? (L_PSDN * nXv * 0.5 / nSv) : double.NaN;
                double nY = (Math.Abs(nSv) > MinSumVolts) ? (L_PSDN * nYv * 0.5 / nSv) : double.NaN;

                // --- Set baseline once (first valid sample) ---
                if (!baselineSet && IsFinite(nX) && IsFinite(nY) && IsFinite(dY))
                {
                    PSDN_X0 = nX;
                    PSDN_Y0 = nY;
                    PSDD_Y0 = dY;
                    baselineSet = true;
                    Console.WriteLine("Baseline set at n=" + idx);
                }

                // --- Compute angles like MATLAB (arcmin) ---
                double dYaw_arcmin = double.NaN;
                double dPitch_arcmin = double.NaN;
                double dRoll_arcmin = double.NaN;

                if (baselineSet && IsFinite(nX) && IsFinite(nY) && IsFinite(dY))
                {
                    // MATLAB:
                    // dYaw = -rad2deg((PSDN_X(i)-PSDN_X(1))/(2*Rn));
                    // dPitch = rad2deg((PSDN_Y(i)-PSDN_Y(1))/(2*Rn));

                    double dYaw_deg   = -Rad2Deg((nX - PSDN_X0) / (2.0 * Rn));
                    double dPitch_deg =  Rad2Deg((nY - PSDN_Y0) / (2.0 * Rn));

                    // dPitch_DYchange = (cosd(thetai)+cosd(thetad))*deg2rad(dPitch)*Rd;
                    double dPitchRad = Deg2Rad(dPitch_deg);
                    double dPitch_DYchange = cosSum * dPitchRad * Rd;

                    // dRoll_DYchange = (PSDD_Y(i)-PSDD_Y(1)) - dPitch_DYchange;
                    double dRoll_DYchange = (dY - PSDD_Y0) - dPitch_DYchange;

                    // dRoll = -rad2deg(dRoll_DYchange/((sind(thetai)+sind(thetad))*Rd));
                    double dRoll_deg = -Rad2Deg(dRoll_DYchange / (sinSum * Rd));

                    dYaw_arcmin = dYaw_deg * 60.0;
                    dPitch_arcmin = dPitch_deg * 60.0;
                    dRoll_arcmin = dRoll_deg * 60.0;
                }

                // --- Write PSD file (10 columns) ---
                wPsd.WriteLine(string.Format(CultureInfo.InvariantCulture,
                    "{0} {1:F6} {2:F6} {3:F6} {4:F6} {5:F6} {6:F6} {7:F6} {8:F6} {9:F6} {10}",
                    idx, rX, rY, rSv, dX, dY, dSv, nX, nY, nSv, RunId));
                wPsd.Flush();

                // --- Write angles file (4 columns) ---
                wAng.WriteLine(string.Format(CultureInfo.InvariantCulture,
                    "{0} {1:F6} {2:F6} {3:F6} {4}",
                    idx, dYaw_arcmin, dPitch_arcmin, dRoll_arcmin, RunId));
                wAng.Flush();

                // --- Console status every 10 counts ---
                if (idx % 10 == 0)
                {
                    Console.WriteLine(string.Format(CultureInfo.InvariantCulture,
                        "n={0}  PSDR({1:F3},{2:F3},S={3:F3})  PSDD({4:F3},{5:F3},S={6:F3})  PSDN({7:F3},{8:F3},S={9:F3})  |  Angles[arcmin] Yaw={10:F3} Pitch={11:F3} Roll={12:F3}",
                        idx,
                        rX, rY, rSv,
                        dX, dY, dSv,
                        nX, nY, nSv,
                        dYaw_arcmin, dPitch_arcmin, dRoll_arcmin
                    ));
                }

                Thread.Sleep(SamplePeriodMs);
            }

            Console.WriteLine("Stopping. Files closed cleanly.");
        }

        BackupFiles(psdPath, angPath);
    }

    private static double ReadVolts(MccBoard board, Range range, int channel)
    {
        ushort raw;
        float volts;
        ErrorInfo st = board.AIn(channel, range, out raw);
        if (st.Value != ErrorInfo.ErrorCode.NoErrors) return double.NaN;
        board.ToEngUnits(range, raw, out volts);
        return volts;
    }

    private static bool IsFinite(double x) => !(double.IsNaN(x) || double.IsInfinity(x));
    private static double Deg2Rad(double deg) => deg * Math.PI / 180.0;
    private static double Rad2Deg(double rad) => rad * 180.0 / Math.PI;
}
