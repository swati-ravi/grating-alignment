// Test 1: PSD + Angles files
{
    const bool Append = true;
    string psdPath = "test_psd.txt";
    string angPath = "test_ang.txt";

    bool writePsdHeader = !Append || !File.Exists(psdPath) || new FileInfo(psdPath).Length == 0;
    bool writeAngHeader = !Append || !File.Exists(angPath) || new FileInfo(angPath).Length == 0;

    using (var wPsd = new StreamWriter(psdPath, Append))
    using (var wAng = new StreamWriter(angPath, Append))
    {
        if (writePsdHeader)
        {
            wPsd.WriteLine("PSD scan log for MATLAB importdata(...,' ',2)");
            wPsd.WriteLine("Index PSDR_X PSDR_Y ...");
        }
        if (writeAngHeader)
        {
            wAng.WriteLine("Derived angles from PSD stream (arcmin). Baseline = first valid sample.");
            wAng.WriteLine("Index dYaw_arcmin dPitch_arcmin dRoll_arcmin");
        }

        for (int i = 0; i < 5; i++)
        {
            wPsd.WriteLine($"{i} 0.1 0.2 0.3 0.1 0.2 0.3 0.1 0.2 0.3");
            wAng.WriteLine($"{i} 0.0 0.0 0.0");
        }
    }
}

// Test 2: single output file (first program)
{
    const bool Append = true;
    const string OutFile = "test_out.txt";

    bool writeHeaders = !Append || !File.Exists(OutFile) || new FileInfo(OutFile).Length == 0;
    FileMode mode = Append ? FileMode.Append : FileMode.Create;
    using var fs = new FileStream(OutFile, mode, FileAccess.Write, FileShare.Read);
    using var w = new StreamWriter(fs);

    if (writeHeaders)
    {
        w.WriteLine("PSD scan log for MATLAB importdata(...,' ',2)  (Col1=Index; Col2-10 match legacy script)");
        w.WriteLine("Index PSDR_X PSDR_Y PSDR_SUM PSDD_X PSDD_Y PSDD_SUM PSDN_X PSDN_Y PSDN_SUM");
    }

    Console.WriteLine("Logging started.");
    Console.WriteLine($"Output: {Path.GetFullPath(OutFile)}");

    for (int i = 0; i < 5; i++)
        w.WriteLine($"{i} 0.1 0.2 0.3 0.1 0.2 0.3 0.1 0.2 0.3");
}