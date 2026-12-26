using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Net.Http;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using Microsoft.Win32;

namespace BananaBotterInstaller
{
    public sealed class InstallOptions
    {
        public string GorillaTagDir { get; set; } = "";
        public string DownloadsTargetDir { get; set; } = "";
        public bool InstallPlugin { get; set; } = true;
        public bool InstallBepInExIfMissing { get; set; } = true;
        public bool ExtractBotEngine { get; set; } = true;
        public bool InstallDependencies { get; set; } = true;
        public bool CreateShortcut { get; set; } = true;
        public bool LaunchBotEngineAfter { get; set; }
    }

    public sealed class BepInExStatus
    {
        public bool Installed { get; set; }
        public string Version { get; set; } = "";
        public string Details { get; set; } = "";
    }

    public static class InstallerCore
    {
        public const string PluginResourceName = "BananaBotterInstaller.Payloads.Banana_Botter_Menu.dll";
        public const string EngineResourceName = "BananaBotterInstaller.Payloads.BotEngine.exe";
        public const string PluginFileName = "Banana_Botter_Menu.dll";
        public const string EngineFileName = "BotEngine.exe";
        public const string BepInExLatestApiUrl = "https://api.github.com/repos/BepInEx/BepInEx/releases/latest";
        public const string BepInExFallbackUrl = "https://github.com/BepInEx/BepInEx/releases/download/v5.4.23.6/BepInEx_win_x64_5.4.23.6.zip";
        public const string VcRedistX64Url = "https://aka.ms/vs/17/release/vc_redist.x64.exe";

        private static readonly HttpClient Http = CreateHttpClient();

        private static HttpClient CreateHttpClient()
        {
            var client = new HttpClient { Timeout = TimeSpan.FromMinutes(5) };
            client.DefaultRequestHeaders.UserAgent.ParseAdd("BananaBotterInstaller/1.0");
            return client;
        }

        public static string GetDefaultDownloadsTarget()
        {
            string profile = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
            return Path.Combine(profile, "Downloads", "BananaBotter");
        }

        public static bool IsValidGorillaTagDir(string dir)
        {
            if (string.IsNullOrWhiteSpace(dir)) return false;
            try
            {
                return Directory.Exists(dir) && File.Exists(Path.Combine(dir, "Gorilla Tag.exe"));
            }
            catch
            {
                return false;
            }
        }

        public static List<string> ParseSteamLibraryPaths(string vdfContent)
        {
            var results = new List<string>();
            if (string.IsNullOrWhiteSpace(vdfContent)) return results;
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            var matches = Regex.Matches(vdfContent, "\"path\"\\s+\"([^\"]+)\"", RegexOptions.IgnoreCase);
            foreach (Match m in matches)
            {
                string raw = m.Groups[1].Value.Replace("\\\\", "\\").Trim();
                if (!string.IsNullOrEmpty(raw) && seen.Add(raw))
                    results.Add(raw);
            }
            return results;
        }

        public static string DetectGorillaTagDirectory()
        {
            var candidates = new List<string>();
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            void AddCandidate(string path)
            {
                if (string.IsNullOrWhiteSpace(path)) return;
                string normalized = path.Trim().TrimEnd('\\', '/');
                if (seen.Add(normalized))
                    candidates.Add(normalized);
            }

            // Steam registry + libraryfolders.vdf
            var steamRoots = new List<string>();
            TryAddRegString(steamRoots, Registry.CurrentUser, @"Software\Valve\Steam", "SteamPath");
            TryAddRegString(steamRoots, Registry.LocalMachine, @"SOFTWARE\WOW6432Node\Valve\Steam", "InstallPath");
            TryAddRegString(steamRoots, Registry.LocalMachine, @"SOFTWARE\Valve\Steam", "InstallPath");

            foreach (string steamRoot in steamRoots)
            {
                string sr = steamRoot.Replace('/', '\\');
                AddCandidate(Path.Combine(sr, "steamapps", "common", "Gorilla Tag"));
                try
                {
                    string vdfPath = Path.Combine(sr, "steamapps", "libraryfolders.vdf");
                    if (File.Exists(vdfPath))
                    {
                        string vdf = File.ReadAllText(vdfPath, Encoding.UTF8);
                        foreach (string lib in ParseSteamLibraryPaths(vdf))
                        {
                            AddCandidate(Path.Combine(lib, "steamapps", "common", "Gorilla Tag"));
                        }
                    }
                }
                catch { }
            }

            // Oculus / Meta PCVR registry libraries
            try
            {
                using RegistryKey libsKey = Registry.CurrentUser.OpenSubKey(@"Software\Oculus VR, LLC\Oculus\Libraries");
                if (libsKey != null)
                {
                    foreach (string subName in libsKey.GetSubKeyNames())
                    {
                        using RegistryKey sub = libsKey.OpenSubKey(subName);
                        string orig = sub?.GetValue("OriginalPath") as string;
                        if (!string.IsNullOrWhiteSpace(orig))
                        {
                            AddCandidate(Path.Combine(orig.Trim(), "Software", "another-axiom-gorilla-tag"));
                            AddCandidate(Path.Combine(orig.Trim(), "Software", "Software", "another-axiom-gorilla-tag"));
                        }
                    }
                }
            }
            catch { }

            // Common drive fallbacks
            foreach (string drive in new[] { @"C:\", @"D:\", @"E:\", @"F:\" })
            {
                AddCandidate(Path.Combine(drive, "Program Files (x86)", "Steam", "steamapps", "common", "Gorilla Tag"));
                AddCandidate(Path.Combine(drive, "SteamLibrary", "steamapps", "common", "Gorilla Tag"));
                AddCandidate(Path.Combine(drive, "Steam", "steamapps", "common", "Gorilla Tag"));
                AddCandidate(Path.Combine(drive, "Games", "Steam", "steamapps", "common", "Gorilla Tag"));
                AddCandidate(Path.Combine(drive, "Program Files", "Oculus", "Software", "Software", "another-axiom-gorilla-tag"));
            }

            foreach (string dir in candidates)
            {
                if (IsValidGorillaTagDir(dir))
                    return dir;
            }
            return "";
        }

        private static void TryAddRegString(List<string> list, RegistryKey hive, string subKey, string valueName)
        {
            try
            {
                using RegistryKey key = hive.OpenSubKey(subKey);
                string val = key?.GetValue(valueName) as string;
                if (!string.IsNullOrWhiteSpace(val))
                    list.Add(val);
            }
            catch { }
        }

        public static BepInExStatus CheckBepInExStatus(string gtDir)
        {
            if (!IsValidGorillaTagDir(gtDir))
                return new BepInExStatus { Installed = false, Details = "Invalid Gorilla Tag directory" };

            string coreDll = Path.Combine(gtDir, "BepInEx", "core", "BepInEx.dll");
            string winhttp = Path.Combine(gtDir, "winhttp.dll");
            string doorstopCfg = Path.Combine(gtDir, "doorstop_config.ini");

            bool hasCore = File.Exists(coreDll);
            bool hasWinhttp = File.Exists(winhttp);
            bool hasDoorstop = File.Exists(doorstopCfg);
            bool doorstopEnabled = false;

            if (hasDoorstop)
            {
                try
                {
                    string cfgText = File.ReadAllText(doorstopCfg);
                    doorstopEnabled = Regex.IsMatch(cfgText, @"^\s*enabled\s*=\s*true\s*$", RegexOptions.IgnoreCase | RegexOptions.Multiline);
                }
                catch { }
            }

            string ver = "";
            if (hasCore)
            {
                try
                {
                    var vi = FileVersionInfo.GetVersionInfo(coreDll);
                    ver = !string.IsNullOrWhiteSpace(vi.FileVersion) ? vi.FileVersion : (vi.ProductVersion ?? "");
                }
                catch { }
            }

            if (hasCore && hasWinhttp && hasDoorstop && doorstopEnabled)
            {
                string label = string.IsNullOrEmpty(ver) ? "BepInEx 5" : $"BepInEx {ver}";
                return new BepInExStatus { Installed = true, Version = ver, Details = $"{label} ready" };
            }

            if (hasCore && hasWinhttp && hasDoorstop && !doorstopEnabled)
                return new BepInExStatus { Installed = false, Version = ver, Details = "BepInEx present but doorstop is disabled" };

            if (hasCore)
                return new BepInExStatus { Installed = false, Version = ver, Details = "BepInEx incomplete (missing winhttp.dll or doorstop_config.ini)" };

            return new BepInExStatus { Installed = false, Details = "BepInEx not installed" };
        }

        public static bool HasEmbeddedPayload(string logicalName)
        {
            var asm = Assembly.GetExecutingAssembly();
            return asm.GetManifestResourceInfo(logicalName) != null;
        }

        public static bool CheckVcRedistX64()
        {
            try
            {
                using RegistryKey key = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Microsoft\VisualStudio\14.0\VC\Runtimes\x64");
                if (key == null) return false;
                object installed = key.GetValue("Installed");
                object major = key.GetValue("Major");
                return installed != null && Convert.ToInt32(installed) == 1 &&
                       major != null && Convert.ToInt32(major) >= 14;
            }
            catch
            {
                return false;
            }
        }

        public static bool CheckDotNet8Desktop()
        {
            try
            {
                string sharedDir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),
                    "dotnet", "shared", "Microsoft.WindowsDesktop.App");
                if (Directory.Exists(sharedDir))
                {
                    foreach (string sub in Directory.EnumerateDirectories(sharedDir, "8.*"))
                    {
                        if (!string.IsNullOrEmpty(sub)) return true;
                    }
                }
            }
            catch { }

            try
            {
                using RegistryKey key = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\dotnet\Setup\InstalledVersions\x64\sharedfx\Microsoft.WindowsDesktop.App");
                if (key != null)
                {
                    foreach (string name in key.GetValueNames())
                    {
                        if (name.StartsWith("8.", StringComparison.Ordinal)) return true;
                    }
                }
            }
            catch { }

            return false;
        }

        public static async Task<string> ResolveLatestBepInExWinX64UrlAsync(Action<string> log)
        {
            try
            {
                string json = await Http.GetStringAsync(BepInExLatestApiUrl).ConfigureAwait(false);
                using JsonDocument doc = JsonDocument.Parse(json);
                if (doc.RootElement.TryGetProperty("assets", out JsonElement assets) && assets.ValueKind == JsonValueKind.Array)
                {
                    foreach (JsonElement asset in assets.EnumerateArray())
                    {
                        string name = asset.TryGetProperty("name", out var nEl) ? nEl.GetString() : "";
                        string url = asset.TryGetProperty("browser_download_url", out var uEl) ? uEl.GetString() : "";
                        if (!string.IsNullOrEmpty(name) && !string.IsNullOrEmpty(url) &&
                            name.StartsWith("BepInEx_win_x64_", StringComparison.OrdinalIgnoreCase) &&
                            name.EndsWith(".zip", StringComparison.OrdinalIgnoreCase))
                        {
                            log?.Invoke($"Found latest official BepInEx release: {name}");
                            return url;
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                log?.Invoke($"GitHub API check skipped ({ex.Message}); using fallback official BepInEx 5.4.23.6 URL.");
            }
            return BepInExFallbackUrl;
        }

        public static async Task InstallBepInExAsync(string gtDir, Action<string> log, Action<int> progress)
        {
            if (!IsValidGorillaTagDir(gtDir))
                throw new InvalidOperationException("Gorilla Tag.exe was not found in the selected directory.");

            string url = await ResolveLatestBepInExWinX64UrlAsync(log).ConfigureAwait(false);
            string tempZip = Path.Combine(Path.GetTempPath(), $"bepinex_install_{Guid.NewGuid():N}.zip");
            try
            {
                log?.Invoke($"Downloading BepInEx from {url}...");
                await DownloadFileAsync(url, tempZip, progress, 10, 35).ConfigureAwait(false);

                log?.Invoke($"Extracting BepInEx into {gtDir} (preserving existing config & plugins)...");
                using (ZipArchive archive = ZipFile.OpenRead(tempZip))
                {
                    foreach (ZipArchiveEntry entry in archive.Entries)
                    {
                        if (string.IsNullOrEmpty(entry.Name))
                            continue;

                        string rel = entry.FullName.Replace('/', Path.DirectorySeparatorChar);
                        string fullDest = Path.GetFullPath(Path.Combine(gtDir, rel));
                        string gtFull = Path.GetFullPath(gtDir);
                        if (!fullDest.StartsWith(gtFull, StringComparison.OrdinalIgnoreCase))
                            continue;

                        // Preserve existing user config/plugins files if already present
                        if ((rel.StartsWith(@"BepInEx\config\", StringComparison.OrdinalIgnoreCase) ||
                             rel.StartsWith(@"BepInEx\plugins\", StringComparison.OrdinalIgnoreCase)) &&
                            File.Exists(fullDest))
                        {
                            continue;
                        }

                        string parentDir = Path.GetDirectoryName(fullDest);
                        if (!string.IsNullOrEmpty(parentDir))
                            Directory.CreateDirectory(parentDir);

                        entry.ExtractToFile(fullDest, overwrite: true);
                    }
                }

                Directory.CreateDirectory(Path.Combine(gtDir, "BepInEx", "plugins"));
                EnsureDoorstopEnabled(gtDir, log);
                log?.Invoke("Official BepInEx 5 (x64) installed successfully.");
            }
            finally
            {
                try { if (File.Exists(tempZip)) File.Delete(tempZip); } catch { }
            }
        }

        private static void EnsureDoorstopEnabled(string gtDir, Action<string> log)
        {
            string doorstopCfg = Path.Combine(gtDir, "doorstop_config.ini");
            if (!File.Exists(doorstopCfg)) return;
            try
            {
                string txt = File.ReadAllText(doorstopCfg);
                string updated = Regex.Replace(txt, @"^(\s*enabled\s*=\s*)false(\s*)$", "$1true$2", RegexOptions.IgnoreCase | RegexOptions.Multiline);
                if (!string.Equals(txt, updated, StringComparison.Ordinal))
                {
                    File.WriteAllText(doorstopCfg, updated);
                    log?.Invoke("Enabled doorstop_config.ini (enabled = true).");
                }
            }
            catch { }
        }

        public static async Task<string> ExtractPayloadAsync(string logicalName, string sideBySideFileName, string destPath, Action<string> log)
        {
            string parentDir = Path.GetDirectoryName(destPath);
            if (!string.IsNullOrEmpty(parentDir))
                Directory.CreateDirectory(parentDir);

            string tmpPath = destPath + ".tmp";
            bool wrote = false;
            try
            {
                var asm = Assembly.GetExecutingAssembly();
                using (Stream res = asm.GetManifestResourceStream(logicalName))
                {
                    if (res != null && res.Length > 0)
                    {
                        using (var fs = new FileStream(tmpPath, FileMode.Create, FileAccess.Write, FileShare.None))
                        {
                            await res.CopyToAsync(fs).ConfigureAwait(false);
                        }
                        wrote = true;
                        log?.Invoke($"Extracted embedded {sideBySideFileName} -> {destPath}");
                    }
                }

                if (!wrote)
                {
                    string sidePath = Path.Combine(AppContext.BaseDirectory, sideBySideFileName);
                    if (File.Exists(sidePath))
                    {
                        File.Copy(sidePath, tmpPath, overwrite: true);
                        wrote = true;
                        log?.Invoke($"Copied side-by-side {sideBySideFileName} -> {destPath}");
                    }
                }

                if (!wrote)
                    throw new FileNotFoundException($"Payload '{sideBySideFileName}' was not embedded and not found next to the installer.");

                ValidatePeHeader(tmpPath, sideBySideFileName);
                ReplaceFileWithRetry(tmpPath, destPath, sideBySideFileName);

                string hash = ComputeSha256(destPath);
                log?.Invoke($"Verified {sideBySideFileName} SHA-256: {hash}");
                return hash;
            }
            catch
            {
                try { if (File.Exists(tmpPath)) File.Delete(tmpPath); } catch { }
                throw;
            }
        }

        private static void ValidatePeHeader(string filePath, string label)
        {
            var fi = new FileInfo(filePath);
            if (fi.Length < 1024)
                throw new InvalidDataException($"{label} payload is unexpectedly small ({fi.Length} bytes).");

            using var fs = File.OpenRead(filePath);
            int b0 = fs.ReadByte();
            int b1 = fs.ReadByte();
            if (b0 != 'M' || b1 != 'Z')
                throw new InvalidDataException($"{label} payload failed PE header validation.");
        }

        private static void ReplaceFileWithRetry(string tmpPath, string destPath, string label)
        {
            for (int attempt = 1; attempt <= 6; attempt++)
            {
                try
                {
                    File.Move(tmpPath, destPath, overwrite: true);
                    return;
                }
                catch (IOException) when (attempt < 6)
                {
                    System.Threading.Thread.Sleep(350);
                }
                catch (UnauthorizedAccessException) when (attempt < 6)
                {
                    System.Threading.Thread.Sleep(350);
                }
            }

            string lockHint = string.Equals(label, PluginFileName, StringComparison.OrdinalIgnoreCase)
                ? "Please close Gorilla Tag and try again."
                : "Please close BotEngine.exe and try again.";
            throw new IOException($"Could not replace {destPath} because it is in use. {lockHint}");
        }

        public static string ComputeSha256(string filePath)
        {
            using var sha = SHA256.Create();
            using var fs = File.OpenRead(filePath);
            byte[] hash = sha.ComputeHash(fs);
            var sb = new StringBuilder(hash.Length * 2);
            for (int i = 0; i < hash.Length; i++)
                sb.Append(hash[i].ToString("x2"));
            return sb.ToString();
        }

        public static async Task InstallVcRedistX64Async(Action<string> log, Action<int> progress)
        {
            if (CheckVcRedistX64())
            {
                log?.Invoke("VC++ 2015-2022 Redistributable (x64) is already installed.");
                return;
            }

            string tmpExe = Path.Combine(Path.GetTempPath(), $"vc_redist_x64_{Guid.NewGuid():N}.exe");
            try
            {
                log?.Invoke("Downloading official Microsoft VC++ 2015-2022 x64 Redistributable...");
                await DownloadFileAsync(VcRedistX64Url, tmpExe, progress, 65, 80).ConfigureAwait(false);
                log?.Invoke("Running official VC++ x64 installer (/install /passive /norestart)...");
                var psi = new ProcessStartInfo
                {
                    FileName = tmpExe,
                    Arguments = "/install /passive /norestart",
                    UseShellExecute = true
                };
                using var proc = Process.Start(psi);
                if (proc != null)
                {
                    await proc.WaitForExitAsync().ConfigureAwait(false);
                    if (proc.ExitCode == 0 || proc.ExitCode == 3010)
                        log?.Invoke($"VC++ x64 installed (exit code {proc.ExitCode}).");
                    else
                        log?.Invoke($"VC++ x64 installer exited with code {proc.ExitCode}.");
                }
            }
            finally
            {
                try { if (File.Exists(tmpExe)) File.Delete(tmpExe); } catch { }
            }
        }

        public static async Task InstallDotNet8DesktopAsync(Action<string> log)
        {
            if (CheckDotNet8Desktop())
            {
                log?.Invoke(".NET 8 Desktop Runtime (x64) is already installed.");
                return;
            }

            try
            {
                log?.Invoke("Attempting to install .NET 8 Desktop Runtime via winget...");
                var psi = new ProcessStartInfo
                {
                    FileName = "winget",
                    Arguments = "install --id Microsoft.DotNet.DesktopRuntime.8 --silent --accept-source-agreements --accept-package-agreements",
                    UseShellExecute = false,
                    CreateNoWindow = true,
                    RedirectStandardOutput = true,
                    RedirectStandardError = true
                };
                using var proc = Process.Start(psi);
                if (proc != null)
                {
                    await proc.WaitForExitAsync().ConfigureAwait(false);
                    if (proc.ExitCode == 0)
                    {
                        log?.Invoke(".NET 8 Desktop Runtime installed via winget.");
                        return;
                    }
                    log?.Invoke($"winget exited with code {proc.ExitCode}. Note: BotEngine.exe is self-contained and runs without system .NET 8.");
                }
            }
            catch (Exception ex)
            {
                log?.Invoke($"winget unavailable ({ex.Message}). Note: BotEngine.exe is self-contained and runs without system .NET 8.");
            }
        }

        private static async Task DownloadFileAsync(string url, string destFile, Action<int> progress, int startPct, int endPct)
        {
            using var resp = await Http.GetAsync(url, HttpCompletionOption.ResponseHeadersRead).ConfigureAwait(false);
            resp.EnsureSuccessStatusCode();
            long? total = resp.Content.Headers.ContentLength;

            using Stream input = await resp.Content.ReadAsStreamAsync().ConfigureAwait(false);
            using var output = new FileStream(destFile, FileMode.Create, FileAccess.Write, FileShare.None);
            var buf = new byte[65536];
            long readTotal = 0;
            int read;
            while ((read = await input.ReadAsync(buf, 0, buf.Length).ConfigureAwait(false)) > 0)
            {
                await output.WriteAsync(buf, 0, read).ConfigureAwait(false);
                readTotal += read;
                if (total.HasValue && total.Value > 0 && progress != null)
                {
                    double frac = Math.Clamp(readTotal / (double)total.Value, 0.0, 1.0);
                    progress(startPct + (int)Math.Round(frac * (endPct - startPct)));
                }
            }
        }

        public static void CreateBotEngineShortcut(string botEngineExePath, Action<string> log)
        {
            try
            {
                string desktop = Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);
                if (string.IsNullOrWhiteSpace(desktop) || !File.Exists(botEngineExePath)) return;
                string lnkPath = Path.Combine(desktop, "Banana Botter Engine.lnk");
                Type shellType = Type.GetTypeFromProgID("WScript.Shell");
                if (shellType == null) return;
                dynamic shell = Activator.CreateInstance(shellType);
                dynamic shortcut = shell.CreateShortcut(lnkPath);
                shortcut.TargetPath = botEngineExePath;
                shortcut.WorkingDirectory = Path.GetDirectoryName(botEngineExePath);
                shortcut.Description = "Banana Botter Engine";
                shortcut.Save();
                log?.Invoke($"Created Desktop shortcut: {lnkPath}");
            }
            catch (Exception ex)
            {
                log?.Invoke($"Could not create Desktop shortcut: {ex.Message}");
            }
        }

        public static void WriteInstallReadme(string targetDir, string gtDir)
        {
            try
            {
                Directory.CreateDirectory(targetDir);
                string readmePath = Path.Combine(targetDir, "README_INSTALL.txt");
                var sb = new StringBuilder();
                sb.AppendLine("Banana Botter Quick Install Summary");
                sb.AppendLine("===================================");
                sb.AppendLine($"Gorilla Tag Directory : {gtDir}");
                sb.AppendLine($"Plugin Installed To   : {Path.Combine(gtDir, "BepInEx", "plugins", PluginFileName)}");
                sb.AppendLine($"BotEngine Installed To: {Path.Combine(targetDir, EngineFileName)}");
                sb.AppendLine($"Accounts Folder       : {Path.Combine(targetDir, "Accounts")}");
                sb.AppendLine();
                sb.AppendLine("Controls:");
                sb.AppendLine("- PC: Press Insert to open/close the in-game menu.");
                sb.AppendLine("- VR: Use the configured controller chord to open/close.");
                sb.AppendLine("- Add your accounts inside BotEngine.exe; they auto-save in Accounts.");
                File.WriteAllText(readmePath, sb.ToString(), Encoding.UTF8);
            }
            catch { }
        }

        public static async Task RunInstallAsync(InstallOptions opts, Action<string> log, Action<int> progress)
        {
            if (opts == null) throw new ArgumentNullException(nameof(opts));

            progress?.Invoke(2);
            if ((opts.InstallPlugin || opts.InstallBepInExIfMissing) && !IsValidGorillaTagDir(opts.GorillaTagDir))
                throw new InvalidOperationException("Please select a valid Gorilla Tag folder containing Gorilla Tag.exe.");

            if (opts.InstallBepInExIfMissing)
            {
                var status = CheckBepInExStatus(opts.GorillaTagDir);
                if (status.Installed)
                {
                    log?.Invoke($"BepInEx already installed: {status.Details}");
                    progress?.Invoke(35);
                }
                else
                {
                    await InstallBepInExAsync(opts.GorillaTagDir, log, progress).ConfigureAwait(false);
                    progress?.Invoke(38);
                }
            }

            if (opts.InstallPlugin)
            {
                string pluginsDir = Path.Combine(opts.GorillaTagDir, "BepInEx", "plugins");
                Directory.CreateDirectory(pluginsDir);
                string legacyPlugin = Path.Combine(pluginsDir, "YellowBotMenu.dll");
                if (File.Exists(legacyPlugin))
                {
                    try { File.Delete(legacyPlugin); log?.Invoke("Removed legacy YellowBotMenu.dll"); } catch { }
                }
                string pluginDest = Path.Combine(pluginsDir, PluginFileName);
                await ExtractPayloadAsync(PluginResourceName, PluginFileName, pluginDest, log).ConfigureAwait(false);
                progress?.Invoke(50);
            }

            string engineDest = "";
            if (opts.ExtractBotEngine)
            {
                if (string.IsNullOrWhiteSpace(opts.DownloadsTargetDir))
                    opts.DownloadsTargetDir = GetDefaultDownloadsTarget();
                Directory.CreateDirectory(opts.DownloadsTargetDir);
                Directory.CreateDirectory(Path.Combine(opts.DownloadsTargetDir, "Accounts"));
                engineDest = Path.Combine(opts.DownloadsTargetDir, EngineFileName);
                await ExtractPayloadAsync(EngineResourceName, EngineFileName, engineDest, log).ConfigureAwait(false);
                WriteInstallReadme(opts.DownloadsTargetDir, opts.GorillaTagDir);
                progress?.Invoke(65);
            }

            if (opts.InstallDependencies)
            {
                await InstallVcRedistX64Async(log, progress).ConfigureAwait(false);
                progress?.Invoke(85);
                await InstallDotNet8DesktopAsync(log).ConfigureAwait(false);
                progress?.Invoke(92);
            }

            if (opts.CreateShortcut && !string.IsNullOrEmpty(engineDest) && File.Exists(engineDest))
            {
                CreateBotEngineShortcut(engineDest, log);
            }

            if (opts.LaunchBotEngineAfter && !string.IsNullOrEmpty(engineDest) && File.Exists(engineDest))
            {
                try
                {
                    Process.Start(new ProcessStartInfo
                    {
                        FileName = engineDest,
                        WorkingDirectory = opts.DownloadsTargetDir,
                        UseShellExecute = true
                    });
                    log?.Invoke("Launched BotEngine.exe.");
                }
                catch (Exception ex)
                {
                    log?.Invoke($"Failed to launch BotEngine.exe: {ex.Message}");
                }
            }

            progress?.Invoke(100);
            log?.Invoke("Install complete!");
        }

        public static string ExportDiagnosticsZip(string gtDir)
        {
            string profile = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
            string downloads = Path.Combine(profile, "Downloads");
            if (!Directory.Exists(downloads)) Directory.CreateDirectory(downloads);
            string zipPath = Path.Combine(downloads, $"BananaBotter_Diagnostics_{DateTime.Now:yyyyMMdd_HHmmss}.zip");

            bool validGt = IsValidGorillaTagDir(gtDir);
            var bepStatus = CheckBepInExStatus(gtDir);
            string pluginPath = string.IsNullOrWhiteSpace(gtDir) ? "" : Path.Combine(gtDir, "BepInEx", "plugins", PluginFileName);
            bool hasPlugin = !string.IsNullOrEmpty(pluginPath) && File.Exists(pluginPath);

            string summary =
                $"Banana Botter Installer Diagnostics ({DateTime.UtcNow:O})\r\n" +
                $"OS: {Environment.OSVersion}\r\n" +
                $".NET Runtime: {Environment.Version}\r\n" +
                $"GT Dir Valid: {validGt}\r\n" +
                $"BepInEx Ready: {bepStatus.Installed} ({bepStatus.Details})\r\n" +
                $"Plugin Present: {hasPlugin}\r\n" +
                $"VC++ x64 Installed: {CheckVcRedistX64()}\r\n";

            static string Scrub(string raw)
            {
                if (string.IsNullOrEmpty(raw)) return "";
                string s = raw;
                if (!string.IsNullOrEmpty(Environment.UserName))
                    s = Regex.Replace(s, Regex.Escape(Environment.UserName), "<USER>", RegexOptions.IgnoreCase);
                s = Regex.Replace(s, @"[A-Za-z0-9._%+\-]+@[A-Za-z0-9.\-]+\.[A-Za-z]{2,}", "<EMAIL>");
                s = Regex.Replace(s, @"[A-Za-z0-9_\-]{20,}\.[A-Za-z0-9_\-]{5,}\.[A-Za-z0-9_\-]{20,}", "<TOKEN>");
                s = Regex.Replace(s, @"C:\\Users\\[^\\""\s]+", @"C:\Users\<USER>", RegexOptions.IgnoreCase);
                s = Regex.Replace(s, @"(SessionTicket|playfabToken|Authorization)([""']?\s*[:=]\s*[""']?)[^""'\r\n]+", "$1$2<REDACTED>", RegexOptions.IgnoreCase);
                return s;
            }

            static void AddLogTail(ZipArchive zip, string entryName, string path)
            {
                if (string.IsNullOrWhiteSpace(path) || !File.Exists(path)) return;
                try
                {
                    using var rs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
                    using var sr = new StreamReader(rs, Encoding.UTF8);
                    string text = sr.ReadToEnd();
                    if (text.Length > 262144) text = text.Substring(text.Length - 262144);
                    var entry = zip.CreateEntry(entryName, CompressionLevel.Optimal);
                    using var sw = new StreamWriter(entry.Open(), Encoding.UTF8);
                    sw.Write(Scrub(text));
                }
                catch { }
            }

            using (var fs = new FileStream(zipPath, FileMode.Create, FileAccess.Write))
            using (var zip = new ZipArchive(fs, ZipArchiveMode.Create))
            {
                var eSum = zip.CreateEntry("summary.txt", CompressionLevel.Optimal);
                using (var sw = new StreamWriter(eSum.Open(), Encoding.UTF8))
                    sw.Write(Scrub(summary));

                if (!string.IsNullOrWhiteSpace(gtDir))
                    AddLogTail(zip, "LogOutput_sanitized.log", Path.Combine(gtDir, "BepInEx", "LogOutput.log"));

                string playerLog = Path.Combine(profile, "AppData", "LocalLow", "Another Axiom", "Gorilla Tag", "Player.log");
                AddLogTail(zip, "Player_sanitized.log", playerLog);
            }

            return zipPath;
        }

        public static int RunSelfTest()
        {
            string tempRoot = Path.Combine(Path.GetTempPath(), $"ybm_inst_test_{Guid.NewGuid():N}");
            try
            {
                // VDF parsing
                const string sampleVdf = "\"libraryfolders\"\n{\n  \"0\"\n  {\n    \"path\" \"C:\\\\Program Files (x86)\\\\Steam\"\n  }\n  \"1\"\n  {\n    \"path\" \"D:\\\\SteamLibrary\"\n  }\n}";
                var libs = ParseSteamLibraryPaths(sampleVdf);
                if (libs.Count != 2 || libs[0] != @"C:\Program Files (x86)\Steam" || libs[1] != @"D:\SteamLibrary")
                    throw new Exception($"ParseSteamLibraryPaths failed (count={libs.Count})");
                Console.WriteLine("[PASS] ParseSteamLibraryPaths multi-drive VDF parsing verified.");

                // CheckBepInExStatus mock tests
                string mockGt = Path.Combine(tempRoot, "Gorilla Tag");
                Directory.CreateDirectory(mockGt);
                File.WriteAllBytes(Path.Combine(mockGt, "Gorilla Tag.exe"), new byte[16]);

                var stMissing = CheckBepInExStatus(mockGt);
                if (stMissing.Installed)
                    throw new Exception("CheckBepInExStatus returned true when BepInEx is missing.");

                string coreDir = Path.Combine(mockGt, "BepInEx", "core");
                Directory.CreateDirectory(coreDir);
                File.WriteAllBytes(Path.Combine(coreDir, "BepInEx.dll"), new byte[16]);
                File.WriteAllBytes(Path.Combine(mockGt, "winhttp.dll"), new byte[16]);
                File.WriteAllText(Path.Combine(mockGt, "doorstop_config.ini"), "[General]\nenabled = true\n");

                var stPresent = CheckBepInExStatus(mockGt);
                if (!stPresent.Installed)
                    throw new Exception($"CheckBepInExStatus returned false when BepInEx is present ({stPresent.Details}).");
                Console.WriteLine("[PASS] CheckBepInExStatus missing/present detection verified.");

                // Embedded payloads + sandboxed offline extraction test
                bool hasPlugin = HasEmbeddedPayload(PluginResourceName);
                bool hasEngine = HasEmbeddedPayload(EngineResourceName);
                if (!hasPlugin || !hasEngine)
                    throw new Exception($"Missing embedded payloads (plugin={hasPlugin}, engine={hasEngine}).");

                string mockDownloads = Path.Combine(tempRoot, "Downloads", "BananaBotter");
                string mockPluginDest = Path.Combine(mockGt, "BepInEx", "plugins", PluginFileName);
                string mockEngineDest = Path.Combine(mockDownloads, EngineFileName);
                Directory.CreateDirectory(Path.Combine(mockDownloads, "Accounts"));

                string hPlugin = ExtractPayloadAsync(PluginResourceName, PluginFileName, mockPluginDest, null).GetAwaiter().GetResult();
                string hEngine = ExtractPayloadAsync(EngineResourceName, EngineFileName, mockEngineDest, null).GetAwaiter().GetResult();
                WriteInstallReadme(mockDownloads, mockGt);

                if (!File.Exists(mockPluginDest) || !File.Exists(mockEngineDest))
                    throw new Exception("Sandboxed payload extraction did not create expected files.");
                if (hPlugin.Length != 64 || hEngine.Length != 64)
                    throw new Exception("Invalid SHA-256 hash length returned.");
                Console.WriteLine($"[PASS] Embedded payloads extracted & verified (plugin={hPlugin.Substring(0, 12)}..., engine={hEngine.Substring(0, 12)}...).");

                Console.WriteLine("INSTALLER SELFTEST PASSED.");
                return 0;
            }
            catch (Exception ex)
            {
                Console.Error.WriteLine($"INSTALLER SELFTEST FAILED: {ex.Message}");
                return 1;
            }
            finally
            {
                try { if (Directory.Exists(tempRoot)) Directory.Delete(tempRoot, recursive: true); } catch { }
            }
        }
    }
}
