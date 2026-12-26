using OsuGrayBackground;
using System.Drawing.Imaging;

var root = Path.Combine(Path.GetTempPath(), "osu-gray-background-test-" + Guid.NewGuid().ToString("N"));
var mapFolder = Path.Combine(root, "Songs", "test-map");
Directory.CreateDirectory(mapFolder);

try
{
    var imagePath = Path.Combine(mapFolder, "bg.png");
    using (var original = new Bitmap(24, 16))
    using (var graphics = Graphics.FromImage(original))
    {
        graphics.Clear(Color.CornflowerBlue);
        original.Save(imagePath, ImageFormat.Png);
    }
    var originalBytes = File.ReadAllBytes(imagePath);
    File.WriteAllText(Path.Combine(mapFolder, "test.osu"), "[Events]\n0,0,\"bg.png\",0,0\n");

    var backupRoot = Path.Combine(root, "backups");
    var manager = new BackgroundManager(backupRoot);
    var applied = manager.Apply(root);
    if (applied.Replaced != 1 || applied.Skipped != 0)
        throw new InvalidOperationException($"Expected one replacement, got {applied.Replaced} replaced and {applied.Skipped} skipped.");

    using (var changed = new Bitmap(imagePath))
    {
        var pixel = changed.GetPixel(0, 0);
        if (pixel.R != 128 || pixel.G != 128 || pixel.B != 128)
            throw new InvalidOperationException($"Expected #808080, got #{pixel.R:X2}{pixel.G:X2}{pixel.B:X2}.");
        if (changed.Width != 24 || changed.Height != 16)
            throw new InvalidOperationException("The original image dimensions were not preserved.");
    }

    var newMapFolder = Path.Combine(root, "Songs", "newly-loaded-map");
    Directory.CreateDirectory(newMapFolder);
    var newImagePath = Path.Combine(newMapFolder, "new-bg.png");
    using (var original = new Bitmap(12, 12))
    using (var graphics = Graphics.FromImage(original))
    {
        graphics.Clear(Color.OrangeRed);
        original.Save(newImagePath, ImageFormat.Png);
    }
    var newOriginalBytes = File.ReadAllBytes(newImagePath);
    File.WriteAllText(Path.Combine(newMapFolder, "new.osu"), "[Events]\n0,0,\"new-bg.png\",0,0\n");
    var incremental = manager.Apply(root);
    if (incremental.Replaced != 1)
        throw new InvalidOperationException($"Expected a newly added map to be detected by the next scan, got {incremental.Replaced} replacements.");
    using (var changed = new Bitmap(newImagePath))
    {
        var pixel = changed.GetPixel(0, 0);
        if (pixel.R != 128 || pixel.G != 128 || pixel.B != 128)
            throw new InvalidOperationException("The newly added map background was not changed to #808080.");
    }

    // osu! beatmap files can omit the optional x/y fields after the filename.
    var shortEventFolder = Path.Combine(root, "Songs", "short-background-event");
    Directory.CreateDirectory(shortEventFolder);
    var shortEventImagePath = Path.Combine(shortEventFolder, "short-bg.png");
    using (var original = new Bitmap(10, 10))
    using (var graphics = Graphics.FromImage(original))
    {
        graphics.Clear(Color.MediumPurple);
        original.Save(shortEventImagePath, ImageFormat.Png);
    }
    var shortEventOriginalBytes = File.ReadAllBytes(shortEventImagePath);
    File.WriteAllText(Path.Combine(shortEventFolder, "short.osu"), "[Events]\n0,0,\"short-bg.png\"\n");
    var shortEventResult = manager.Apply(root);
    if (shortEventResult.Replaced != 1)
        throw new InvalidOperationException($"Expected a three-field background event to be replaced, got {shortEventResult.Replaced} replacements.");
    using (var changed = new Bitmap(shortEventImagePath))
    {
        var pixel = changed.GetPixel(0, 0);
        if (pixel.R != 128 || pixel.G != 128 || pixel.B != 128)
            throw new InvalidOperationException("A three-field background event was not changed to #808080.");
    }

    // A fresh manager instance represents launching the app again. Loading the
    // backup manifest must leave the gray files in place until explicit restore.
    var restartedManager = new BackgroundManager(backupRoot);
    using (var stillGray = new Bitmap(imagePath))
    {
        var pixel = stillGray.GetPixel(0, 0);
        if (pixel.R != 128 || pixel.G != 128 || pixel.B != 128)
            throw new InvalidOperationException("Loading backups on a new app session unexpectedly restored the original image.");
    }

    var restored = restartedManager.RestoreAll();
    if (restored != 3 || !File.ReadAllBytes(imagePath).SequenceEqual(originalBytes) || !File.ReadAllBytes(newImagePath).SequenceEqual(newOriginalBytes) || !File.ReadAllBytes(shortEventImagePath).SequenceEqual(shortEventOriginalBytes))
        throw new InvalidOperationException($"The original image bytes were not restored exactly (restored={restored}, initial={File.ReadAllBytes(imagePath).SequenceEqual(originalBytes)}, incremental={File.ReadAllBytes(newImagePath).SequenceEqual(newOriginalBytes)}, short-event={File.ReadAllBytes(shortEventImagePath).SequenceEqual(shortEventOriginalBytes)}).");

    Console.WriteLine("PASS: initial and newly added map backgrounds are replaced with #808080, dimensions are preserved, and original bytes restore exactly.");
}
finally
{
    if (Directory.Exists(root)) Directory.Delete(root, true);
}
