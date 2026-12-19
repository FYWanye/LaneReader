using System;
using System.Drawing;
using System.IO;
using System.IO.Compression;
using System.Reflection;
using System.Text;
using LaneReader;

internal static class SkinImportTests
{
    private static int failures;

    private static int Main(string[] args)
    {
        if (args.Length > 0)
        {
            RealArchiveProbe(args[0]);
            return failures == 0 ? 0 : 1;
        }
        Run("PNG file selects its containing skin folder", PngFileSelectsContainingFolder);
        Run("OSK archive imports and loads its mania images", OskArchiveImportsAndLoads);
        Run("S-style key images fill the last two lanes", SKeyImagesFillLastLanes);
        Run("Explicit skin does not mix unrelated fallback assets", ExplicitSkinDoesNotMixFallbacks);
        Run("Tall hold textures use a bounded render tile", TallHoldTextureUsesBoundedTile);
        Console.WriteLine(failures == 0 ? "PASS" : "FAIL: " + failures);
        return failures == 0 ? 0 : 1;
    }

    private static void RealArchiveProbe(string path)
    {
        Run("Import selected skin source", delegate
        {
            string error;
            string imported = OsuSkinImporter.ImportSelection(path, out error);
            Assert(!string.IsNullOrEmpty(imported), error);
            string loadError;
            using (OsuSkin skin = OsuSkin.Load(imported, new string[0], out loadError))
            {
                int notes = 0;
                for (int i = 0; i < 4; i++) if (skin.Notes[i] != null) notes++;
                Assert(skin.Valid && notes > 0, "imported skin did not load note images: " + loadError);
                Console.WriteLine("IMPORTED " + imported);
                Console.WriteLine("NAME " + skin.Name + " NOTES " + notes + "/4");
            }
        });
    }

    private static void PngFileSelectsContainingFolder()
    {
        string root = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "skin_png_test_" + Guid.NewGuid().ToString("N"));
        try
        {
            Directory.CreateDirectory(root);
            string png = Path.Combine(root, "mania-note1.png");
            using (Bitmap bitmap = new Bitmap(2, 2))
                bitmap.Save(png, System.Drawing.Imaging.ImageFormat.Png);

            var candidates = OsuSkin.Discover(png);
            Assert(candidates.Count > 0, "no skin folder was discovered");
            Assert(string.Equals(Path.GetFullPath(candidates[0]), Path.GetFullPath(root),
                    StringComparison.OrdinalIgnoreCase),
                "first candidate was \"" + candidates[0] + "\", expected \"" + root + "\"");
        }
        finally
        {
            if (Directory.Exists(root)) Directory.Delete(root, true);
        }
    }

    private static void OskArchiveImportsAndLoads()
    {
        string root = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "skin_osk_test_" + Guid.NewGuid().ToString("N"));
        string imported = null;
        try
        {
            string source = Path.Combine(root, "WhiteBlocks");
            Directory.CreateDirectory(source);
            File.WriteAllText(Path.Combine(source, "skin.ini"), "[Mania]\r\nHitPosition: 333\r\n");
            using (Bitmap bitmap = new Bitmap(2, 2))
                bitmap.Save(Path.Combine(source, "mania-note1.png"), System.Drawing.Imaging.ImageFormat.Png);

            string archive = Path.Combine(root, "WhiteBlocks.osk");
            CreateArchive(archive, source);
            string importError;
            string directImport = OsuSkinImporter.ImportArchive(archive, out importError);
            Assert(!string.IsNullOrEmpty(directImport), "archive import failed: " + importError);
            var candidates = OsuSkin.Discover(archive);
            Assert(candidates.Count > 0, "no skin folder was discovered from the OSK");
            imported = candidates[0];
            Assert(File.Exists(Path.Combine(imported, "skin.ini")),
                "imported candidate does not contain skin.ini: " + imported);

            string error;
            using (OsuSkin skin = OsuSkin.Load(imported, new string[0], out error))
            {
                Assert(skin.Valid, "imported skin is invalid: " + error);
                Assert(skin.HitPosition == 333,
                    "imported HitPosition was " + skin.HitPosition + ", expected 333");
                Assert(skin.Notes[0] != null, "imported mania-note1.png was not loaded");
            }
        }
        finally
        {
            if (!string.IsNullOrEmpty(imported) &&
                (imported.StartsWith(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "LaneReader", "Skins"),
                        StringComparison.OrdinalIgnoreCase) ||
                 imported.StartsWith(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "LaneReader", "Skins"),
                        StringComparison.OrdinalIgnoreCase) ||
                 imported.StartsWith(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "Skins"),
                        StringComparison.OrdinalIgnoreCase)) &&
                Directory.Exists(imported))
                Directory.Delete(imported, true);
            if (Directory.Exists(root)) Directory.Delete(root, true);
        }
    }

    private static void SKeyImagesFillLastLanes()
    {
        string root = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "skin_key_s_test_" + Guid.NewGuid().ToString("N"));
        try
        {
            Directory.CreateDirectory(root);
            using (Bitmap bitmap = new Bitmap(2, 2))
            {
                bitmap.Save(Path.Combine(root, "mania-keyS.png"), System.Drawing.Imaging.ImageFormat.Png);
                bitmap.Save(Path.Combine(root, "mania-keySD.png"), System.Drawing.Imaging.ImageFormat.Png);
            }

            string error;
            using (OsuSkin skin = OsuSkin.Load(root, new string[0], out error))
            {
                Assert(skin.Keys[2] != null, "mania-keyS.png did not fill lane 3");
                Assert(skin.KeysD[2] != null, "mania-keySD.png did not fill lane 3 pressed state");
            }
        }
        finally
        {
            if (Directory.Exists(root)) Directory.Delete(root, true);
        }
    }

    private static void ExplicitSkinDoesNotMixFallbacks()
    {
        string root = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "skin_isolated_test_" + Guid.NewGuid().ToString("N"));
        try
        {
            Directory.CreateDirectory(root);
            using (Bitmap bitmap = new Bitmap(2, 2))
                bitmap.Save(Path.Combine(root, "mania-note1.png"), System.Drawing.Imaging.ImageFormat.Png);

            var candidates = OsuSkin.Discover(root);
            Assert(candidates.Count == 1,
                "explicit skin mixed in " + (candidates.Count - 1) + " unrelated fallback folder(s)");
        }
        finally
        {
            if (Directory.Exists(root)) Directory.Delete(root, true);
        }
    }

    private static void TallHoldTextureUsesBoundedTile()
    {
        string root = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "skin_tall_hold_test_" + Guid.NewGuid().ToString("N"));
        string settings = Path.Combine(root, "overlay.ini");
        OverlayForm overlay = null;
        try
        {
            Directory.CreateDirectory(root);
            using (Bitmap head = new Bitmap(32, 16))
            {
                using (Graphics g = Graphics.FromImage(head)) g.Clear(Color.White);
                head.Save(Path.Combine(root, "mania-note1.png"), System.Drawing.Imaging.ImageFormat.Png);
            }
            using (Bitmap hold = new Bitmap(138, 40000, System.Drawing.Imaging.PixelFormat.Format32bppArgb))
            {
                using (Graphics g = Graphics.FromImage(hold))
                    g.FillRectangle(Brushes.White, 60, 0, 18, hold.Height);
                hold.Save(Path.Combine(root, "mania-note1L.png"), System.Drawing.Imaging.ImageFormat.Png);
            }
            File.WriteAllText(settings,
                "source=live\r\nskinPath=" + root + "\r\nuseSkin=1\r\nskinSync=1\r\nw=480\r\nh=760\r\n");

            overlay = new OverlayForm(settings);
            Type type = typeof(OverlayForm);
            FieldInfo skinField = type.GetField("skin", BindingFlags.Instance | BindingFlags.NonPublic);
            OsuSkin loadedSkin = (OsuSkin)skinField.GetValue(overlay);
            Assert(loadedSkin.NotesL[0] != null, "raw hold texture was not loaded");
            Assert(loadedSkin.NotesL[0].Height <= 256,
                "raw hold texture stayed at " + loadedSkin.NotesL[0].Width + "x" + loadedSkin.NotesL[0].Height);
            type.GetMethod("EnsureSurfaces", BindingFlags.Instance | BindingFlags.NonPublic)
                .Invoke(overlay, new object[] { 480, 760 });
            type.GetMethod("RebuildStaticLayer", BindingFlags.Instance | BindingFlags.NonPublic)
                .Invoke(overlay, new object[] { 480, 760 });

            FieldInfo field = type.GetField("cNotesL", BindingFlags.Instance | BindingFlags.NonPublic);
            Bitmap[] tiles = (Bitmap[])field.GetValue(overlay);
            Assert(tiles[0] != null, "hold body tile was not created");
            Assert(tiles[0].Height <= 128,
                "tall hold texture produced a " + tiles[0].Width + "x" + tiles[0].Height + " bitmap");
        }
        finally
        {
            if (overlay != null)
            {
                typeof(OverlayForm).GetMethod("DisposeCaches", BindingFlags.Instance | BindingFlags.NonPublic)
                    .Invoke(overlay, null);
                FieldInfo skinField = typeof(OverlayForm).GetField("skin", BindingFlags.Instance | BindingFlags.NonPublic);
                OsuSkin skin = skinField == null ? null : skinField.GetValue(overlay) as OsuSkin;
                if (skin != null) skin.Dispose();
                overlay.Dispose();
            }
            if (File.Exists(settings)) File.Delete(settings);
            if (Directory.Exists(root)) Directory.Delete(root, true);
        }
    }

    private static void CreateArchive(string archivePath, string sourceDirectory)
    {
        using (FileStream stream = File.Create(archivePath))
        using (ZipArchive archive = new ZipArchive(stream, ZipArchiveMode.Create))
        {
            byte[] ini = Encoding.UTF8.GetBytes("[Mania]\r\nHitPosition: 333\r\n");
            ZipArchiveEntry iniEntry = archive.CreateEntry("WhiteBlocks/skin.ini");
            using (Stream output = iniEntry.Open()) output.Write(ini, 0, ini.Length);

            ZipArchiveEntry pngEntry = archive.CreateEntry("WhiteBlocks/mania-note1.png");
            using (Stream output = pngEntry.Open())
            using (FileStream input = File.OpenRead(Path.Combine(sourceDirectory, "mania-note1.png")))
                input.CopyTo(output);
        }
    }

    private static void Assert(bool condition, string message)
    {
        if (!condition) throw new Exception(message);
    }

    private static void Run(string name, Action test)
    {
        try
        {
            test();
            Console.WriteLine("PASS " + name);
        }
        catch (Exception ex)
        {
            failures++;
            Console.WriteLine("FAIL " + name + ": " + ex);
        }
    }
}
