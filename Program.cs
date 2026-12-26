using System.Diagnostics;
using System.Drawing.Imaging;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace OsuGrayBackground;

internal static class Program
{
    [STAThread]
    private static void Main()
    {
        ApplicationConfiguration.Initialize();
        Application.Run(new MainForm());
    }
}

internal sealed class MainForm : Form
{
    private readonly TextBox folderBox = new();
    private readonly Button browseButton = new();
    private readonly Button monitorButton = new();
    private readonly Button restoreButton = new();
    private readonly Label statusLabel = new();
    private readonly System.Windows.Forms.Timer timer = new() { Interval = 1200 };
    private readonly BackgroundManager manager = new();
    private FileSystemWatcher? mapWatcher;
    private int mapScanPending;
    private bool monitoring;
    private bool gameWasRunning;

    public MainForm()
    {
        Text = "Gray osu! backgrounds";
        Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath);
        MinimumSize = new Size(540, 270);
        Size = new Size(620, 300);
        StartPosition = FormStartPosition.CenterScreen;
        BackColor = Color.FromArgb(24, 24, 27);
        ForeColor = Color.Gainsboro;
        Font = new Font("Segoe UI", 9F);

        var title = new Label
        {
            Text = "Gray osu! backgrounds",
            Font = new Font("Segoe UI Semibold", 16F),
            AutoSize = true,
            Location = new Point(22, 18),
            ForeColor = Color.White
        };
        var subtitle = new Label
        {
            Text = "Temporarily replaces beatmap backgrounds with #808080 while osu! is open. Like rrtyui intended.",
            AutoSize = true,
            Location = new Point(24, 52),
            ForeColor = Color.Silver
        };
        var folderLabel = new Label { Text = "osu! Stable folder", AutoSize = true, Location = new Point(24, 94) };
        folderBox.SetBounds(24, 116, 440, 30);
        folderBox.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
        folderBox.BackColor = Color.FromArgb(39, 39, 43);
        folderBox.ForeColor = Color.White;
        folderBox.BorderStyle = BorderStyle.FixedSingle;
        folderBox.Text = FindOsuFolder();

        browseButton.Text = "Browse…";
        browseButton.SetBounds(474, 115, 105, 32);
        browseButton.Anchor = AnchorStyles.Top | AnchorStyles.Right;
        StyleButton(browseButton);
        browseButton.Click += (_, _) => BrowseFolder();

        monitorButton.Text = "Start monitoring";
        monitorButton.SetBounds(24, 164, 170, 36);
        StyleButton(monitorButton, true);
        monitorButton.Click += (_, _) => ToggleMonitoring();

        restoreButton.Text = "Restore originals";
        restoreButton.SetBounds(204, 164, 150, 36);
        StyleButton(restoreButton);
        restoreButton.Click += (_, _) => RestoreNow();

        statusLabel.Text = "Ready. Original images are backed up before replacement.";
        // Keep the status text in the content area, directly below the buttons.
        // It must not be bottom-anchored: resizing the window should not drag it
        // into the non-client/border area where it gets clipped.
        statusLabel.SetBounds(24, 216, 555, 22);
        statusLabel.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
        statusLabel.ForeColor = Color.LightGray;
        Controls.AddRange([title, subtitle, folderLabel, folderBox, browseButton, monitorButton, restoreButton, statusLabel]);
        timer.Tick += (_, _) => CheckGame();
        FormClosing += (_, _) =>
        {
            timer.Stop();
            mapWatcher?.Dispose();
        };
    }

    private static void StyleButton(Button button, bool primary = false)
    {
        button.FlatStyle = FlatStyle.Flat;
        button.FlatAppearance.BorderColor = primary ? Color.FromArgb(80, 130, 220) : Color.FromArgb(75, 75, 82);
        button.BackColor = primary ? Color.FromArgb(54, 105, 190) : Color.FromArgb(48, 48, 54);
        button.ForeColor = Color.White;
        button.Cursor = Cursors.Hand;
    }

    private static string FindOsuFolder()
    {
        var candidates = new[]
        {
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Games", "Osu!Stable"),
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "osu!")
        };
        return candidates.FirstOrDefault(path => File.Exists(Path.Combine(path, "osu!.exe"))) ?? candidates[0];
    }

    private void BrowseFolder()
    {
        using var dialog = new FolderBrowserDialog { Description = "Select the folder containing osu!.exe", UseDescriptionForTitle = true };
        if (Directory.Exists(folderBox.Text)) dialog.SelectedPath = folderBox.Text;
        if (dialog.ShowDialog(this) == DialogResult.OK) folderBox.Text = dialog.SelectedPath;
    }

    private void ToggleMonitoring()
    {
        if (monitoring)
        {
            timer.Stop();
            mapWatcher?.Dispose();
            mapWatcher = null;
            monitoring = false;
            monitorButton.Text = "Start monitoring";
            gameWasRunning = false;
            SetStatus("Monitoring stopped. Gray backgrounds are unchanged. Use Restore originals to revert them.");
            return;
        }

        var folder = folderBox.Text.Trim();
        if (!File.Exists(Path.Combine(folder, "osu!.exe")) || !Directory.Exists(Path.Combine(folder, "Songs")))
        {
            MessageBox.Show(this, "Choose your osu! Stable installation folder. It must contain osu!.exe and Songs.", "osu! folder not found", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }

        var consent = MessageBox.Show(this,
            "This temporarily replaces beatmap image files on disk and restores their exact original bytes when osu! closes.\n\n" +
            "Important: osu! developers have described background replacement in Stable as an unsupported workflow that only worked by chance. Ranked score submission is therefore not guaranteed.\n\n" +
            "Continue anyway?",
            "Unsupported beatmap file modification",
            MessageBoxButtons.YesNo,
            MessageBoxIcon.Warning);
        if (consent != DialogResult.Yes) return;

        monitoring = true;
        mapWatcher = new FileSystemWatcher(Path.Combine(folder, "Songs"), "*.osu")
        {
            IncludeSubdirectories = true,
            NotifyFilter = NotifyFilters.FileName | NotifyFilters.LastWrite | NotifyFilters.Size,
            EnableRaisingEvents = false
        };
        mapWatcher.Created += (_, _) => Interlocked.Exchange(ref mapScanPending, 1);
        mapWatcher.Changed += (_, _) => Interlocked.Exchange(ref mapScanPending, 1);
        mapWatcher.Renamed += (_, _) => Interlocked.Exchange(ref mapScanPending, 1);
        mapWatcher.Error += (_, _) => Interlocked.Exchange(ref mapScanPending, 1);
        mapWatcher.EnableRaisingEvents = true;
        monitorButton.Text = "Stop monitoring";
        SetStatus("Waiting for osu! Stable…");
        CheckGame();
        timer.Start();
    }

    private void CheckGame()
    {
        var running = Process.GetProcessesByName("osu!").Any(process =>
        {
            try { return string.Equals(Path.GetFullPath(process.MainModule?.FileName ?? ""), Path.GetFullPath(Path.Combine(folderBox.Text, "osu!.exe")), StringComparison.OrdinalIgnoreCase); }
            catch { return false; }
        });

        if (running)
        {
            if (!gameWasRunning)
            {
                gameWasRunning = true;
                try
                {
                    var result = manager.Apply(folderBox.Text);
                    SetStatus($"osu! detected. Replaced {result.Replaced} background(s); {result.Skipped} skipped.");
                }
                catch (Exception exception)
                {
                    SetStatus($"Could not apply backgrounds: {exception.Message}");
                }
            }
            else if (Interlocked.Exchange(ref mapScanPending, 0) != 0)
            {
                try
                {
                    var result = manager.Apply(folderBox.Text);
                    SetStatus($"New maps detected. Replaced {result.Replaced} background(s); {result.Skipped} skipped.");
                }
                catch (Exception exception)
                {
                    Interlocked.Exchange(ref mapScanPending, 1);
                    SetStatus($"Could not scan new maps: {exception.Message}");
                }
            }
        }
        else if (gameWasRunning)
        {
            gameWasRunning = false;
            SetStatus("osu! closed. Gray backgrounds are unchanged.");
        }
        else
        {
            SetStatus("Waiting for osu! Stable…");
        }
    }

    private void RestoreNow()
    {
        var restored = manager.RestoreAll();
        SetStatus($"Restored {restored} original background file(s).");
    }

    private void SetStatus(string message) => statusLabel.Text = message;
}

internal sealed class BackgroundManager
{
    private static readonly Regex BackgroundEvent = new(
        "^\\s*0\\s*,\\s*0\\s*,\\s*(?:\\\"(?<path>[^\\\"]+)\\\"|(?<path>[^,]+?))(?:\\s*,|\\s*$)",
        RegexOptions.Compiled | RegexOptions.IgnoreCase);
    private static readonly HashSet<string> SupportedExtensions = new(StringComparer.OrdinalIgnoreCase)
        { ".png", ".jpg", ".jpeg", ".bmp", ".gif" };

    private readonly string backupRoot = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "osu-gray-background", "backups");
    private readonly string manifestPath;
    private readonly List<BackupEntry> entries;

    public bool HasBackups => entries.Count > 0;

    public BackgroundManager(string? backupRootOverride = null)
    {
        if (backupRootOverride is not null)
            backupRoot = Path.GetFullPath(backupRootOverride);
        Directory.CreateDirectory(backupRoot);
        manifestPath = Path.Combine(backupRoot, "manifest.json");
        entries = LoadManifest();
    }

    public (int Replaced, int Skipped) Apply(string osuFolder)
    {
        var songsFolder = Path.GetFullPath(Path.Combine(osuFolder, "Songs"));
        var backgrounds = FindBackgrounds(songsFolder);
        var replaced = 0;
        var skipped = 0;

        foreach (var path in backgrounds)
        {
            try
            {
                if (entries.Any(entry => string.Equals(entry.OriginalPath, path, StringComparison.OrdinalIgnoreCase)))
                    continue;

                var extension = Path.GetExtension(path);
                if (!SupportedExtensions.Contains(extension)) { skipped++; continue; }

                var backupPath = Path.Combine(backupRoot, Convert.ToHexString(SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(path.ToUpperInvariant()))) + ".bak");
                File.Copy(path, backupPath, true);
                var entry = new BackupEntry(path, backupPath, File.GetLastWriteTimeUtc(path));
                entries.Add(entry);
                SaveManifest();

                var temporaryPath = path + ".osu-gray-tmp";
                try
                {
                    CreateGrayImage(path, temporaryPath, extension);
                    File.Move(temporaryPath, path, true);
                    File.SetLastWriteTimeUtc(path, entry.LastWriteTimeUtc);
                    replaced++;
                }
                finally
                {
                    if (File.Exists(temporaryPath)) File.Delete(temporaryPath);
                }
            }
            catch
            {
                skipped++;
            }
        }

        return (replaced, skipped);
    }

    public int RestoreAll()
    {
        var restored = 0;
        foreach (var entry in entries.ToArray())
        {
            try
            {
                if (File.Exists(entry.BackupPath) && Directory.Exists(Path.GetDirectoryName(entry.OriginalPath)))
                {
                    var temporaryPath = entry.OriginalPath + ".osu-gray-restore";
                    File.Copy(entry.BackupPath, temporaryPath, true);
                    File.Move(temporaryPath, entry.OriginalPath, true);
                    File.SetLastWriteTimeUtc(entry.OriginalPath, entry.LastWriteTimeUtc);
                    restored++;
                }
                entries.Remove(entry);
                SaveManifest();
                if (File.Exists(entry.BackupPath)) File.Delete(entry.BackupPath);
            }
            catch
            {
                // Keep failed entries in the manifest so the next launch can retry restoration.
            }
        }
        return restored;
    }

    private static HashSet<string> FindBackgrounds(string songsFolder)
    {
        var result = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var prefix = songsFolder.TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;
        foreach (var mapFile in Directory.EnumerateFiles(songsFolder, "*.osu", SearchOption.AllDirectories))
        {
            var inEvents = false;
            foreach (var line in File.ReadLines(mapFile))
            {
                if (line.StartsWith("[", StringComparison.Ordinal))
                {
                    inEvents = line.Trim().Equals("[Events]", StringComparison.OrdinalIgnoreCase);
                    continue;
                }
                if (!inEvents) continue;
                var match = BackgroundEvent.Match(line);
                if (!match.Success) continue;
                var relative = match.Groups["path"].Value.Trim().Replace('/', Path.DirectorySeparatorChar);
                if (!SupportedExtensions.Contains(Path.GetExtension(relative))) continue;
                var fullPath = Path.GetFullPath(Path.Combine(Path.GetDirectoryName(mapFile)!, relative));
                if (fullPath.StartsWith(prefix, StringComparison.OrdinalIgnoreCase) && File.Exists(fullPath))
                    result.Add(fullPath);
            }
        }
        return result;
    }

    private List<BackupEntry> LoadManifest()
    {
        if (!File.Exists(manifestPath)) return [];
        try { return JsonSerializer.Deserialize<List<BackupEntry>>(File.ReadAllText(manifestPath)) ?? []; }
        catch { return []; }
    }

    private void SaveManifest()
    {
        var temporaryPath = manifestPath + ".tmp";
        File.WriteAllText(temporaryPath, JsonSerializer.Serialize(entries, new JsonSerializerOptions { WriteIndented = true }));
        File.Move(temporaryPath, manifestPath, true);
    }

    private static ImageFormat GetFormat(string extension) => extension.ToLowerInvariant() switch
    {
        ".jpg" or ".jpeg" => ImageFormat.Jpeg,
        ".bmp" => ImageFormat.Bmp,
        ".gif" => ImageFormat.Gif,
        _ => ImageFormat.Png
    };

    private static void CreateGrayImage(string sourcePath, string destinationPath, string extension)
    {
        // Load from memory so GDI+ releases the original file before it is atomically replaced.
        using var sourceBytes = new MemoryStream(File.ReadAllBytes(sourcePath));
        using var source = new Bitmap(sourceBytes);
        using var gray = new Bitmap(source.Width, source.Height);
        using (var graphics = Graphics.FromImage(gray))
            graphics.Clear(Color.FromArgb(128, 128, 128));
        gray.Save(destinationPath, GetFormat(extension));
    }

    private sealed record BackupEntry(string OriginalPath, string BackupPath, DateTime LastWriteTimeUtc);
}
