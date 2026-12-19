using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Security.Cryptography;

namespace LaneReader
{
    /// <summary>
    /// Normalizes user selections into a real skin folder. OSK/ZIP packages are
    /// extracted into an app-managed cache; a PNG selection resolves to its folder.
    /// </summary>
    public static class OsuSkinImporter
    {
        private const long MaxExtractedBytes = 64L * 1024L * 1024L;

        public static string ImportSelection(string selectedPath, out string error)
        {
            error = "";
            try
            {
                if (string.IsNullOrWhiteSpace(selectedPath))
                {
                    error = "没有选择皮肤文件或文件夹";
                    return null;
                }
                string full = Path.GetFullPath(selectedPath.Trim().Trim('"'));
                if (Directory.Exists(full))
                {
                    string root = FindSkinRoot(full);
                    if (root != null) return root;
                    error = "该文件夹中没有 skin.ini 或 mania-*.png 皮肤图片";
                    return null;
                }
                if (!File.Exists(full))
                {
                    error = "皮肤路径不存在：" + full;
                    return null;
                }

                string ext = Path.GetExtension(full);
                if (string.Equals(ext, ".png", StringComparison.OrdinalIgnoreCase))
                {
                    string dir = Path.GetDirectoryName(full);
                    string root = FindSkinRoot(dir);
                    if (root != null) return root;
                    error = "选择 PNG 时，它所在的文件夹还必须包含符合条件的 mania-note/key/stage 图片或 skin.ini";
                    return null;
                }
                if (string.Equals(ext, ".osk", StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(ext, ".zip", StringComparison.OrdinalIgnoreCase))
                    return ImportArchive(full, out error);

                error = "不支持该文件类型；请选择 .osk、.zip、.png 或皮肤文件夹";
                return null;
            }
            catch (Exception ex)
            {
                error = "导入失败：" + ex.Message;
                return null;
            }
        }

        public static string ImportArchive(string archivePath, out string error)
        {
            error = "";
            string temp = null;
            try
            {
                if (!File.Exists(archivePath))
                {
                    error = "皮肤包不存在：" + archivePath;
                    return null;
                }

                string hash = HashFile(archivePath).Substring(0, 16);
                string safeName = SanitizeName(Path.GetFileNameWithoutExtension(archivePath));
                if (safeName.Length == 0) safeName = "skin";
                string cacheRoot = GetCacheRoot(out error);
                if (cacheRoot == null) return null;

                string destination = Path.Combine(cacheRoot, safeName + "_" + hash);
                string existingRoot = FindSkinRoot(destination);
                if (existingRoot != null) return existingRoot;

                temp = Path.Combine(cacheRoot, "import_" + Guid.NewGuid().ToString("N"));
                Directory.CreateDirectory(temp);
                // Normalize before building the containment prefix: a cache root that still
                // carries "." or ".." segments (BaseDirectory does when the EXE is launched
                // through a relative path) made GetFullPath(target) resolve outside the
                // un-normalized prefix, so every archive was rejected as an unsafe path.
                temp = Path.GetFullPath(temp);
                string tempPrefix = temp.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar)
                                    + Path.DirectorySeparatorChar;
                long extractedBytes = 0;

                using (FileStream archiveStream = File.OpenRead(archivePath))
                using (ZipArchive archive = new ZipArchive(archiveStream, ZipArchiveMode.Read))
                {
                    foreach (ZipArchiveEntry entry in archive.Entries)
                    {
                        if (string.IsNullOrEmpty(entry.Name)) continue;
                        string ext = Path.GetExtension(entry.Name);
                        if (!string.Equals(ext, ".png", StringComparison.OrdinalIgnoreCase) &&
                            !string.Equals(ext, ".ini", StringComparison.OrdinalIgnoreCase))
                            continue;
                        if (entry.Length < 0 || extractedBytes + entry.Length > MaxExtractedBytes)
                            throw new InvalidDataException("皮肤包解压后的图片/配置超过 64 MB");

                        string relative = entry.FullName.Replace('\\', '/').Replace('/',
                            Path.DirectorySeparatorChar);
                        string target = Path.GetFullPath(Path.Combine(temp, relative));
                        if (!target.StartsWith(tempPrefix, StringComparison.OrdinalIgnoreCase))
                            throw new InvalidDataException("皮肤包包含不安全路径：" + entry.FullName +
                                "（解析为 " + target + "，不在 " + tempPrefix + " 内）");

                        Directory.CreateDirectory(Path.GetDirectoryName(target));
                        using (Stream input = entry.Open())
                        using (FileStream output = File.Create(target))
                            input.CopyTo(output);
                        extractedBytes += entry.Length;
                    }
                }

                string extractedRoot = FindSkinRoot(temp);
                if (extractedRoot == null)
                {
                    error = "皮肤包中没有 skin.ini 或 mania-*.png 图片";
                    return null;
                }

                if (Directory.Exists(destination))
                    destination = destination + "_" + Guid.NewGuid().ToString("N").Substring(0, 6);
                Directory.Move(temp, destination);
                temp = null;

                string finalRoot = FindSkinRoot(destination);
                if (finalRoot == null) error = "皮肤包解压后没有找到皮肤根目录";
                return finalRoot;
            }
            catch (Exception ex)
            {
                error = "无法导入皮肤包：" + ex.Message;
                return null;
            }
            finally
            {
                if (temp != null && Directory.Exists(temp))
                {
                    try { Directory.Delete(temp, true); }
                    catch { }
                }
            }
        }

        private static string FindSkinRoot(string dir)
        {
            if (string.IsNullOrEmpty(dir) || !Directory.Exists(dir)) return null;
            string full = Path.GetFullPath(dir);
            string direct = DirectoryContainsSkin(full) ? full : null;
            if (direct != null) return direct;

            Queue<KeyValuePair<string, int>> queue = new Queue<KeyValuePair<string, int>>();
            queue.Enqueue(new KeyValuePair<string, int>(full, 0));
            while (queue.Count > 0)
            {
                KeyValuePair<string, int> item = queue.Dequeue();
                if (item.Value >= 3) continue;
                string[] dirs;
                try { dirs = Directory.GetDirectories(item.Key); }
                catch { continue; }
                foreach (string child in dirs)
                {
                    if (DirectoryContainsSkin(child)) return child;
                    queue.Enqueue(new KeyValuePair<string, int>(child, item.Value + 1));
                }
            }
            return null;
        }

        private static bool DirectoryContainsSkin(string dir)
        {
            if (string.IsNullOrEmpty(dir) || !Directory.Exists(dir)) return false;
            if (File.Exists(Path.Combine(dir, "skin.ini"))) return true;
            try
            {
                foreach (string file in Directory.GetFiles(dir, "*.png", SearchOption.TopDirectoryOnly))
                {
                    string name = Path.GetFileNameWithoutExtension(file).ToLowerInvariant();
                    if (name.StartsWith("mania-note") || name.StartsWith("mania-key") ||
                        name.StartsWith("mania-stage-") || name.StartsWith("note") ||
                        name.StartsWith("key") || name == "hint")
                        return true;
                }
            }
            catch { }
            return false;
        }

        private static string HashFile(string path)
        {
            using (FileStream stream = File.OpenRead(path))
            using (SHA256 sha = SHA256.Create())
                return ToHex(sha.ComputeHash(stream));
        }

        private static string GetCacheRoot(out string error)
        {
            error = "";
            string[] candidates = {
                Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "LaneReader", "Skins"),
                Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "LaneReader", "Skins"),
                Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "Skins")
            };
            foreach (string candidate in candidates)
            {
                if (string.IsNullOrEmpty(candidate)) continue;
                try
                {
                    Directory.CreateDirectory(candidate);
                    string probe = Path.Combine(candidate, "write_test_" + Guid.NewGuid().ToString("N"));
                    using (FileStream stream = File.Create(probe)) { }
                    File.Delete(probe);
                    return candidate;
                }
                catch { }
            }
            error = "没有可写的皮肤缓存目录";
            return null;
        }

        private static string SanitizeName(string name)
        {
            foreach (char c in Path.GetInvalidFileNameChars()) name = name.Replace(c, '_');
            return name.Trim().TrimEnd('.');
        }

        private static string ToHex(byte[] bytes)
        {
            char[] chars = new char[bytes.Length * 2];
            const string hex = "0123456789ABCDEF";
            for (int i = 0; i < bytes.Length; i++)
            {
                chars[i * 2] = hex[bytes[i] >> 4];
                chars[i * 2 + 1] = hex[bytes[i] & 15];
            }
            return new string(chars);
        }
    }
}
