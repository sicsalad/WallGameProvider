using System.Diagnostics;
using System.IO.Compression;
using System.Reflection;
using System.Runtime.InteropServices;

namespace EasyWall.Installer;

internal static class Program
{
    private const string Marker = "EasyWall.install";

    [STAThread]
    private static int Main(string[] args)
    {
        // Used by CI to verify that single-file publishing embeds the payload.
        if (args is ["--verify-payload"])
        {
            using var payload = Assembly.GetExecutingAssembly().GetManifestResourceStream("EasyWall.Payload.zip");
            if (payload is null) return 1;
            using var zip = new ZipArchive(payload, ZipArchiveMode.Read);
            return zip.Entries.Count > 0 ? 0 : 1;
        }

        ApplicationConfiguration.Initialize();
        using var form = new Form { Text = "EasyWall telepítő", Width = 660, Height = 280, MinimumSize = new Size(600, 270), StartPosition = FormStartPosition.CenterScreen, Font = new Font("Segoe UI", 10) };
        var layout = new TableLayoutPanel { Dock = DockStyle.Fill, Padding = new Padding(18), ColumnCount = 2, RowCount = 5 };
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        for (int i = 0; i < 5; i++) layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        var title = new Label { Text = "EasyWall + WallGames", Font = new Font("Segoe UI", 18, FontStyle.Bold), AutoSize = true };
        layout.Controls.Add(title, 0, 0); layout.SetColumnSpan(title, 2);
        var description = new Label { Text = "Válaszd ki a telepítési mappát. A meglévő Data fájlok megmaradnak.", AutoSize = true, Margin = new Padding(3, 10, 3, 8) };
        layout.Controls.Add(description, 0, 1); layout.SetColumnSpan(description, 2);
        var target = new TextBox { Text = @"C:\EasyGames", Dock = DockStyle.Fill };
        var browse = new Button { Text = "Tallózás…", AutoSize = true };
        browse.Click += (_, _) => { using var dialog = new FolderBrowserDialog { SelectedPath = target.Text, Description = "EasyWall telepítési mappa" }; if (dialog.ShowDialog(form) == DialogResult.OK) target.Text = dialog.SelectedPath; };
        layout.Controls.Add(target, 0, 2); layout.Controls.Add(browse, 1, 2);
        var status = new Label { Text = "A futtatókörnyezetek és a CP210x USB driver is a csomag része.", AutoSize = true, MaximumSize = new Size(570, 0), Margin = new Padding(3, 12, 3, 10) };
        layout.Controls.Add(status, 0, 3); layout.SetColumnSpan(status, 2);
        var buttons = new FlowLayoutPanel { AutoSize = true, FlowDirection = FlowDirection.RightToLeft, Dock = DockStyle.Fill };
        var install = new Button { Text = "Telepítés", AutoSize = true };
        var cancel = new Button { Text = "Mégse", AutoSize = true };
        buttons.Controls.Add(install); buttons.Controls.Add(cancel);
        layout.Controls.Add(buttons, 0, 4); layout.SetColumnSpan(buttons, 2);
        form.Controls.Add(layout);
        bool busy = false;
        form.FormClosing += (_, e) => { if (busy) e.Cancel = true; };
        cancel.Click += (_, _) => form.Close();
        install.Click += async (_, _) =>
        {
            try
            {
                var destination = Path.GetFullPath(target.Text.Trim());
                if (string.Equals(destination.TrimEnd(Path.DirectorySeparatorChar), Path.GetPathRoot(destination)?.TrimEnd(Path.DirectorySeparatorChar), StringComparison.OrdinalIgnoreCase))
                    throw new InvalidOperationException("Ne a meghajtó gyökérkönyvtárába telepíts.");
                if (string.Equals(Path.GetFullPath(Environment.ProcessPath!), Path.Combine(destination, "EasyWall.exe"), StringComparison.OrdinalIgnoreCase))
                    throw new InvalidOperationException("A telepítő ne legyen a célmappában EasyWall.exe néven. Helyezd át például a Letöltések mappába.");
                if (Directory.Exists(destination) && Directory.EnumerateFileSystemEntries(destination).Any() && !File.Exists(Path.Combine(destination, Marker)))
                    if (MessageBox.Show(form, "A célmappa nem üres és nem korábbi EasyWall telepítés. Biztosan ide szeretnél telepíteni?", "Telepítés", MessageBoxButtons.YesNo, MessageBoxIcon.Warning) != DialogResult.Yes) return;
                busy = true; install.Enabled = browse.Enabled = target.Enabled = cancel.Enabled = false;
                status.Text = "Fájlok kibontása és telepítése…";
                await Task.Run(() => Deploy(destination));
                status.Text = "A program telepítve. Futtatókörnyezetek ellenőrzése…";
                if (MessageBox.Show(form, "Telepítsük vagy frissítsük most a csomagban lévő Microsoft Visual C++ és WebView2 futtatókörnyezetet? A Windows jóváhagyást kérhet.", "Futtatókörnyezetek", MessageBoxButtons.YesNo, MessageBoxIcon.Question) == DialogResult.Yes)
                {
                    var issues = await Task.Run(() => InstallPrerequisites(destination));
                    if (issues.Count > 0)
                        MessageBox.Show(form, string.Join("\n", issues) + "\nA Prerequisites mappából később is futtathatók a telepítők.", "Futtatókörnyezetek", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                }
                status.Text = "A telepítés befejeződött: " + destination;
                MessageBox.Show(form, "Az EasyWall az asztali ikonról indítható.\n\nA LiDAR CP210x USB driver telepítéséhez nyisd meg a Drivers mappát, és futtasd az Install-USB-Driver.cmd fájlt rendszergazdaként. A főképernyő ? gombja részletes magyar útmutatót tartalmaz.", "Telepítés befejeződött", MessageBoxButtons.OK, MessageBoxIcon.Information);
                busy = false; form.Close();
            }
            catch (Exception ex) { MessageBox.Show(form, ex.Message, "Telepítési hiba", MessageBoxButtons.OK, MessageBoxIcon.Error); status.Text = "A telepítés nem fejeződött be. Ellenőrizd a célmappát és zárd be a futó játékokat."; }
            finally { busy = false; if (!form.IsDisposed) install.Enabled = browse.Enabled = target.Enabled = cancel.Enabled = true; }
        };
        Application.Run(form);
        return 0;
    }

    private static bool IsInside(string path, string folder) =>
        Path.GetFullPath(path).StartsWith(Path.TrimEndingDirectorySeparator(Path.GetFullPath(folder)) + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase);

    private static void CheckNotRunning(string destination)
    {
        foreach (var name in new[] { "EasyWall", "WallGames" })
            foreach (var process in Process.GetProcessesByName(name))
                using (process)
                {
                    if (process.Id == Environment.ProcessId) continue;
                    string? executable = null;
                    try { executable = process.MainModule?.FileName; }
                    catch (System.ComponentModel.Win32Exception) { }
                    catch (InvalidOperationException) { }
                    if (executable != null && IsInside(executable, destination))
                        throw new InvalidOperationException("Zárd be a futó " + name + " programot a telepítés előtt.");
                }
    }

    private static void Deploy(string destination)
    {
        CheckNotRunning(destination);
        string temp = Path.Combine(Path.GetTempPath(), "EasyWallSetup-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(temp);
        try
        {
            using var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream("EasyWall.Payload.zip")
                ?? throw new InvalidOperationException("A telepítőben nincs csomag.");
            using (var zip = new ZipArchive(stream, ZipArchiveMode.Read)) zip.ExtractToDirectory(temp);
            foreach (string required in new[] { "EasyWall.exe", Marker, @"WallGames\WallGames.exe", @"Drivers\CP210x_Universal_Windows_Driver.zip" })
                if (!File.Exists(Path.Combine(temp, required))) throw new InvalidDataException("Hiányos telepítőcsomag: " + required);
            Directory.CreateDirectory(destination);
            // Never replace an existing user-data file during an update.
            foreach (var file in Directory.EnumerateFiles(temp, "*", SearchOption.AllDirectories))
            {
                var relative = Path.GetRelativePath(temp, file);
                var output = Path.Combine(destination, relative);
                Directory.CreateDirectory(Path.GetDirectoryName(output)!);
                if (relative.StartsWith("Data" + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase) && File.Exists(output)) continue;
                File.Copy(file, output, true);
            }
            Directory.CreateDirectory(Path.Combine(destination, "Data", "MiniGames", "Teams"));
            var app = Path.Combine(destination, "EasyWall.exe");
            CreateShortcut(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory), "EasyWall.lnk"), app, destination);
            CreateShortcut(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Programs), "EasyWall.lnk"), app, destination);
        }
        finally { try { Directory.Delete(temp, true); } catch { } }
    }

    private static void CreateShortcut(string link, string executable, string destination)
    {
        var shellType = Type.GetTypeFromProgID("WScript.Shell") ?? throw new InvalidOperationException("A Windows parancsikon-kezelő nem érhető el.");
        dynamic shell = Activator.CreateInstance(shellType)!;
        dynamic? shortcut = null;
        try
        {
            shortcut = shell.CreateShortcut(link);
            shortcut.TargetPath = executable; shortcut.WorkingDirectory = destination;
            shortcut.IconLocation = executable + ",0"; shortcut.Description = "EasyWall interaktív faljáték";
            shortcut.Save();
        }
        finally { if (shortcut != null) Marshal.FinalReleaseComObject(shortcut); Marshal.FinalReleaseComObject(shell); }
    }

    private static List<string> InstallPrerequisites(string destination)
    {
        var errors = new List<string>();
        foreach (var (name, arguments) in new[] { ("vc_redist.x64.exe", "/install /quiet /norestart"), ("MicrosoftEdgeWebView2RuntimeInstallerX64.exe", "/silent /install") })
        {
            try
            {
                var path = Path.Combine(destination, "Prerequisites", name);
                using var process = Process.Start(new ProcessStartInfo(path, arguments) { UseShellExecute = true })
                    ?? throw new InvalidOperationException("Nem indult el.");
                process.WaitForExit();
                if (process.ExitCode is not (0 or 1638 or 3010 or 1641))
                    errors.Add(name + ": hibakód " + process.ExitCode);
                else if (process.ExitCode is 3010 or 1641)
                    errors.Add(name + ": a Windows újraindítása szükséges.");
            }
            catch (Exception ex) { errors.Add(name + ": " + ex.Message); }
        }
        return errors;
    }
}
