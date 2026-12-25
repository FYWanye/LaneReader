using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Xml;
using Microsoft.Win32;
using Mono.Cecil;
using Mono.Cecil.Cil;

namespace LaneReader
{
    // ---------------------------------------------------------------------------
    // FrostBeat bridge detection + one-click repair, integrated into the overlay.
    //
    // The injection itself is a faithful port of FrostBeat's Installer
    // (frostbeat/src/FrostBeat.decompiled.cs): same Cecil IL patch
    // (Bridge.Tick into scrConductor.Update, Bridge.MarkDirty into
    // scrLevelMaker.CalculateFloorEntryTimes), same install record
    // (FrostBeat.install.xml) and the same FrostBeat.Bridge.dll placement, so the
    // result stays byte-compatible with the bridge's shared-memory layout.
    // Differences from the original: backups are timestamped (never overwritten),
    // and a repair waits for the game to close instead of throwing immediately.
    // ---------------------------------------------------------------------------

    /// <summary>
    /// Finds the installed game directory (running process first, then Steam
    /// registry + libraryfolders.vdf + appmanifest_977950.acf).
    /// </summary>
    public static class GameLocator
    {
        public const string GameExe = "A Dance of Fire and Ice.exe";
        private const string DataDir = "A Dance of Fire and Ice_Data";
        private static readonly string[] GuardNames =
        {
            "A Dance of Fire and Ice",
            "UnityCrashHandler64",
            "UnityCrashHandler32"
        };

        public static string Managed(string root)
        {
            return Path.Combine(root, DataDir, "Managed");
        }

        public static bool Valid(string root)
        {
            if (string.IsNullOrEmpty(root)) return false;
            try
            {
                if (!File.Exists(Path.Combine(root, GameExe))) return false;
                return File.Exists(Path.Combine(Managed(root), "Assembly-CSharp.dll"));
            }
            catch { return false; }
        }

        /// <summary>
        /// First live process matching one of the guard names (game itself or its
        /// Unity crash handlers, which also hold Assembly-CSharp.dll locked).
        /// The caller owns the returned Process object and must dispose it.
        /// </summary>
        public static Process FindAnyGuardProcess()
        {
            return FindFirst(GuardNames);
        }

        private static Process FindFirst(string[] names)
        {
            foreach (string name in names)
            {
                Process found = null;
                try
                {
                    Process[] procs = Process.GetProcessesByName(name);
                    foreach (Process p in procs)
                    {
                        bool alive = false;
                        try { alive = !p.HasExited; }
                        catch { }
                        if (alive && found == null) { found = p; }
                        else
                        {
                            try { p.Dispose(); } catch { }
                        }
                    }
                }
                catch { }
                if (found != null) return found;
            }
            return null;
        }

        /// <summary>Locates the game root; returns "" when it cannot be found.</summary>
        public static string Locate()
        {
            // 1. A running game process gives the exact directory.
            using (Process proc = FindFirst(GuardNames))
            {
                if (proc != null)
                {
                    try
                    {
                        string dir = Path.GetDirectoryName(proc.MainModule.FileName);
                        if (Valid(dir)) return dir;
                    }
                    catch { }
                }
            }

            // 2. Steam: registry SteamPath plus two common install roots, then all
            // library folders from libraryfolders.vdf, then appmanifest_977950.acf.
            List<string> candidates = new List<string>();
            try
            {
                using (RegistryKey key = Registry.CurrentUser.OpenSubKey("Software\\Valve\\Steam"))
                {
                    if (key != null)
                    {
                        string sp = Convert.ToString(key.GetValue("SteamPath"));
                        if (!string.IsNullOrEmpty(sp)) AddUnique(candidates, sp);
                    }
                }
            }
            catch { }
            AddUnique(candidates, "C:\\Program Files (x86)\\Steam");
            AddUnique(candidates, "D:\\steam");

            List<string> paths = new List<string>(candidates);
            foreach (string steam in candidates)
            {
                string vdf = Path.Combine(steam, "steamapps", "libraryfolders.vdf");
                if (!File.Exists(vdf)) continue;
                try
                {
                    foreach (Match m in Regex.Matches(File.ReadAllText(vdf), "\"path\"\\s+\"([^\"]+)\""))
                    {
                        string lib = m.Groups[1].Value.Replace("\\\\", "\\");
                        AddUnique(paths, lib);
                    }
                }
                catch { }
            }

            foreach (string lib in paths)
            {
                string acf = Path.Combine(lib, "steamapps", "appmanifest_977950.acf");
                if (!File.Exists(acf)) continue;
                try
                {
                    Match m = Regex.Match(File.ReadAllText(acf), "\"installdir\"\\s+\"([^\"]+)\"");
                    if (m.Success)
                    {
                        string root = Path.Combine(lib, "steamapps", "common", m.Groups[1].Value);
                        if (Valid(root)) return root;
                    }
                }
                catch { }
            }
            return "";
        }

        private static void AddUnique(List<string> list, string item)
        {
            if (string.IsNullOrEmpty(item)) return;
            foreach (string existing in list)
                if (string.Equals(existing, item, StringComparison.OrdinalIgnoreCase)) return;
            list.Add(item);
        }
    }

    /// <summary>
    /// Ports of FrostBeat.Installer: hash verification, the install-record XML and
    /// the Cecil IL injection, with timestamped backups that are never overwritten.
    /// </summary>
    public static class Injector
    {
        public static string Hash(string file)
        {
            using (SHA256 sha = SHA256.Create())
            using (FileStream input = File.OpenRead(file))
            {
                return BitConverter.ToString(sha.ComputeHash(input)).Replace("-", "").ToLowerInvariant();
            }
        }

        private static string Record(string root)
        {
            return Path.Combine(root, "FrostBeat.install.xml");
        }

        private static string ManagedAsm(string root)
        {
            return Path.Combine(GameLocator.Managed(root), "Assembly-CSharp.dll");
        }

        private static string ManagedBridge(string root)
        {
            return Path.Combine(GameLocator.Managed(root), "FrostBeat.Bridge.dll");
        }

        /// <summary>
        /// Where the bundled FrostBeat.Bridge.dll lives next to this executable:
        /// either directly beside it or in a FrostBeat subfolder (the dist layout).
        /// </summary>
        public static string BundledBridgePath()
        {
            string baseDir = AppDomain.CurrentDomain.BaseDirectory;
            string direct = Path.Combine(baseDir, "FrostBeat.Bridge.dll");
            if (File.Exists(direct)) return direct;
            string nested = Path.Combine(baseDir, "FrostBeat", "FrostBeat.Bridge.dll");
            if (File.Exists(nested)) return nested;
            return direct; // not found; Install() reports the missing component
        }

        /// <summary>
        /// True when the assembly binary physically contains the "FrostBeat.Bridge"
        /// reference name. Assembly reference names are stored as ASCII in the
        /// metadata string heap, so a raw byte scan detects the injected reference
        /// without loading the module (and without Mono.Cecil).
        /// </summary>
        public static bool ContainsBridgeReference(string dll)
        {
            try
            {
                byte[] needle = Encoding.ASCII.GetBytes("FrostBeat.Bridge");
                byte[] buf = new byte[65536 + needle.Length];
                int tail = 0;
                int match = 0;
                using (FileStream fs = new FileStream(dll, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
                {
                    while (true)
                    {
                        int read = fs.Read(buf, tail, 65536);
                        if (read <= 0) break;
                        int len = tail + read;
                        for (int i = 0; i < len; i++)
                        {
                            if (buf[i] == needle[match])
                            {
                                match++;
                                if (match == needle.Length) return true;
                            }
                            else
                            {
                                i -= match;
                                match = 0;
                            }
                        }
                        int keep = Math.Min(needle.Length - 1, len);
                        Array.Copy(buf, len - keep, buf, 0, keep);
                        tail = keep;
                    }
                }
                return false;
            }
            catch { return false; }
        }

        private static bool HasBridgeReference(ModuleDefinition module)
        {
            foreach (AssemblyNameReference r in module.AssemblyReferences)
                if (r.Name == "FrostBeat.Bridge") return true;
            return false;
        }

        private static bool TryReadRecord(string root,
            out string original, out string patched, out string backup, out string bridge)
        {
            original = null; patched = null; backup = null; bridge = null;
            try
            {
                XmlDocument doc = new XmlDocument();
                doc.Load(Record(root));
                XmlElement e = doc.DocumentElement;
                if (e == null || e.Name != "installation") return false;
                original = Text(e, "original");
                patched = Text(e, "patched");
                backup = Text(e, "backup");
                bridge = Text(e, "bridge");
                return !string.IsNullOrEmpty(original) && !string.IsNullOrEmpty(patched) &&
                       !string.IsNullOrEmpty(backup) && !string.IsNullOrEmpty(bridge);
            }
            catch { return false; }
        }

        private static string Text(XmlElement parent, string name)
        {
            foreach (XmlNode n in parent.ChildNodes)
            {
                if (n.Name == name) return n.InnerText;
            }
            return null;
        }

        /// <summary>
        /// True when the install record matches the on-disk hashes AND the patched
        /// assembly physically contains the bridge reference.
        /// </summary>
        public static bool Installed(string root)
        {
            try
            {
                if (!GameLocator.Valid(root)) return false;
                string asm = ManagedAsm(root);
                string bridgeDll = ManagedBridge(root);
                if (!File.Exists(bridgeDll)) return false;
                if (!ContainsBridgeReference(asm)) return false;
                string original, patched, backup, bridge;
                if (!TryReadRecord(root, out original, out patched, out backup, out bridge)) return false;
                return Hash(asm) == patched && Hash(bridgeDll) == bridge;
            }
            catch { return false; }
        }

        /// <summary>
        /// Restores the original Assembly-CSharp.dll from the recorded backup and
        /// removes the bridge + record. Port of FrostBeat.Installer.Uninstall.
        /// </summary>
        private static void RestoreOriginal(string root)
        {
            string original, patched, backup, bridge;
            if (!TryReadRecord(root, out original, out patched, out backup, out bridge))
                throw new Exception("安装记录不完整，无法安全恢复。请先用 Steam 校验游戏文件完整性。");
            string asm = ManagedAsm(root);
            if (Hash(asm) != patched)
                throw new Exception("游戏文件已经变化，历史备份已保留。请先用 Steam 校验游戏文件完整性，再重新修复。");
            string backupFile = Path.Combine(root, "FrostBeatBackup", backup);
            if (!File.Exists(backupFile) || Hash(backupFile) != original)
                throw new Exception("原始备份缺失或校验失败，已取消操作。请先用 Steam 校验游戏文件完整性。");
            string stage = asm + ".frostbeat-restore";
            File.Copy(backupFile, stage, true);
            File.Replace(stage, asm, null);
            string bridgeDll = ManagedBridge(root);
            if (File.Exists(bridgeDll) && Hash(bridgeDll) == bridge)
            {
                try { File.Delete(bridgeDll); } catch { }
            }
            try { File.Delete(Record(root)); } catch { }
        }

        /// <summary>
        /// Backs up the current Assembly-CSharp.dll with a timestamped file name
        /// (never overwrites). Reuses an existing byte-identical backup so repeated
        /// repairs don't pile up duplicate files. Returns the backup file name.
        /// </summary>
        private static string Backup(string root, string asm, string hash)
        {
            string dir = Path.Combine(root, "FrostBeatBackup");
            Directory.CreateDirectory(dir);
            try
            {
                foreach (string existing in Directory.GetFiles(dir, "*.dll"))
                {
                    try { if (Hash(existing) == hash) return Path.GetFileName(existing); }
                    catch { }
                }
            }
            catch { }
            string stamp = DateTime.Now.ToString("yyyyMMdd_HHmmss_fff");
            string name = "Assembly-CSharp." + stamp + ".dll";
            string target = Path.Combine(dir, name);
            int n = 2;
            while (File.Exists(target))
            {
                name = "Assembly-CSharp." + stamp + "_" + n + ".dll";
                target = Path.Combine(dir, name);
                n++;
            }
            File.Copy(asm, target);
            if (Hash(target) != hash)
                throw new Exception("原始文件备份校验失败，已取消安装，游戏文件未受影响。");
            return name;
        }

        /// <summary>
        /// Applies the FrostBeat bridge patch. Throws with a human-readable reason
        /// on any failure; the original game file is restored whenever possible.
        /// </summary>
        public static void Install(string root)
        {
            if (!GameLocator.Valid(root))
                throw new Exception("找不到游戏文件，请确认所选目录包含 A Dance of Fire and Ice.exe 和游戏数据目录。");
            using (Process guard = GameLocator.FindAnyGuardProcess())
            {
                if (guard != null)
                    throw new Exception("游戏正在运行（含残留进程）。请先完全退出游戏，再安装补丁。");
            }

            string managed = GameLocator.Managed(root);
            string asm = Path.Combine(managed, "Assembly-CSharp.dll");
            try
            {
                using (new FileStream(asm, FileMode.Open, FileAccess.ReadWrite, FileShare.None)) { }
            }
            catch (IOException)
            {
                throw new Exception("游戏文件正被占用，无法安装。请先完全退出游戏（含任务管理器里的 UnityCrashHandler64 进程），再重试。");
            }
            catch (UnauthorizedAccessException)
            {
                throw new Exception("没有权限修改游戏文件。请以管理员身份运行本软件，或把游戏安装到无需管理员权限的目录。");
            }
            catch (Exception ex)
            {
                throw new Exception("无法访问游戏文件（" + ex.GetType().Name + "）。请确认安全软件没有拦截。");
            }

            string bundled = BundledBridgePath();
            if (!File.Exists(bundled))
                throw new Exception("缺少补丁组件 FrostBeat.Bridge.dll，软件目录不完整，请重新解压完整版本。");
            string bridgeTarget = Path.Combine(managed, "FrostBeat.Bridge.dll");

            // Already perfectly installed: nothing to do.
            if (Installed(root))
            {
                if (File.Exists(bridgeTarget) && Hash(bridgeTarget) == Hash(bundled)) return;
                // Installed but with a different bridge version: restore the recorded
                // original first, then re-apply a fresh patch below.
                RestoreOriginal(root);
            }

            if (ContainsBridgeReference(asm))
            {
                // The assembly is patched. If the install record still matches the
                // patched file, only the bridge DLL is damaged/stale: restore the
                // recorded original and re-apply a fresh patch below.
                string ro, rp, rb, rbr;
                if (TryReadRecord(root, out ro, out rp, out rb, out rbr) && Hash(asm) == rp)
                {
                    RestoreOriginal(root);
                }
                else
                {
                    throw new Exception("检测到已有旧补丁，但安装记录缺失或与当前文件不一致，无法安全覆盖。请先用 Steam 校验游戏文件完整性恢复原始文件，再回来重新修复。");
                }
            }

            // Hash AFTER any restore above: the file on disk may have just been
            // replaced with the recorded original.
            string origHash = Hash(asm);
            string backupName = Backup(root, asm, origHash);
            string stage = asm + ".frostbeat-stage";
            bool wroteBridge = false;
            try
            {
                DefaultAssemblyResolver resolver = new DefaultAssemblyResolver();
                resolver.AddSearchDirectory(managed);
                using (ModuleDefinition module = ModuleDefinition.ReadModule(asm, new ReaderParameters
                {
                    AssemblyResolver = resolver,
                    InMemory = true
                }))
                {
                    if (HasBridgeReference(module))
                        throw new Exception("发现已有读取补丁但安装记录不完整，请先用 Steam 校验游戏文件完整性。");

                    MethodDefinition update = null;
                    foreach (TypeDefinition t in module.Types)
                    {
                        if (t.Name != "scrConductor") continue;
                        foreach (MethodDefinition m in t.Methods)
                        {
                            if (m.Name == "Update" && m.Parameters.Count == 0 && m.HasBody)
                            {
                                update = m;
                                break;
                            }
                        }
                        if (update != null) break;
                    }
                    if (update == null)
                        throw new Exception("此游戏版本暂不兼容补丁（找不到 scrConductor.Update），无法自动修复。");

                    AssemblyNameReference anr = new AssemblyNameReference("FrostBeat.Bridge", new Version(1, 0, 0, 0));
                    module.AssemblyReferences.Add(anr);
                    TypeReference bridgeType = new TypeReference("FrostBeat", "Bridge", module, anr);
                    MethodReference tick = new MethodReference("Tick", module.TypeSystem.Void, bridgeType);
                    tick.HasThis = false;
                    tick.Parameters.Add(new ParameterDefinition(module.TypeSystem.Object));

                    List<Instruction> rets = new List<Instruction>();
                    foreach (Instruction i in update.Body.Instructions)
                        if (i.OpCode == OpCodes.Ret) rets.Add(i);
                    ILProcessor il = update.Body.GetILProcessor();
                    foreach (Instruction ret in rets)
                    {
                        ret.OpCode = OpCodes.Ldarg_0;
                        ret.Operand = null;
                        Instruction call = Instruction.Create(OpCodes.Call, tick);
                        il.InsertAfter(ret, call);
                        il.InsertAfter(call, Instruction.Create(OpCodes.Ret));
                    }
                    update.Body.MaxStackSize = Math.Max(update.Body.MaxStackSize, 1);

                    MethodDefinition calc = null;
                    foreach (TypeDefinition t in module.Types)
                    {
                        if (t.Name != "scrLevelMaker") continue;
                        foreach (MethodDefinition m in t.Methods)
                        {
                            if (m.Name == "CalculateFloorEntryTimes")
                            {
                                calc = m;
                                break;
                            }
                        }
                        if (calc != null) break;
                    }
                    if (calc != null && calc.HasBody)
                    {
                        MethodReference mark = new MethodReference("MarkDirty", module.TypeSystem.Void, bridgeType);
                        mark.HasThis = false;
                        List<Instruction> rets2 = new List<Instruction>();
                        foreach (Instruction i in calc.Body.Instructions)
                            if (i.OpCode == OpCodes.Ret) rets2.Add(i);
                        ILProcessor il2 = calc.Body.GetILProcessor();
                        foreach (Instruction ret in rets2)
                        {
                            ret.OpCode = OpCodes.Call;
                            ret.Operand = mark;
                            il2.InsertAfter(ret, Instruction.Create(OpCodes.Ret));
                        }
                    }
                    module.Write(stage);
                }

                // Verify the staged file really contains the bridge before swapping.
                if (!ContainsBridgeReference(stage))
                    throw new Exception("注入后校验失败：补丁引用没有写入，原始文件未受影响，请重试。");

                if (File.Exists(bridgeTarget))
                {
                    if (Hash(bridgeTarget) != Hash(bundled))
                    {
                        // Orphaned bridge left over from an earlier version: replace it.
                        File.Copy(bundled, bridgeTarget, true);
                        wroteBridge = true;
                    }
                }
                else
                {
                    File.Copy(bundled, bridgeTarget);
                    wroteBridge = true;
                }

                File.Replace(stage, asm, null);
                try
                {
                    WriteRecord(root, origHash, Hash(asm), backupName, Hash(bridgeTarget));
                }
                catch
                {
                    string restore = asm + ".frostbeat-restore";
                    File.Copy(Path.Combine(root, "FrostBeatBackup", backupName), restore, true);
                    File.Replace(restore, asm, null);
                    if (wroteBridge && File.Exists(bridgeTarget))
                    {
                        try { File.Delete(bridgeTarget); } catch { }
                    }
                    wroteBridge = false;
                    throw;
                }
            }
            catch
            {
                if (wroteBridge && !Installed(root) && File.Exists(asm) && Hash(asm) == origHash)
                {
                    try { File.Delete(bridgeTarget); } catch { }
                }
                throw;
            }
            finally
            {
                try { if (File.Exists(stage)) File.Delete(stage); } catch { }
            }
        }

        private static void WriteRecord(string root, string original, string patched,
            string backup, string bridge)
        {
            XmlDocument doc = new XmlDocument();
            doc.AppendChild(doc.CreateXmlDeclaration("1.0", "utf-8", null));
            XmlElement installation = doc.CreateElement("installation");
            doc.AppendChild(installation);
            AddText(doc, installation, "original", original);
            AddText(doc, installation, "patched", patched);
            AddText(doc, installation, "backup", backup);
            AddText(doc, installation, "bridge", bridge);
            doc.Save(Record(root));
        }

        private static void AddText(XmlDocument doc, XmlElement parent, string name, string value)
        {
            XmlElement e = doc.CreateElement(name);
            e.AppendChild(doc.CreateTextNode(value));
            parent.AppendChild(e);
        }
    }

    /// <summary>
    /// Background checker that keeps the overlay's bridge banner up to date:
    /// detects game presence, game directory, injection state and shared-memory
    /// availability, and performs the one-click repair (waiting for the game to
    /// close first, never touching a locked DLL).
    /// </summary>
    public sealed class BridgePatcher : IDisposable
    {
        private const int ProbeIntervalMs = 2000;
        private const int MmfFailShowCount = 6;                    // ~12 s of failed probes
        private const long GameStartGraceTicks = TimeSpan.TicksPerSecond * 60;
        private const long SuccessShowTicks = TimeSpan.TicksPerSecond * 20;

        private Thread worker;
        private readonly AutoResetEvent wake = new AutoResetEvent(false);
        private volatile bool stop;
        private volatile bool repairRequested;
        private volatile bool pendingCloseRepair;

        private string cachedRoot = "";
        private long successUntilTicks;
        private int mmfFailCount;
        private long gameSeenAtTicks;

        // Volatile fields read by the render thread.
        public volatile bool BannerVisible;
        public volatile bool ActionAvailable;
        public volatile bool Working;
        public volatile string BannerText = "";

        public void Start()
        {
            if (worker != null) return;
            stop = false;
            worker = new Thread(WorkerLoop);
            worker.IsBackground = true;
            worker.Name = "BridgePatcher";
            worker.Start();
        }

        public void Dispose()
        {
            stop = true;
            try { wake.Set(); } catch { }
            if (worker != null)
            {
                try { worker.Join(2000); } catch { }
                worker = null;
            }
            try { wake.Dispose(); } catch { }
        }

        /// <summary>Asks the worker to install/repair the patch (async).</summary>
        public void RequestRepair()
        {
            if (Working) return;
            repairRequested = true;
            try { wake.Set(); } catch { }
        }

        private void WorkerLoop()
        {
            while (!stop)
            {
                try { Step(); }
                catch { } // the checker must never die
                if (stop) break;
                try { wake.WaitOne(ProbeIntervalMs); } catch { }
            }
        }

        private void Step()
        {
            if (stop) return;

            if (pendingCloseRepair)
            {
                using (Process guard = GameLocator.FindAnyGuardProcess())
                {
                    if (guard != null)
                    {
                        BannerVisible = true;
                        ActionAvailable = false;
                        BannerText = "已请求修复补丁：游戏仍在运行，请先关闭游戏。检测到游戏关闭后会自动开始安装，无需再点。";
                        return;
                    }
                }
                pendingCloseRepair = false;
                DoInstall();
                return;
            }

            if (repairRequested)
            {
                repairRequested = false;
                using (Process guard = GameLocator.FindAnyGuardProcess())
                {
                    if (guard != null)
                    {
                        pendingCloseRepair = true;
                        BannerVisible = true;
                        ActionAvailable = false;
                        BannerText = "已请求修复补丁：请先关闭游戏，检测到游戏关闭后会自动开始安装，无需再点。";
                        return;
                    }
                }
                DoInstall();
                return;
            }

            if (!Working) Detect();
        }

        private void Detect()
        {
            int pid = GameFinder.Find();
            bool gameRunning = pid > 0;
            if (gameRunning)
            {
                if (gameSeenAtTicks == 0) gameSeenAtTicks = DateTime.UtcNow.Ticks;
            }
            else
            {
                gameSeenAtTicks = 0;
            }

            string root = cachedRoot;
            if (string.IsNullOrEmpty(root) || !GameLocator.Valid(root))
            {
                root = GameLocator.Locate();
                cachedRoot = root;
            }
            bool haveRoot = GameLocator.Valid(root);

            if (!haveRoot)
            {
                BannerVisible = true;
                ActionAvailable = true;
                BannerText = "没有找到《冰与火之舞》的安装目录。请先正常启动一次游戏，软件会自动识别安装位置；识别后再点击“一键修复”。";
                return;
            }

            if (!gameRunning)
            {
                mmfFailCount = 0;
                if (Injector.Installed(root))
                {
                    if (DateTime.UtcNow.Ticks < successUntilTicks)
                    {
                        BannerVisible = true;
                        ActionAvailable = false;
                        BannerText = "补丁已安装并通过校验，原始文件已备份。请重新启动游戏，内存读谱即可恢复。";
                    }
                    else
                    {
                        BannerVisible = false;
                    }
                }
                else
                {
                    BannerVisible = true;
                    ActionAvailable = true;
                    BannerText = "检测到 FrostBeat 补丁未安装或已失效，内存读谱无法使用。点击“一键修复”将自动备份原始文件并重新注入补丁。";
                }
                return;
            }

            // Game is running.
            bool injected = Injector.Installed(root);
            if (!injected)
            {
                BannerVisible = true;
                ActionAvailable = true;
                BannerText = "游戏正在运行，但 FrostBeat 补丁未安装或已失效（游戏更新会还原补丁文件）。请先退出游戏，再点击“一键修复”。";
                return;
            }

            if (ProbeMmf(pid))
            {
                mmfFailCount = 0;
                BannerVisible = false;
                return;
            }

            mmfFailCount++;
            long now = DateTime.UtcNow.Ticks;
            bool grace = gameSeenAtTicks > 0 && now - gameSeenAtTicks < GameStartGraceTicks;
            if (mmfFailCount >= MmfFailShowCount && !grace)
            {
                BannerVisible = true;
                ActionAvailable = true;
                BannerText = "补丁已安装，但一直读不到游戏内的共享内存，桥可能已失效。如果还在主菜单，请先进入一次关卡确认；确认异常后请退出游戏并点击“一键修复”。";
            }
        }

        private static bool ProbeMmf(int pid)
        {
            try
            {
                using (MmfReader reader = new MmfReader())
                {
                    return reader.Read(pid, false) != null;
                }
            }
            catch { return false; }
        }

        private void DoInstall()
        {
            Working = true;
            BannerVisible = true;
            ActionAvailable = false;
            BannerText = "正在安装补丁：定位游戏目录、备份原始文件并重新注入，请稍候…";
            try
            {
                string root = GameLocator.Locate();
                cachedRoot = root;
                if (!GameLocator.Valid(root))
                {
                    BannerText = "安装失败：没有找到游戏目录。请先正常启动一次《冰与火之舞》让软件识别安装位置，或确认游戏已通过 Steam 安装。点击“一键修复”重试。";
                    ActionAvailable = true;
                    return;
                }
                using (Process guard = GameLocator.FindAnyGuardProcess())
                {
                    if (guard != null)
                    {
                        pendingCloseRepair = true;
                        BannerText = "游戏刚被启动，安装已暂停。请先关闭游戏，检测到游戏关闭后会自动继续安装。";
                        ActionAvailable = false;
                        return;
                    }
                }

                if (Injector.Installed(root))
                {
                    successUntilTicks = DateTime.UtcNow.Ticks + SuccessShowTicks;
                    BannerText = "补丁已是最新状态并通过校验，无需修复。启动游戏即可使用。";
                    ActionAvailable = false;
                    return;
                }

                Injector.Install(root);
                if (Injector.Installed(root))
                {
                    successUntilTicks = DateTime.UtcNow.Ticks + SuccessShowTicks;
                    BannerText = "补丁安装成功并通过校验，原始文件已备份。请重新启动游戏，内存读谱即可恢复。";
                    ActionAvailable = false;
                }
                else
                {
                    BannerText = "安装完成但校验未通过，请点击“一键修复”重试；若反复失败，请先用 Steam 校验游戏文件完整性。";
                    ActionAvailable = true;
                }
            }
            catch (FileNotFoundException ex)
            {
                BannerText = "安装失败：缺少补丁组件（" + (ex.FileName ?? "Mono.Cecil.dll") + "）。软件目录不完整，请重新解压完整版本。";
                ActionAvailable = true;
            }
            catch (Exception ex)
            {
                BannerText = "安装失败：" + ex.Message + " 点击“一键修复”重试。";
                ActionAvailable = true;
            }
            finally
            {
                Working = false;
            }
        }
    }
}
