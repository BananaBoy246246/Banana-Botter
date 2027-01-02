using System.Collections.Generic;
using System.IO;
using System.Media;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Windows.Forms;
using SteamKit2;
using SteamKit2.Discovery;

namespace BotEngine;

public sealed class EngineConfig
{
    public string photonAppId { get; set; }
    public string photonVoiceAppId { get; set; }
    public string photonAppVersion { get; set; }
    public string photonVoiceAppVersion { get; set; }
    public string photonAuthAppVersion { get; set; }
    public string playfabTitleId { get; set; }
    public string authApiBase { get; set; }
    public string mothershipBase { get; set; }
    public string mothershipEnvId { get; set; }
    public string mothershipDeploymentId { get; set; }
    public string steamAppId { get; set; }
}

public sealed class BotAccount
{
    public string Username;
    public string Password;
    public string SharedSecret;
    public string RefreshToken;
    public string SessionFile;
    public string Source;
    public string GuardData;
    public DateTime UpdatedUtc;

    public bool HasPassword => !string.IsNullOrEmpty(Password);
    public bool HasToken => !string.IsNullOrEmpty(RefreshToken);

    public static string ActiveAccountsDir;
    public static Action OnLocalAccountJsonWritten;

    private static string PersistentAccountsDir =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "BananaBotEngine", "Accounts");

    private static string PersistentRootDir =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "BananaBotEngine");

    private static string MenuEnginePointerPath =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "BananaBotMenu", "botengine_path.txt");

    internal static string TryGetPointerEngineDir()
    {
        try
        {
            string ptr = MenuEnginePointerPath;
            if (!File.Exists(ptr)) return null;
            string exe = File.ReadAllText(ptr).Trim().Trim('"');
            if (string.IsNullOrWhiteSpace(exe)) return null;
            string dir = Directory.Exists(exe) ? exe : Path.GetDirectoryName(exe);
            return (!string.IsNullOrWhiteSpace(dir) && Directory.Exists(dir)) ? dir : null;
        }
        catch { return null; }
    }

    private static string SanitizeFileName(string username)
    {
        var invalid = Path.GetInvalidFileNameChars();
        var sb = new StringBuilder(username.Length);
        foreach (char c in username.Trim())
            sb.Append(Array.IndexOf(invalid, c) >= 0 ? '_' : c);
        return sb.Length > 0 ? sb.ToString() : "account";
    }

    private static bool HasAnyAccountFiles(string dir)
    {
        try
        {
            if (string.IsNullOrEmpty(dir) || !Directory.Exists(dir)) return false;
            foreach (var f in Directory.EnumerateFiles(dir, "*", SearchOption.AllDirectories))
            {
                string ext = Path.GetExtension(f).ToLowerInvariant();
                if (ext is ".json" or ".mafile" or ".txt" or ".list")
                    return true;
            }
        }
        catch { }
        return false;
    }

    internal static bool IsTempPath(string path)
    {
        if (string.IsNullOrWhiteSpace(path)) return false;
        try
        {
            string full = Path.GetFullPath(path).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar) + Path.DirectorySeparatorChar;
            string tmp = Path.GetFullPath(Path.GetTempPath()).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar) + Path.DirectorySeparatorChar;
            return full.StartsWith(tmp, StringComparison.OrdinalIgnoreCase);
        }
        catch { return false; }
    }

    internal static void AtomicWriteAllText(string path, string content)
    {
        string dir = Path.GetDirectoryName(path);
        if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
        string tmp = path + ".tmp";
        try
        {
            File.WriteAllText(tmp, content);
            File.Move(tmp, path, overwrite: true);
        }
        catch
        {
            try { if (File.Exists(tmp)) File.Delete(tmp); } catch { }
            File.WriteAllText(path, content);
        }
    }

    public static List<BotAccount> LoadAll(string dir)
    {
        var list = new List<BotAccount>();
        bool useBackup = !IsTempPath(dir);
        string backupDir = PersistentAccountsDir;
        bool dirHasFiles = HasAnyAccountFiles(dir);

        if (useBackup)
        {
            ActiveAccountsDir = dir;
            try
            {
                Directory.CreateDirectory(dir);
                if (!dirHasFiles && !HasAnyAccountFiles(backupDir))
                {
                    string ptrDir = TryGetPointerEngineDir();
                    if (!string.IsNullOrEmpty(ptrDir))
                    {
                        string ptrAccounts = Path.Combine(ptrDir, "Accounts");
                        if (HasAnyAccountFiles(ptrAccounts))
                        {
                            Directory.CreateDirectory(backupDir);
                            foreach (var pf in Directory.GetFiles(ptrAccounts, "*", SearchOption.TopDirectoryOnly))
                            {
                                string ext = Path.GetExtension(pf).ToLowerInvariant();
                                if (ext is not (".json" or ".mafile" or ".txt" or ".list")) continue;
                                string fn = Path.GetFileName(pf);
                                try { File.Copy(pf, Path.Combine(backupDir, fn), overwrite: false); } catch { }
                                try { File.Copy(pf, Path.Combine(dir, fn), overwrite: false); } catch { }
                            }
                        }
                        string ptrSess = Path.Combine(ptrDir, "sessions.json");
                        string backupSess = Path.Combine(PersistentRootDir, "sessions.json");
                        if (File.Exists(ptrSess) && !File.Exists(backupSess))
                        {
                            try
                            {
                                Directory.CreateDirectory(PersistentRootDir);
                                File.Copy(ptrSess, backupSess, overwrite: false);
                            }
                            catch { }
                        }
                    }
                }
            }
            catch { }
        }

        // Username -> index in list. Case-insensitive, same as Steam usernames.
        var seen = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);

        void MergeInto(BotAccount target, BotAccount incoming)
        {
            bool incomingNewer = incoming.UpdatedUtc > target.UpdatedUtc;
            if (incomingNewer)
            {
                if (!string.IsNullOrEmpty(incoming.Password)) target.Password = incoming.Password;
                if (!string.IsNullOrEmpty(incoming.SharedSecret)) target.SharedSecret = incoming.SharedSecret;
                if (!string.IsNullOrEmpty(incoming.RefreshToken)) target.RefreshToken = incoming.RefreshToken;
                if (!string.IsNullOrEmpty(incoming.GuardData)) target.GuardData = incoming.GuardData;
                target.UpdatedUtc = incoming.UpdatedUtc;
            }
            else
            {
                if (string.IsNullOrEmpty(target.Password) && !string.IsNullOrEmpty(incoming.Password)) target.Password = incoming.Password;
                if (string.IsNullOrEmpty(target.SharedSecret) && !string.IsNullOrEmpty(incoming.SharedSecret)) target.SharedSecret = incoming.SharedSecret;
                if (string.IsNullOrEmpty(target.RefreshToken) && !string.IsNullOrEmpty(incoming.RefreshToken)) target.RefreshToken = incoming.RefreshToken;
                if (string.IsNullOrEmpty(target.GuardData) && !string.IsNullOrEmpty(incoming.GuardData)) target.GuardData = incoming.GuardData;
            }

            bool targetIsJson = !string.IsNullOrEmpty(target.Source) && target.Source.EndsWith(".json", StringComparison.OrdinalIgnoreCase);
            bool incomingIsJson = !string.IsNullOrEmpty(incoming.Source) && incoming.Source.EndsWith(".json", StringComparison.OrdinalIgnoreCase);
            if (incomingIsJson && !targetIsJson)
                target.Source = incoming.Source;
            else if (string.IsNullOrEmpty(target.Source) && !string.IsNullOrEmpty(incoming.Source))
                target.Source = incoming.Source;
        }

        void Add(BotAccount a, string source, DateTime fileUtc)
        {
            if (a == null || string.IsNullOrWhiteSpace(a.Username)) return;
            a.Username = a.Username.Trim();
            a.Source = source;
            if (a.UpdatedUtc == DateTime.MinValue) a.UpdatedUtc = fileUtc;
            if (seen.TryGetValue(a.Username, out int idx))
            {
                MergeInto(list[idx], a);
                return;
            }
            seen[a.Username] = list.Count;
            list.Add(a);
        }

        void ScanDirectory(string scanDir)
        {
            if (string.IsNullOrEmpty(scanDir) || !Directory.Exists(scanDir)) return;
            string[] files;
            try { files = Directory.GetFiles(scanDir, "*", SearchOption.AllDirectories); }
            catch { return; }
            Array.Sort(files, StringComparer.OrdinalIgnoreCase);
            foreach (var f in files)
            {
                string ext = Path.GetExtension(f).ToLowerInvariant();
                string name = Path.GetFileName(f);
                DateTime fileUtc = DateTime.MinValue;
                try { fileUtc = File.GetLastWriteTimeUtc(f); } catch { }
                try
                {
                    switch (ext)
                    {
                        case ".mafile":
                            Add(LoadMaFile(f), name, fileUtc);
                            break;
                        case ".json":
                            foreach (var a in LoadJson(f)) Add(a, name, fileUtc);
                            break;
                        case ".txt":
                        case ".list":
                            foreach (var a in LoadText(f)) Add(a, name, fileUtc);
                            break;
                    }
                }
                catch { }
            }
        }

        ScanDirectory(dir);
        if (useBackup && !dirHasFiles && !string.Equals(Path.GetFullPath(dir).TrimEnd('\\', '/'), Path.GetFullPath(backupDir).TrimEnd('\\', '/'), StringComparison.OrdinalIgnoreCase))
        {
            ScanDirectory(backupDir);
        }

        // Merge BotSessions token/guard into loaded accounts when missing or fresher.
        foreach (var acc in list)
        {
            var (sessTok, sessGuard, sessUtc) = BotSessions.LoadWithTime(acc.Username);
            if (!string.IsNullOrEmpty(sessTok) && (string.IsNullOrEmpty(acc.RefreshToken) || sessUtc >= acc.UpdatedUtc))
                acc.RefreshToken = sessTok;
            if (!string.IsNullOrEmpty(sessGuard) && (string.IsNullOrEmpty(acc.GuardData) || sessUtc >= acc.UpdatedUtc))
                acc.GuardData = sessGuard;
            if (sessUtc > acc.UpdatedUtc && (!string.IsNullOrEmpty(sessTok) || !string.IsNullOrEmpty(sessGuard)))
                acc.UpdatedUtc = sessUtc;
        }

        // Sync merged JSON accounts back to both active dir and LocalAppData backup when out of sync.
        if (useBackup)
        {
            foreach (var acc in list)
            {
                bool shouldSync = (!string.IsNullOrEmpty(acc.Source) && acc.Source.EndsWith(".json", StringComparison.OrdinalIgnoreCase))
                    || acc.HasToken || acc.HasPassword;
                if (!shouldSync) continue;

                string fileName = SanitizeFileName(acc.Username) + ".json";
                string activePath = Path.Combine(dir, fileName);
                string backupPath = Path.Combine(backupDir, fileName);

                bool NeedsWrite(string path)
                {
                    if (!File.Exists(path)) return true;
                    try
                    {
                        var disk = LoadJsonObject(path);
                        if (disk == null) return true;
                        if (disk.UpdatedUtc < acc.UpdatedUtc) return true;
                        if (string.IsNullOrEmpty(disk.Password) && acc.HasPassword) return true;
                        if (string.IsNullOrEmpty(disk.SharedSecret) && !string.IsNullOrEmpty(acc.SharedSecret)) return true;
                        if (string.IsNullOrEmpty(disk.RefreshToken) && acc.HasToken) return true;
                        if (string.IsNullOrEmpty(disk.GuardData) && !string.IsNullOrEmpty(acc.GuardData)) return true;
                        return false;
                    }
                    catch { return true; }
                }

                if (NeedsWrite(activePath) || NeedsWrite(backupPath))
                {
                    try { WriteMergedJson(dir, backupDir, acc, includePassword: acc.HasPassword, allowClearPassword: false, allowClearTokens: false, syncBackup: true); } catch { }
                }
            }
        }

        return list;
    }

    // Higher is better when the same username shows up in several files.
    private static int Score(BotAccount a) =>
        (a.HasPassword ? 2 : 0) + (a.HasToken ? 1 : 0);

    // Steam Desktop Authenticator maFile. Adds the optional password key for login and the
    // cached session/refresh token when present.
    private static BotAccount LoadMaFile(string file) => LoadJsonObject(file);

    // {"username":"..","password":"..","sharedSecret":".."}, JSON array [...], or {"accounts":[...]} (also accepts maFile-style keys).
    private static IEnumerable<BotAccount> LoadJson(string file)
    {
        DateTime fileUtc = DateTime.MinValue;
        try { fileUtc = File.GetLastWriteTimeUtc(file); } catch { }
        JsonElement j;
        try { j = JsonDocument.Parse(File.ReadAllText(file)).RootElement; }
        catch { yield break; }

        if (j.ValueKind == JsonValueKind.Array)
        {
            foreach (var elem in j.EnumerateArray())
            {
                var parsed = ParseJsonElement(elem, fileUtc);
                if (parsed != null) yield return parsed;
            }
            yield break;
        }

        if (j.ValueKind == JsonValueKind.Object)
        {
            foreach (var p in j.EnumerateObject())
            {
                if (Norm(p.Name) == "accounts" && p.Value.ValueKind == JsonValueKind.Array)
                {
                    foreach (var elem in p.Value.EnumerateArray())
                    {
                        var parsed = ParseJsonElement(elem, fileUtc);
                        if (parsed != null) yield return parsed;
                    }
                    yield break;
                }
            }

            var single = ParseJsonElement(j, fileUtc);
            if (single != null) yield return single;
        }
    }

    private static BotAccount LoadJsonObject(string file)
    {
        DateTime fileUtc = DateTime.MinValue;
        try { fileUtc = File.GetLastWriteTimeUtc(file); } catch { }
        var j = JsonDocument.Parse(File.ReadAllText(file)).RootElement;
        return ParseJsonElement(j, fileUtc);
    }

    private static BotAccount ParseJsonElement(JsonElement j, DateTime fallbackUtc)
    {
        if (j.ValueKind != JsonValueKind.Object) return null;

        DateTime updatedUtc = DateTime.MinValue;
        string rawUpdated = GetStr(j, "updated_utc") ?? GetStr(j, "updatedUtc");
        if (!string.IsNullOrEmpty(rawUpdated) && DateTime.TryParse(rawUpdated, null, System.Globalization.DateTimeStyles.RoundtripKind, out var parsed))
            updatedUtc = parsed.ToUniversalTime();
        else
            updatedUtc = fallbackUtc;

        return new BotAccount
        {
            Username = GetStr(j, "account_name") ?? GetStr(j, "username") ?? GetStr(j, "login_name") ?? GetStr(j, "steam_username"),
            Password = ReadPw(j),
            SharedSecret = ReadSecret(j),
            RefreshToken = ReadToken(j),
            GuardData = GetStr(j, "guard_data") ?? GetStr(j, "guardData"),
            UpdatedUtc = updatedUtc
        };
    }

    // Plain text: one account per line, "user:pass" or "user:pass:sharedSecret". Lines starting
    // with # or // are ignored.
    private static IEnumerable<BotAccount> LoadText(string file)
    {
        foreach (var raw in File.ReadAllLines(file))
        {
            var line = raw.Trim();
            if (line.Length == 0 || line.StartsWith("#") || line.StartsWith("//")) continue;
            var parts = line.Split(':');
            if (parts.Length < 2) continue;
            var a = new BotAccount
            {
                Username = parts[0].Trim(),
                Password = parts[1].Trim(),
                SharedSecret = parts.Length >= 3 ? parts[2].Trim() : null
            };
            yield return a;
        }
    }

    private static string ReadPw(JsonElement j) => GetStr(j, "pass" + "word");
    private static string ReadSecret(JsonElement j) =>
        GetStr(j, "shared" + "_secret") ?? GetStr(j, "shared" + "Secret");
    private static string ReadToken(JsonElement j)
    {
        string t = GetStr(j, "refresh" + "_token") ?? GetStr(j, "refresh" + "Token") ?? GetStr(j, "token");
        if (t != null) return t;
        if (j.ValueKind != JsonValueKind.Object) return null;
        foreach (var p in j.EnumerateObject())
            if (Norm(p.Name) == "session" && p.Value.ValueKind == JsonValueKind.Object)
                return GetStr(p.Value, "refresh" + "_token") ?? GetStr(p.Value, "refresh" + "Token") ?? GetStr(p.Value, "token");
        return null;
    }

    private static string Norm(string s)
    {
        if (string.IsNullOrEmpty(s)) return "";
        var sb = new StringBuilder(s.Length);
        foreach (char c in s) if (char.IsLetterOrDigit(c)) sb.Append(char.ToLowerInvariant(c));
        return sb.ToString();
    }

    private static string GetStr(JsonElement j, string key)
    {
        if (j.ValueKind != JsonValueKind.Object) return null;
        string want = Norm(key);
        foreach (var p in j.EnumerateObject())
            if (Norm(p.Name) == want && p.Value.ValueKind == JsonValueKind.String)
                return p.Value.GetString();
        return null;
    }

    public static string SaveJson(
        string accountsDir,
        BotAccount account,
        bool includePassword,
        bool allowClearPassword = false,
        bool allowClearTokens = false)
    {
        if (account == null || string.IsNullOrWhiteSpace(account.Username))
            throw new ArgumentException("Username is required.", nameof(account));

        bool syncBackup = !IsTempPath(accountsDir);
        if (syncBackup)
            ActiveAccountsDir = accountsDir;

        return WriteMergedJson(accountsDir, PersistentAccountsDir, account, includePassword, allowClearPassword, allowClearTokens, syncBackup);
    }

    private static string WriteMergedJson(
        string accountsDir,
        string backupDir,
        BotAccount account,
        bool includePassword,
        bool allowClearPassword,
        bool allowClearTokens,
        bool syncBackup)
    {
        Directory.CreateDirectory(accountsDir);
        string fileName = SanitizeFileName(account.Username) + ".json";
        string fullPath = Path.Combine(accountsDir, fileName);
        string backupPath = syncBackup ? Path.Combine(backupDir, fileName) : null;

        BotAccount existing = null;
        void TryMergeExisting(string path)
        {
            if (string.IsNullOrEmpty(path) || !File.Exists(path)) return;
            try
            {
                var disk = LoadJsonObject(path);
                if (disk == null) return;
                if (existing == null)
                {
                    existing = disk;
                    return;
                }
                if (disk.UpdatedUtc > existing.UpdatedUtc)
                {
                    if (!string.IsNullOrEmpty(disk.Password)) existing.Password = disk.Password;
                    if (!string.IsNullOrEmpty(disk.SharedSecret)) existing.SharedSecret = disk.SharedSecret;
                    if (!string.IsNullOrEmpty(disk.RefreshToken)) existing.RefreshToken = disk.RefreshToken;
                    if (!string.IsNullOrEmpty(disk.GuardData)) existing.GuardData = disk.GuardData;
                    existing.UpdatedUtc = disk.UpdatedUtc;
                }
                else
                {
                    if (string.IsNullOrEmpty(existing.Password) && !string.IsNullOrEmpty(disk.Password)) existing.Password = disk.Password;
                    if (string.IsNullOrEmpty(existing.SharedSecret) && !string.IsNullOrEmpty(disk.SharedSecret)) existing.SharedSecret = disk.SharedSecret;
                    if (string.IsNullOrEmpty(existing.RefreshToken) && !string.IsNullOrEmpty(disk.RefreshToken)) existing.RefreshToken = disk.RefreshToken;
                    if (string.IsNullOrEmpty(existing.GuardData) && !string.IsNullOrEmpty(disk.GuardData)) existing.GuardData = disk.GuardData;
                }
            }
            catch { }
        }

        TryMergeExisting(fullPath);
        if (syncBackup)
            TryMergeExisting(backupPath);

        string pw = (includePassword && !string.IsNullOrEmpty(account.Password))
            ? account.Password
            : (!allowClearPassword ? existing?.Password : null);
        string secret = !string.IsNullOrEmpty(account.SharedSecret)
            ? account.SharedSecret
            : existing?.SharedSecret;
        string tok = !string.IsNullOrEmpty(account.RefreshToken)
            ? account.RefreshToken
            : (!allowClearTokens ? existing?.RefreshToken : null);
        string guard = !string.IsNullOrEmpty(account.GuardData)
            ? account.GuardData
            : (!allowClearTokens ? existing?.GuardData : null);

        DateTime nowUtc = DateTime.UtcNow;
        var payload = new Dictionary<string, string>
        {
            ["username"] = account.Username.Trim(),
            ["updatedUtc"] = nowUtc.ToString("O")
        };
        if (!string.IsNullOrEmpty(pw))
            payload["password"] = pw;
        if (!string.IsNullOrEmpty(secret))
            payload["sharedSecret"] = secret;
        if (!string.IsNullOrEmpty(tok))
            payload["refreshToken"] = tok;
        if (!string.IsNullOrEmpty(guard))
            payload["guardData"] = guard;

        string json = JsonSerializer.Serialize(payload, new JsonSerializerOptions { WriteIndented = true });
        if (syncBackup)
        {
            try { OnLocalAccountJsonWritten?.Invoke(); } catch { }
        }
        AtomicWriteAllText(fullPath, json);
        if (syncBackup && !string.IsNullOrEmpty(backupPath))
        {
            try
            {
                Directory.CreateDirectory(backupDir);
                AtomicWriteAllText(backupPath, json);
            }
            catch { }
        }

        account.Password = pw;
        account.SharedSecret = secret;
        account.RefreshToken = tok;
        account.GuardData = guard;
        account.UpdatedUtc = nowUtc;
        account.Source = fileName;
        return fullPath;
    }

    public static void SaveAllJson(string accountsDir, IEnumerable<BotAccount> accounts)
    {
        if (string.IsNullOrWhiteSpace(accountsDir) || accounts == null) return;
        foreach (var acc in accounts)
        {
            if (acc == null || string.IsNullOrWhiteSpace(acc.Username)) continue;
            if (!acc.HasPassword && !acc.HasToken && string.IsNullOrEmpty(acc.SharedSecret) && string.IsNullOrEmpty(acc.GuardData))
                continue;
            try
            {
                SaveJson(accountsDir, acc, includePassword: acc.HasPassword, allowClearPassword: false, allowClearTokens: false);
            }
            catch { }
        }
    }

    public static void UpdateTokens(string accountsDir, string username, string refreshToken, string guardData)
    {
        if (string.IsNullOrWhiteSpace(accountsDir) || string.IsNullOrWhiteSpace(username)) return;
        if (string.IsNullOrEmpty(refreshToken) && string.IsNullOrEmpty(guardData)) return;
        try
        {
            var acc = new BotAccount
            {
                Username = username.Trim(),
                RefreshToken = refreshToken,
                GuardData = guardData
            };
            SaveJson(accountsDir, acc, includePassword: true, allowClearPassword: false, allowClearTokens: false);
        }
        catch { }
    }

    public static void DeleteAccount(string accountsDir, BotAccount acc)
    {
        if (acc == null || string.IsNullOrWhiteSpace(acc.Username)) return;
        bool cleanBackup = !IsTempPath(accountsDir);
        string safeFile = SanitizeFileName(acc.Username) + ".json";

        void TryDelete(string path)
        {
            try
            {
                if (!string.IsNullOrEmpty(path) && File.Exists(path))
                    File.Delete(path);
            }
            catch { }
        }

        if (!string.IsNullOrEmpty(acc.Source))
        {
            string ext = Path.GetExtension(acc.Source).ToLowerInvariant();
            if (ext is ".json" or ".mafile")
            {
                TryDelete(Path.Combine(accountsDir, acc.Source));
                if (cleanBackup)
                    TryDelete(Path.Combine(PersistentAccountsDir, acc.Source));
            }
        }

        TryDelete(Path.Combine(accountsDir, safeFile));
        if (cleanBackup)
            TryDelete(Path.Combine(PersistentAccountsDir, safeFile));
    }

}

public static class BotSessions
{
    public sealed class Rec
    {
        public string RefreshToken { get; set; }
        public string GuardData { get; set; }
        public DateTime UpdatedUtc { get; set; }
    }

    private static readonly object gate = new object();
    private static Dictionary<string, Rec> map;
    private static string FilePath => Path.Combine(Program.ResolveEngineBaseDir(), "sessions.json");
    private static string BackupPath => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "BananaBotEngine", "sessions.json");

    private static Dictionary<string, Rec> TryReadDict(string path)
    {
        try
        {
            if (string.IsNullOrEmpty(path) || !File.Exists(path)) return null;
            var d = JsonSerializer.Deserialize<Dictionary<string, Rec>>(File.ReadAllText(path));
            return d;
        }
        catch { return null; }
    }

    private static bool MergeInto(Dictionary<string, Rec> dst, Dictionary<string, Rec> src)
    {
        if (src == null || src.Count == 0) return false;
        bool changed = false;
        foreach (var kv in src)
        {
            if (kv.Value == null) continue;
            string k = Key(kv.Key);
            if (!dst.TryGetValue(k, out var have) || have == null)
            {
                dst[k] = new Rec
                {
                    RefreshToken = kv.Value.RefreshToken,
                    GuardData = kv.Value.GuardData,
                    UpdatedUtc = kv.Value.UpdatedUtc
                };
                changed = true;
                continue;
            }
            bool srcNewer = kv.Value.UpdatedUtc > have.UpdatedUtc;
            if (srcNewer)
            {
                if (!string.IsNullOrEmpty(kv.Value.RefreshToken) && kv.Value.RefreshToken != have.RefreshToken)
                {
                    have.RefreshToken = kv.Value.RefreshToken;
                    changed = true;
                }
                if (!string.IsNullOrEmpty(kv.Value.GuardData) && kv.Value.GuardData != have.GuardData)
                {
                    have.GuardData = kv.Value.GuardData;
                    changed = true;
                }
                have.UpdatedUtc = kv.Value.UpdatedUtc;
            }
            else
            {
                if (string.IsNullOrEmpty(have.RefreshToken) && !string.IsNullOrEmpty(kv.Value.RefreshToken))
                {
                    have.RefreshToken = kv.Value.RefreshToken;
                    changed = true;
                }
                if (string.IsNullOrEmpty(have.GuardData) && !string.IsNullOrEmpty(kv.Value.GuardData))
                {
                    have.GuardData = kv.Value.GuardData;
                    changed = true;
                }
            }
        }
        return changed;
    }

    private static Dictionary<string, Rec> Map()
    {
        if (map != null) return map;
        bool useBackup = !BotAccount.IsTempPath(Program.ResolveEngineBaseDir());
        var local = TryReadDict(FilePath);
        var backup = useBackup ? TryReadDict(BackupPath) : null;

        if (useBackup && (local == null || local.Count == 0) && (backup == null || backup.Count == 0))
        {
            string ptrDir = BotAccount.TryGetPointerEngineDir();
            if (!string.IsNullOrEmpty(ptrDir))
            {
                var ptrDict = TryReadDict(Path.Combine(ptrDir, "sessions.json"));
                if (ptrDict != null && ptrDict.Count > 0)
                    backup = ptrDict;
            }
        }

        var merged = new Dictionary<string, Rec>(StringComparer.OrdinalIgnoreCase);
        if (local != null) MergeInto(merged, local);
        bool addedFromBackup = backup != null && MergeInto(merged, backup);
        map = merged;

        if (useBackup && merged.Count > 0)
        {
            bool backupMissingEntries = backup == null || backup.Count < merged.Count || (local != null && local.Count > backup.Count);
            if (addedFromBackup || backupMissingEntries || local == null || backup == null)
            {
                string json = JsonSerializer.Serialize(map, new JsonSerializerOptions { WriteIndented = true });
                try { BotAccount.AtomicWriteAllText(FilePath, json); } catch { }
                try { BotAccount.AtomicWriteAllText(BackupPath, json); } catch { }
            }
        }
        return map;
    }

    private static string Key(string user) => (user ?? "").Trim().ToLowerInvariant();

    public static (string token, string guard) Load(string user)
    {
        var (tok, guard, _) = LoadWithTime(user);
        return (tok, guard);
    }

    public static (string token, string guard, DateTime updatedUtc) LoadWithTime(string user)
    {
        lock (gate)
        {
            var m = Map();
            return m.TryGetValue(Key(user), out var r) && r != null
                ? (r.RefreshToken, r.GuardData, r.UpdatedUtc)
                : (null, null, DateTime.MinValue);
        }
    }

    public static (string primaryToken, string fallbackToken, string guardData) GetBestCredentials(BotAccount account)
    {
        if (account == null) return (null, null, null);
        var (sessTok, sessGuard, sessUtc) = LoadWithTime(account.Username);
        string accTok = account.RefreshToken;
        string accGuard = account.GuardData;

        string primaryTok;
        string fallbackTok = null;
        if (!string.IsNullOrEmpty(sessTok) && !string.IsNullOrEmpty(accTok))
        {
            if (sessUtc >= account.UpdatedUtc)
            {
                primaryTok = sessTok;
                if (!string.Equals(accTok, sessTok, StringComparison.Ordinal))
                    fallbackTok = accTok;
            }
            else
            {
                primaryTok = accTok;
                if (!string.Equals(sessTok, accTok, StringComparison.Ordinal))
                    fallbackTok = sessTok;
            }
        }
        else
        {
            primaryTok = !string.IsNullOrEmpty(sessTok) ? sessTok : accTok;
        }

        string guard;
        if (!string.IsNullOrEmpty(sessGuard) && !string.IsNullOrEmpty(accGuard))
            guard = sessUtc >= account.UpdatedUtc ? sessGuard : accGuard;
        else
            guard = !string.IsNullOrEmpty(sessGuard) ? sessGuard : accGuard;

        return (primaryTok, fallbackTok, guard);
    }

    public static void Save(string user, string token, string guard)
    {
        lock (gate)
        {
            var m = Map();
            var k = Key(user);
            if (!m.TryGetValue(k, out var r) || r == null) { r = new Rec(); m[k] = r; }
            if (!string.IsNullOrEmpty(token)) r.RefreshToken = token;
            if (!string.IsNullOrEmpty(guard)) r.GuardData = guard;
            r.UpdatedUtc = DateTime.UtcNow;
            string json = JsonSerializer.Serialize(m, new JsonSerializerOptions { WriteIndented = true });
            try { BotAccount.AtomicWriteAllText(FilePath, json); } catch { }
            if (!BotAccount.IsTempPath(Program.ResolveEngineBaseDir()))
            {
                try { BotAccount.AtomicWriteAllText(BackupPath, json); } catch { }
            }
        }
        if (!string.IsNullOrWhiteSpace(BotAccount.ActiveAccountsDir) && (!string.IsNullOrEmpty(token) || !string.IsNullOrEmpty(guard)))
        {
            try { BotAccount.UpdateTokens(BotAccount.ActiveAccountsDir, user, token, guard); } catch { }
        }
    }

    public static void Clear(string user)
    {
        lock (gate)
        {
            var m = Map();
            if (m.Remove(Key(user)))
            {
                string json = JsonSerializer.Serialize(m, new JsonSerializerOptions { WriteIndented = true });
                try { BotAccount.AtomicWriteAllText(FilePath, json); } catch { }
                if (!BotAccount.IsTempPath(Program.ResolveEngineBaseDir()))
                {
                    try { BotAccount.AtomicWriteAllText(BackupPath, json); } catch { }
                }
            }
        }
    }
}

public sealed class AuthBundle
{
    public SteamSession Steam;
    public string PlayFabId;
    public string SessionTicket;
    public string MothershipToken;
    public string MothershipId;
    public string SteamAuthIdForPhoton;
    public DateTime CreatedUtc = DateTime.UtcNow;

    public async Task<string> NewNonce()
    {
        SteamAuthIdForPhoton = await Auth.CachePlayFabId(SessionTicket, PlayFabId, MothershipToken, MothershipId);
        return await Steam.WebApiTicketHex(SteamAuthIdForPhoton);
    }
}

public sealed class SteamSession : IDisposable
{
    public SteamClient Client { get; }
    private readonly CallbackManager mgr;
    public SteamUser User { get; }
    public SteamAuthTicket Tickets { get; }
    public SteamID SteamId { get; private set; }
    public string Username { get; }
    public string LastRefreshToken { get; private set; }
    public string LastGuardData { get; private set; }
    public DateTime SignedInUtc { get; private set; }
    public bool IsSignedIn => !disposed && SteamId != null && Client != null && Client.IsConnected;
    private readonly string sessionFile;
    private volatile bool disposed;

    private SteamSession(SteamClient client, string username, string sessionFile)
    {
        Client = client;
        mgr = new CallbackManager(client);
        User = client.GetHandler<SteamUser>();
        Tickets = client.GetHandler<SteamAuthTicket>();
        Username = username;
        this.sessionFile = sessionFile;
        _ = Task.Run(() => { while (!disposed) mgr.RunWaitCallbacks(TimeSpan.FromMilliseconds(150)); });
    }

    public static SteamSession Connect(string username, string sessionFile, bool forceRefreshCm = false)
    {
        var servers = CmDirectory.Fetch(forceRefreshCm);
        var config = SteamConfiguration.Create(b => b
            .WithProtocolTypes(ProtocolTypes.WebSocket)
            .WithServerListProvider(new StaticServerProvider(servers))
            .WithDirectoryFetch(false)
            .WithConnectionTimeout(TimeSpan.FromSeconds(20)));
        var client = new SteamClient(config);
        var s = new SteamSession(client, username, sessionFile);
        return s;
    }

    public static bool IsTransientLogonError(EResult r) => r is
        EResult.TryAnotherCM or
        EResult.ServiceUnavailable or
        EResult.NoConnection or
        EResult.Timeout or
        EResult.Busy or
        EResult.ConnectFailed or
        EResult.Fail or
        EResult.RateLimitExceeded or
        EResult.RemoteDisconnect or
        EResult.NotLoggedOn;

    public static bool IsTransientErrorText(string err)
    {
        if (string.IsNullOrWhiteSpace(err)) return false;
        string[] needles =
        {
            "cm connect failed",
            "logon timeout",
            "disconnected",
            "TryAnotherCM",
            "ServiceUnavailable",
            "NoConnection",
            "Timeout",
            "Busy",
            "ConnectFailed",
            "RateLimitExceeded",
            "RemoteDisconnect",
            "NotLoggedOn"
        };
        foreach (var n in needles)
        {
            if (err.Contains(n, StringComparison.OrdinalIgnoreCase))
                return true;
        }
        return false;
    }

    public static async Task<(SteamSession session, bool ok, string error, bool transient)> ConnectAndLogOnAsync(
        BotAccount account,
        Action<string> statusLog = null,
        CancellationToken ct = default,
        bool allowInteractive = true,
        int maxAttempts = 3,
        bool skipSavedTokens = false,
        bool preferGuardCode = false)
    {
        if (account == null || string.IsNullOrWhiteSpace(account.Username))
            return (null, false, "invalid account", false);

        string primaryTok = null;
        string fallbackTok = null;
        string guardData;
        if (skipSavedTokens)
        {
            var (_, _, bestGuard) = BotSessions.GetBestCredentials(account);
            guardData = bestGuard;
        }
        else
        {
            (primaryTok, fallbackTok, guardData) = BotSessions.GetBestCredentials(account);
        }

        if (string.IsNullOrEmpty(account.Password) && string.IsNullOrEmpty(primaryTok) && string.IsNullOrEmpty(fallbackTok))
            return (null, false, "no password or refresh token in the account file", false);

        int attempts = Math.Max(1, maxAttempts);
        string lastErr = "logon failed";
        bool lastTransient = false;

        for (int attempt = 1; attempt <= attempts; attempt++)
        {
            if (ct.IsCancellationRequested)
                return (null, false, "cancelled", false);

            if (attempt > 1)
            {
                int delayMs = attempt == 2 ? 1500 : 3500;
                statusLog?.Invoke($"Retrying Steam sign-in ({attempt}/{attempts})...");
                try { await Task.Delay(delayMs, ct); }
                catch (OperationCanceledException) { return (null, false, "cancelled", false); }
            }

            SteamSession steam = null;
            try
            {
                steam = Connect(account.Username, account.SessionFile, forceRefreshCm: attempt >= 2);
                var (ok, err) = await steam.LogOn(
                    account.Password,
                    primaryTok,
                    account.SharedSecret,
                    guardData,
                    statusLog,
                    ct,
                    allowInteractive,
                    fallbackRefreshToken: fallbackTok,
                    preferGuardCode: preferGuardCode);

                if (ok)
                {
                    if (!string.IsNullOrEmpty(steam.LastRefreshToken))
                        account.RefreshToken = steam.LastRefreshToken;
                    if (!string.IsNullOrEmpty(steam.LastGuardData))
                        account.GuardData = steam.LastGuardData;
                    BotSessions.Save(account.Username, account.RefreshToken, account.GuardData);
                    if (!string.IsNullOrEmpty(BotAccount.ActiveAccountsDir))
                        BotAccount.UpdateTokens(BotAccount.ActiveAccountsDir, account.Username, account.RefreshToken, account.GuardData);
                    return (steam, true, null, false);
                }

                try { steam.Dispose(); } catch { }
                lastErr = err ?? "logon failed";
                lastTransient = IsTransientErrorText(lastErr);
                if (!lastTransient || string.Equals(lastErr, "cancelled", StringComparison.OrdinalIgnoreCase))
                    return (null, false, lastErr, false);
            }
            catch (OperationCanceledException)
            {
                try { steam?.Dispose(); } catch { }
                return (null, false, "cancelled", false);
            }
            catch (Exception ex)
            {
                try { steam?.Dispose(); } catch { }
                lastErr = ex.Message;
                lastTransient = IsTransientErrorText(lastErr);
                if (!lastTransient)
                    return (null, false, lastErr, false);
            }
        }

        return (null, false, lastErr, lastTransient);
    }

    public async Task<(bool ok, string error)> LogOn(
        string password,
        string refreshToken,
        string sharedSecret,
        string guardData,
        Action<string> statusLog = null,
        CancellationToken ct = default,
        bool allowInteractive = true,
        string fallbackRefreshToken = null,
        bool preferGuardCode = false)
    {
        if (string.IsNullOrEmpty(password) && string.IsNullOrEmpty(refreshToken) && string.IsNullOrEmpty(fallbackRefreshToken))
            return (false, "no password or refresh token in the account file");

        if (ct.IsCancellationRequested)
            return (false, "cancelled");

        TaskCompletionSource<SteamUser.LoggedOnCallback> current = null;
        TaskCompletionSource<bool> connected = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        TaskCompletionSource<bool> disconnectedDuringLogon = null;

        mgr.Subscribe<SteamClient.ConnectedCallback>(_ => connected.TrySetResult(true));
        mgr.Subscribe<SteamClient.DisconnectedCallback>(_ =>
        {
            connected.TrySetResult(false);
            disconnectedDuringLogon?.TrySetResult(true);
        });
        mgr.Subscribe<SteamUser.LoggedOnCallback>(cb => current?.TrySetResult(cb));

        async Task<bool> EnsureConnectedAsync(int timeoutMs)
        {
            if (Client.IsConnected) return true;
            connected = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            Client.Connect();
            try
            {
                var connDone = await Task.WhenAny(connected.Task, Task.Delay(timeoutMs, ct));
                return connDone == connected.Task && connected.Task.Result && Client.IsConnected;
            }
            catch (OperationCanceledException)
            {
                return false;
            }
        }

        statusLog?.Invoke("Connecting to Steam CM...");
        if (!await EnsureConnectedAsync(30000))
            return ct.IsCancellationRequested ? (false, "cancelled") : (false, "cm connect failed");

        bool havePassword = !string.IsNullOrEmpty(password);
        string token = !string.IsNullOrEmpty(refreshToken) ? refreshToken : fallbackRefreshToken;
        if (token == fallbackRefreshToken) fallbackRefreshToken = null;
        bool useToken = !string.IsNullOrEmpty(token);

        while (true)
        {
            if (ct.IsCancellationRequested)
                return (false, "cancelled");

            if (!useToken)
            {
                if (!Client.IsConnected)
                {
                    statusLog?.Invoke("Reconnecting to Steam CM...");
                    if (!await EnsureConnectedAsync(20000))
                        return ct.IsCancellationRequested ? (false, "cancelled") : (false, "cm connect failed");
                }

                // Modern Steam credentials auth (the flow steam-user / the working reference uses):
                // exchange username + password for a refresh token through the auth session, then log on
                // with that token. The legacy CMsgClientLogon password path is rejected with a bogus
                // InvalidPassword for some accounts.
                statusLog?.Invoke("Authenticating Steam credentials...");
                var auth = await CredentialsAuth(password, sharedSecret, guardData, statusLog, ct, allowInteractive, preferGuardCode);
                if (!auth.ok) return (false, auth.error);
                token = auth.token;
                if (!string.IsNullOrEmpty(auth.guard)) guardData = auth.guard;
                LastRefreshToken = token;
                LastGuardData = guardData;
                BotSessions.Save(Username, auth.token, auth.guard);
                if (!string.IsNullOrEmpty(BotAccount.ActiveAccountsDir))
                    BotAccount.UpdateTokens(BotAccount.ActiveAccountsDir, Username, auth.token, auth.guard);
            }
            else
            {
                statusLog?.Invoke("Signing in with saved refresh token...");
                LastRefreshToken = token;
                LastGuardData = guardData;
            }

            if (!Client.IsConnected)
            {
                statusLog?.Invoke("Reconnecting to Steam CM...");
                if (!await EnsureConnectedAsync(20000))
                    return ct.IsCancellationRequested ? (false, "cancelled") : (false, "cm connect failed");
            }

            current = new TaskCompletionSource<SteamUser.LoggedOnCallback>(TaskCreationOptions.RunContinuationsAsynchronously);
            disconnectedDuringLogon = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            User.LogOn(new SteamUser.LogOnDetails { Username = Username, AccessToken = token, ShouldRememberPassword = true });

            Task done;
            try
            {
                done = await Task.WhenAny(current.Task, disconnectedDuringLogon.Task, Task.Delay(30000, ct));
            }
            catch (OperationCanceledException)
            {
                return (false, "cancelled");
            }
            if (ct.IsCancellationRequested)
                return (false, "cancelled");
            if (done == disconnectedDuringLogon.Task)
                return (false, "disconnected during logon");
            if (done != current.Task)
                return (false, "logon timeout");
            var lo = current.Task.Result;

            if (lo.Result == EResult.OK)
            {
                SteamId = User.SteamID;
                SignedInUtc = DateTime.UtcNow;
                LastRefreshToken = token;
                LastGuardData = guardData;
                BotSessions.Save(Username, token, guardData);
                if (!string.IsNullOrEmpty(BotAccount.ActiveAccountsDir))
                    BotAccount.UpdateTokens(BotAccount.ActiveAccountsDir, Username, token, guardData);
                statusLog?.Invoke($"Signed in as {SteamId}");
                return (true, null);
            }

            // Never abandon/invalidate a saved token on transient Steam/CM failures.
            if (IsTransientLogonError(lo.Result))
                return (false, "logon " + lo.Result);

            if (useToken && !string.IsNullOrEmpty(fallbackRefreshToken) && fallbackRefreshToken != token)
            {
                statusLog?.Invoke($"Primary token rejected ({lo.Result}); trying backup saved token...");
                token = fallbackRefreshToken;
                fallbackRefreshToken = null;
                continue;
            }

            if (useToken && havePassword)
            {
                if (allowInteractive || !string.IsNullOrEmpty(sharedSecret) || !string.IsNullOrEmpty(guardData))
                {
                    // Stale/invalid saved token: retry once through the credentials flow.
                    statusLog?.Invoke($"Saved token rejected ({lo.Result}); retrying with password...");
                    useToken = false;
                    continue;
                }
                return (false, $"saved token rejected ({lo.Result}); sign in required");
            }

            return (false, "logon " + lo.Result);
        }
    }

    private async Task<(bool ok, string token, string guard, string error)> CredentialsAuth(
        string password,
        string sharedSecret,
        string guardData,
        Action<string> statusLog,
        CancellationToken ct,
        bool allowInteractive,
        bool preferGuardCode = false)
    {
        try
        {
            var details = new SteamKit2.Authentication.AuthSessionDetails
            {
                Username = Username,
                Password = password,
                IsPersistentSession = true,
                GuardData = string.IsNullOrEmpty(guardData) ? null : guardData,
                Authenticator = new AutoAuthenticator(sharedSecret, Username, statusLog, allowInteractive, preferGuardCode)
            };

            var session = await Client.Authentication.BeginAuthSessionViaCredentialsAsync(details);
            var poll = await session.PollingWaitForResultAsync(ct);
            if (poll == null || string.IsNullOrEmpty(poll.RefreshToken))
                return (false, null, null, "credentials auth returned no token");
            return (true, poll.RefreshToken, poll.NewGuardData, null);
        }
        catch (OperationCanceledException)
        {
            return (false, null, null, "cancelled");
        }
        catch (Exception e)
        {
            return (false, null, null, "credentials auth: " + e.Message);
        }
    }

    internal sealed class AutoAuthenticator : SteamKit2.Authentication.IAuthenticator
    {
        private readonly string secret;
        private readonly string user;
        private readonly Action<string> statusLog;
        private readonly bool allowInteractive;
        private readonly bool preferGuardCode;
        private readonly Func<string, SteamGuardMobileChoice> mobilePromptOverride;
        private string prefilledDeviceCode;

        public AutoAuthenticator(
            string secret,
            string user,
            Action<string> statusLog,
            bool allowInteractive,
            bool preferGuardCode = false,
            Func<string, SteamGuardMobileChoice> mobilePromptOverride = null)
        {
            this.secret = secret;
            this.user = user;
            this.statusLog = statusLog;
            this.allowInteractive = allowInteractive;
            this.preferGuardCode = preferGuardCode;
            this.mobilePromptOverride = mobilePromptOverride;
        }

        public Task<string> GetDeviceCodeAsync(bool previousCodeWasIncorrect)
        {
            if (!previousCodeWasIncorrect && !string.IsNullOrEmpty(prefilledDeviceCode))
            {
                string submitted = prefilledDeviceCode;
                prefilledDeviceCode = null;
                statusLog?.Invoke($"Submitting Steam Guard code for {user}...");
                return Task.FromResult(submitted);
            }
            if (!string.IsNullOrEmpty(secret))
            {
                statusLog?.Invoke("Generating 2FA code from shared secret...");
                return Task.FromResult(SteamSession.Totp(secret));
            }
            if (!allowInteractive)
                return Task.FromResult("");

            statusLog?.Invoke($"Steam Guard authenticator code requested for {user}...");
            string body = previousCodeWasIncorrect
                ? $"That Steam Guard code was incorrect or expired.\n\nEnter the current 5-character code shown in the Steam Mobile App for \"{user}\":"
                : $"Enter the 5-character Steam Guard code shown in the Steam Mobile App for \"{user}\":";
            string code = SteamGuardPrompt.Ask(
                "Enter Steam Guard Code",
                body,
                isRetryError: previousCodeWasIncorrect);
            if (string.IsNullOrEmpty(code))
                throw new OperationCanceledException("Steam Guard cancelled by user.");
            return Task.FromResult(code);
        }

        public Task<string> GetEmailCodeAsync(string emailDomain, bool previousCodeWasIncorrect)
        {
            if (!allowInteractive)
                return Task.FromResult("");
            string where = string.IsNullOrEmpty(emailDomain) ? "" : $"\n\nEmailed to an address @{emailDomain}.";
            statusLog?.Invoke($"Steam Guard email code requested for {user}...");
            string prefix = previousCodeWasIncorrect ? "That code was incorrect or expired.\n\n" : "";
            string code = SteamGuardPrompt.Ask(
                "Steam Guard Email Code",
                $"{prefix}Steam is asking for a Steam Guard code to sign in to \"{user}\".{where}\n\nEnter the code Steam emailed you:",
                isRetryError: previousCodeWasIncorrect);
            if (string.IsNullOrEmpty(code))
                throw new OperationCanceledException("Steam Guard cancelled by user.");
            return Task.FromResult(code);
        }

        public Task<bool> AcceptDeviceConfirmationAsync()
        {
            // If we have a Base32 shared secret, skip phone push and generate TOTP automatically.
            if (!string.IsNullOrEmpty(secret))
                return Task.FromResult(false);

            if (!allowInteractive)
                return Task.FromResult(false);

            if (preferGuardCode)
            {
                statusLog?.Invoke("Using 5-character Steam Guard code instead of phone approval...");
                return Task.FromResult(false);
            }

            var prompt = mobilePromptOverride ?? SteamGuardPrompt.AskMobileApprovalOrCode;
            var choice = prompt(user);
            if (choice.Cancelled)
                throw new OperationCanceledException("Steam Guard cancelled by user.");

            if (choice.UsePushApproval)
            {
                statusLog?.Invoke("Waiting for Steam Mobile App approval on your phone...");
                return Task.FromResult(true);
            }

            prefilledDeviceCode = SteamGuardPrompt.NormalizeSteamGuardCode(choice.Code);
            statusLog?.Invoke("Submitting Steam Guard code...");
            return Task.FromResult(false);
        }
    }

    public async Task<string> WebApiTicketHex(string identity)
    {
        if (!IsSignedIn) throw new Exception("steam session disconnected");
        var ticketTask = Tickets.GetAuthTicketForWebApi(uint.Parse(Auth.SteamAppId), identity);
        var done = await Task.WhenAny(ticketTask, Task.Delay(15000));
        if (done != ticketTask)
            throw new TimeoutException("steam webapi ticket timeout");
        var info = await ticketTask;
        return BitConverter.ToString(info.Ticket).Replace("-", "").ToLowerInvariant();
    }

    public async Task<string> SessionTicketHex()
    {
        if (!IsSignedIn) throw new Exception("steam session disconnected");
        var ticketTask = Tickets.GetAuthSessionTicket(uint.Parse(Auth.SteamAppId));
        var done = await Task.WhenAny(ticketTask, Task.Delay(15000));
        if (done != ticketTask)
            throw new TimeoutException("steam session ticket timeout");
        var info = await ticketTask;
        return BitConverter.ToString(info.Ticket).Replace("-", "").ToLowerInvariant();
    }

    public void Dispose()
    {
        disposed = true;
        try { Client.Disconnect(); } catch { }
    }

    private static string Totp(string base32)
    {
        const string alpha = "ABCDEFGHIJKLMNOPQRSTUVWXYZ234567";
        base32 = base32.Trim().TrimEnd('=').Replace(" ", "").ToUpperInvariant();
        int bits = 0, value = 0;
        var outb = new List<byte>();
        foreach (char c in base32)
        {
            int idx = alpha.IndexOf(c);
            if (idx < 0) continue;
            value = (value << 5) | idx; bits += 5;
            if (bits >= 8) { outb.Add((byte)((value >> (bits - 8)) & 0xFF)); bits -= 8; }
        }
        long time = DateTimeOffset.UtcNow.ToUnixTimeSeconds() / 30;
        var counter = new byte[8];
        for (int i = 7; i >= 0; i--) { counter[i] = (byte)(time & 0xFF); time >>= 8; }
        using var hmac = new HMACSHA1(outb.ToArray());
        var hash = hmac.ComputeHash(counter);
        int off = hash[hash.Length - 1] & 0x0F;
        int bin = ((hash[off] & 0x7F) << 24) | ((hash[off + 1] & 0xFF) << 16) | ((hash[off + 2] & 0xFF) << 8) | (hash[off + 3] & 0xFF);
        return (bin % 100000).ToString("D5");
    }
}

public readonly record struct SteamGuardMobileChoice(bool Cancelled, bool UsePushApproval, string Code);

public static class SteamGuardPrompt
{
    private static readonly System.Drawing.Color BgDark = System.Drawing.Color.FromArgb(0x18, 0x1A, 0x20);
    private static readonly System.Drawing.Color BgInput = System.Drawing.Color.FromArgb(0x23, 0x27, 0x30);
    private static readonly System.Drawing.Color FgText = System.Drawing.Color.FromArgb(0xF3, 0xF4, 0xF6);
    private static readonly System.Drawing.Color FgMuted = System.Drawing.Color.FromArgb(0xB4, 0xBA, 0xC6);
    private static readonly System.Drawing.Color FgError = System.Drawing.Color.FromArgb(0xF8, 0x71, 0x71);
    private static readonly System.Drawing.Color AccentBlue = System.Drawing.Color.FromArgb(0x25, 0x63, 0xEB);
    private static readonly System.Drawing.Color BtnDark = System.Drawing.Color.FromArgb(0x2E, 0x34, 0x40);

    public static string NormalizeSteamGuardCode(string raw)
    {
        if (string.IsNullOrWhiteSpace(raw)) return "";
        return raw.Trim().Replace(" ", "").Replace("-", "").ToUpperInvariant();
    }

    public static SteamGuardMobileChoice AskMobileApprovalOrCode(string username)
    {
        SteamGuardMobileChoice result = new(Cancelled: true, UsePushApproval: false, Code: "");
        var t = new Thread(() =>
        {
            try
            {
                SystemSounds.Exclamation.Play();
                using var form = new Form
                {
                    Text = "Steam Guard Mobile Authenticator",
                    FormBorderStyle = FormBorderStyle.FixedDialog,
                    StartPosition = FormStartPosition.CenterScreen,
                    ClientSize = new System.Drawing.Size(468, 252),
                    BackColor = BgDark,
                    ForeColor = FgText,
                    Font = new System.Drawing.Font("Segoe UI", 9.5f),
                    MinimizeBox = false,
                    MaximizeBox = false,
                    TopMost = true,
                    ShowInTaskbar = true
                };

                var label = new Label
                {
                    Text = $"Steam Guard is enabled on \"{username}\".\n\nApprove the sign-in notification on your phone, or click \"Enter a code instead\" to type the 5-character code shown on your phone screen.",
                    Location = new System.Drawing.Point(18, 16),
                    Size = new System.Drawing.Size(432, 74),
                    ForeColor = FgMuted,
                    BackColor = BgDark,
                    AutoSize = false
                };

                var lblCodeHint = new Label
                {
                    Text = "5-character Steam Guard code from your phone:",
                    Location = new System.Drawing.Point(18, 96),
                    Size = new System.Drawing.Size(432, 20),
                    ForeColor = FgText,
                    BackColor = BgDark,
                    Visible = false
                };

                var box = new TextBox
                {
                    Location = new System.Drawing.Point(18, 120),
                    Size = new System.Drawing.Size(432, 34),
                    Font = new System.Drawing.Font("Consolas", 14f, System.Drawing.FontStyle.Bold),
                    CharacterCasing = CharacterCasing.Upper,
                    TextAlign = HorizontalAlignment.Center,
                    MaxLength = 10,
                    BackColor = BgInput,
                    ForeColor = FgText,
                    BorderStyle = BorderStyle.FixedSingle,
                    Visible = false
                };

                var btnApprove = new Button
                {
                    Text = "Approve on Phone",
                    Location = new System.Drawing.Point(18, 174),
                    Size = new System.Drawing.Size(148, 34),
                    FlatStyle = FlatStyle.Flat,
                    BackColor = AccentBlue,
                    ForeColor = FgText
                };
                btnApprove.FlatAppearance.BorderSize = 0;

                var btnCodeMode = new Button
                {
                    Text = "Enter a code instead",
                    Location = new System.Drawing.Point(174, 174),
                    Size = new System.Drawing.Size(166, 34),
                    FlatStyle = FlatStyle.Flat,
                    BackColor = BtnDark,
                    ForeColor = FgText
                };
                btnCodeMode.FlatAppearance.BorderSize = 0;

                var btnSubmitCode = new Button
                {
                    Text = "Sign In with Code",
                    Location = new System.Drawing.Point(18, 174),
                    Size = new System.Drawing.Size(166, 34),
                    FlatStyle = FlatStyle.Flat,
                    BackColor = AccentBlue,
                    ForeColor = FgText,
                    Enabled = false,
                    Visible = false
                };
                btnSubmitCode.FlatAppearance.BorderSize = 0;

                var btnCancel = new Button
                {
                    Text = "Cancel",
                    DialogResult = DialogResult.Cancel,
                    Location = new System.Drawing.Point(348, 174),
                    Size = new System.Drawing.Size(102, 34),
                    FlatStyle = FlatStyle.Flat,
                    BackColor = BtnDark,
                    ForeColor = FgMuted
                };
                btnCancel.FlatAppearance.BorderSize = 0;

                btnApprove.Click += (_, __) =>
                {
                    result = new SteamGuardMobileChoice(Cancelled: false, UsePushApproval: true, Code: "");
                    form.DialogResult = DialogResult.OK;
                    form.Close();
                };

                btnCodeMode.Click += (_, __) =>
                {
                    lblCodeHint.Visible = true;
                    box.Visible = true;
                    btnApprove.Visible = false;
                    btnCodeMode.Visible = false;
                    btnSubmitCode.Visible = true;
                    form.AcceptButton = btnSubmitCode;
                    box.Focus();
                };

                box.TextChanged += (_, __) =>
                {
                    btnSubmitCode.Enabled = NormalizeSteamGuardCode(box.Text).Length > 0;
                };

                btnSubmitCode.Click += (_, __) =>
                {
                    string norm = NormalizeSteamGuardCode(box.Text);
                    if (norm.Length == 0) return;
                    result = new SteamGuardMobileChoice(Cancelled: false, UsePushApproval: false, Code: norm);
                    form.DialogResult = DialogResult.OK;
                    form.Close();
                };

                form.Controls.Add(label);
                form.Controls.Add(lblCodeHint);
                form.Controls.Add(box);
                form.Controls.Add(btnApprove);
                form.Controls.Add(btnCodeMode);
                form.Controls.Add(btnSubmitCode);
                form.Controls.Add(btnCancel);
                form.AcceptButton = btnApprove;
                form.CancelButton = btnCancel;
                form.Shown += (_, __) => SystemSounds.Exclamation.Play();

                form.ShowDialog();
            }
            catch { }
        });
        t.SetApartmentState(ApartmentState.STA);
        t.IsBackground = true;
        t.Start();
        t.Join();
        return result;
    }

    public static string Ask(string title, string body, bool isRetryError = false)
    {
        string result = null;
        var t = new Thread(() =>
        {
            try
            {
                SystemSounds.Exclamation.Play();
                using var form = new Form
                {
                    Text = title,
                    FormBorderStyle = FormBorderStyle.FixedDialog,
                    StartPosition = FormStartPosition.CenterScreen,
                    ClientSize = new System.Drawing.Size(450, 206),
                    BackColor = BgDark,
                    ForeColor = FgText,
                    Font = new System.Drawing.Font("Segoe UI", 9.5f),
                    MinimizeBox = false,
                    MaximizeBox = false,
                    TopMost = true,
                    ShowInTaskbar = true
                };

                var label = new Label
                {
                    Text = body,
                    Location = new System.Drawing.Point(16, 14),
                    Size = new System.Drawing.Size(418, 86),
                    ForeColor = isRetryError ? FgError : FgMuted,
                    BackColor = BgDark,
                    AutoSize = false
                };
                var box = new TextBox
                {
                    Location = new System.Drawing.Point(16, 108),
                    Size = new System.Drawing.Size(418, 34),
                    Font = new System.Drawing.Font("Consolas", 14f, System.Drawing.FontStyle.Bold),
                    CharacterCasing = CharacterCasing.Upper,
                    TextAlign = HorizontalAlignment.Center,
                    MaxLength = 12,
                    BackColor = BgInput,
                    ForeColor = FgText,
                    BorderStyle = BorderStyle.FixedSingle
                };
                var ok = new Button
                {
                    Text = "Sign In",
                    DialogResult = DialogResult.OK,
                    Location = new System.Drawing.Point(254, 156),
                    Size = new System.Drawing.Size(90, 32),
                    FlatStyle = FlatStyle.Flat,
                    BackColor = AccentBlue,
                    ForeColor = FgText
                };
                ok.FlatAppearance.BorderSize = 0;
                var cancel = new Button
                {
                    Text = "Cancel",
                    DialogResult = DialogResult.Cancel,
                    Location = new System.Drawing.Point(352, 156),
                    Size = new System.Drawing.Size(82, 32),
                    FlatStyle = FlatStyle.Flat,
                    BackColor = BtnDark,
                    ForeColor = FgMuted
                };
                cancel.FlatAppearance.BorderSize = 0;

                form.Controls.Add(label);
                form.Controls.Add(box);
                form.Controls.Add(ok);
                form.Controls.Add(cancel);
                form.AcceptButton = ok;
                form.CancelButton = cancel;
                form.Shown += (_, __) => { box.Focus(); SystemSounds.Exclamation.Play(); };

                if (form.ShowDialog() == DialogResult.OK)
                    result = NormalizeSteamGuardCode(box.Text);
            }
            catch { }
        });
        t.SetApartmentState(ApartmentState.STA);
        t.IsBackground = true;
        t.Start();
        t.Join();
        return string.IsNullOrEmpty(result) ? null : result;
    }
}

public static class CmDirectory
{
    private static readonly object cmGate = new();
    private static List<string> cached;
    public static List<string> Fetch(bool forceRefresh = false)
    {
        lock (cmGate)
        {
            if (!forceRefresh && cached != null && cached.Count > 0)
                return new List<string>(cached);
        }
        var result = new List<string>();
        try
        {
            using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(20) };
            string txt = http.GetStringAsync("https://api.steampowered.com/ISteamDirectory/GetCMListForConnect/v1/?cellid=0&cmtype=websockets").GetAwaiter().GetResult();
            using var doc = JsonDocument.Parse(txt);
            if (doc.RootElement.TryGetProperty("response", out var resp) && resp.TryGetProperty("serverlist", out var list))
                foreach (var e in list.EnumerateArray())
                    if (e.TryGetProperty("endpoint", out var ep))
                    {
                        string s = ep.GetString();
                        if (!string.IsNullOrWhiteSpace(s))
                            result.Add(s);
                    }
        }
        catch { }
        lock (cmGate)
        {
            if (result.Count > 0)
                cached = result;
            return cached != null && cached.Count > 0 ? new List<string>(cached) : result;
        }
    }
}

public sealed class StaticServerProvider : IServerListProvider
{
    private readonly List<ServerRecord> records = new();
    public StaticServerProvider(IEnumerable<string> endpoints)
    {
        foreach (var ep in endpoints)
        {
            try { records.Add(ServerRecord.CreateWebSocketServer(ep)); } catch { }
        }
    }
    public DateTime LastServerListRefresh => DateTime.UtcNow;
    public Task<IEnumerable<ServerRecord>> FetchServerListAsync() => Task.FromResult<IEnumerable<ServerRecord>>(records);
    public Task UpdateServerListAsync(IEnumerable<ServerRecord> endpoints) => Task.CompletedTask;
}

public static class Auth
{
    public static EngineConfig Config;
    public static string SteamAppId => Config?.steamAppId ?? "1533390";

    private static readonly System.Text.RegularExpressions.Regex PunSuffixRegex =
        new(@"_2\.\d+$", System.Text.RegularExpressions.RegexOptions.Compiled);

    public static string EnsurePunVersion(string ver)
    {
        if (string.IsNullOrWhiteSpace(ver)) return ver;
        ver = ver.Trim();
        return PunSuffixRegex.IsMatch(ver) ? ver : ver + "_2.40";
    }

    public static string StripPunVersion(string ver)
    {
        if (string.IsNullOrWhiteSpace(ver)) return ver;
        return PunSuffixRegex.Replace(ver.Trim(), "");
    }

    private static readonly HttpClient http = new HttpClient { Timeout = TimeSpan.FromSeconds(30) };
    private static readonly SemaphoreSlim gameAuthGate = new(2, 2);
    private const string UnityUA = "UnityPlayer/6000.2.9f1 (UnityWebRequest/1.0, libcurl/8.10.1-DEV)";
    private const string UnityVer = "6000.2.9f1";

    public static bool IsPermanentGameAuthError(string err)
    {
        if (string.IsNullOrWhiteSpace(err)) return false;
        string[] needles = { "AccountBanned", "Banned", "AppNotOwned", "DoesNotOwn", "InvalidTitleId" };
        foreach (var n in needles)
        {
            if (err.Contains(n, StringComparison.OrdinalIgnoreCase))
                return true;
        }
        return false;
    }

    public static async Task<AuthBundle> FullAuth(BotAccount account, Action<string> log, bool allowInteractive = true)
    {
        var (steam, ok, err, _) = await SteamSession.ConnectAndLogOnAsync(
            account,
            null,
            CancellationToken.None,
            allowInteractive: allowInteractive,
            maxAttempts: 3);
        if (!ok || steam == null)
        {
            string src = string.IsNullOrEmpty(account.Source) ? "?" : account.Source;
            throw new Exception($"steam: {err} [file={src}, password={(account.HasPassword ? "yes" : "no")}, token={(account.HasToken ? "yes" : "no")}]");
        }
        log($"steam ok {account.Username}");

        try
        {
            return await CompleteGameAuth(steam, log);
        }
        catch
        {
            try { steam.Dispose(); } catch { }
            throw;
        }
    }

    public static async Task<AuthBundle> CompleteGameAuth(SteamSession steam, Action<string> log)
    {
        const int maxAttempts = 3;
        for (int attempt = 1; attempt <= maxAttempts; attempt++)
        {
            if (steam == null || !steam.IsSignedIn)
                throw new Exception("steam session disconnected");

            if (attempt == 1 && steam.SignedInUtc != DateTime.MinValue)
            {
                double elapsedMs = (DateTime.UtcNow - steam.SignedInUtc).TotalMilliseconds;
                if (elapsedMs >= 0 && elapsedMs < 450)
                    await Task.Delay(Math.Clamp((int)(450 - elapsedMs), 50, 450));
            }
            else if (attempt > 1)
            {
                await Task.Delay(attempt == 2 ? 1200 : 3000);
            }

            await gameAuthGate.WaitAsync();
            try
            {
                if (steam == null || !steam.IsSignedIn)
                    throw new Exception("steam session disconnected");

                // Mothership begin
                string nonce = await MsBegin();
                string msTicket = await steam.WebApiTicketHex(nonce);
                var (msToken, msId) = await MsComplete(nonce, msTicket);
                log($"mothership ok ({msId})");

                // PlayFab
                string steamSession = await steam.SessionTicketHex();
                var (pfSession, pfId) = await PlayFabLogin(steamSession);
                log($"playfab ok ({pfId})");

                // CachePlayFabId
                string steamAuthId = await CachePlayFabId(pfSession, pfId, msToken, msId);
                log($"cache ok ({Short(steamAuthId)})");

                return new AuthBundle
                {
                    Steam = steam,
                    PlayFabId = pfId,
                    SessionTicket = pfSession,
                    MothershipToken = msToken,
                    MothershipId = msId,
                    SteamAuthIdForPhoton = steamAuthId
                };
            }
            catch (Exception ex)
            {
                if (IsPermanentGameAuthError(ex.Message) || attempt >= maxAttempts || steam == null || !steam.IsSignedIn)
                    throw;
                log($"game auth attempt {attempt}/{maxAttempts} failed ({ex.Message}); retrying...");
            }
            finally
            {
                gameAuthGate.Release();
            }
        }

        throw new Exception("game auth failed");
    }

    static string Short(string s) => string.IsNullOrEmpty(s) ? "(null)" : (s.Length <= 12 ? s : s.Substring(0, 12));

    static Dictionary<string, string> UH() => new() { ["User-Agent"] = UnityUA, ["X-Unity-Version"] = UnityVer };

    static void AddMs(HttpRequestMessage r)
    {
        foreach (var kv in UH()) r.Headers.TryAddWithoutValidation(kv.Key, kv.Value);
        r.Headers.TryAddWithoutValidation("x-mothership-title-id", Config.mothershipBase != null ? new Uri(Config.mothershipBase).Host.Split('.')[0] : "f3e9fb19");
        r.Headers.TryAddWithoutValidation("x-mothership-env-id", Config.mothershipEnvId);
        r.Headers.TryAddWithoutValidation("x-mothership-deployment-id", Config.mothershipDeploymentId);
        r.Headers.TryAddWithoutValidation("x-mothership-session-id", Guid.NewGuid().ToString());
        r.Headers.TryAddWithoutValidation("x-mothership-accept-language", "en");
    }

    static async Task<string> MsBegin()
    {
        var r = new HttpRequestMessage(HttpMethod.Get, $"{Config.mothershipBase}/v2/player/client/auth/begin/STEAM");
        AddMs(r);
        var res = await http.SendAsync(r);
        string t = await res.Content.ReadAsStringAsync();
        if (!res.IsSuccessStatusCode) throw new Exception($"ms begin {(int)res.StatusCode}: {Trim(t)}");
        using var d = JsonDocument.Parse(t);
        return DeepFind(d.RootElement, "nonce") ?? throw new Exception("no nonce");
    }

    static async Task<(string, string)> MsComplete(string nonce, string ticketHex)
    {
        var r = new HttpRequestMessage(HttpMethod.Post, $"{Config.mothershipBase}/v2/player/client/auth/complete/STEAM");
        AddMs(r);
        r.Content = new StringContent(JsonSerializer.Serialize(new { Nonce = nonce, SteamTicket = ticketHex }), Encoding.UTF8, "application/json");
        var res = await http.SendAsync(r);
        string t = await res.Content.ReadAsStringAsync();
        if (!res.IsSuccessStatusCode) throw new Exception($"ms complete {(int)res.StatusCode}: {Trim(t)}");
        using var d = JsonDocument.Parse(t);
        string token = DeepFind(d.RootElement, "token") ?? throw new Exception("no token");
        string id = DeepFind(d.RootElement, "playerid") ?? "";
        return (token, id);
    }

    static async Task<(string, string)> PlayFabLogin(string steamTicketHex)
    {
        string url = $"https://{Config.playfabTitleId}.playfabapi.com/Client/LoginWithSteam?sdk=UnitySDK-2.87.200602";
        var r = new HttpRequestMessage(HttpMethod.Post, url);
        foreach (var kv in UH()) r.Headers.TryAddWithoutValidation(kv.Key, kv.Value);
        r.Headers.TryAddWithoutValidation("X-PlayFabSDK", "UnitySDK-2.87.200602");
        r.Headers.TryAddWithoutValidation("X-ReportErrorAsSuccess", "true");
        r.Content = new StringContent(JsonSerializer.Serialize(new { TitleId = Config.playfabTitleId, SteamTicket = steamTicketHex, CreateAccount = true }), Encoding.UTF8, "application/json");
        var res = await http.SendAsync(r);
        string t = await res.Content.ReadAsStringAsync();
        using var d = JsonDocument.Parse(t);
        int code = d.RootElement.TryGetProperty("code", out var c) ? c.GetInt32() : -1;
        if (!res.IsSuccessStatusCode || code != 200) throw new Exception($"playfab {(int)res.StatusCode}/{code}: {Trim(t)}");
        var data = d.RootElement.GetProperty("data");
        return (data.GetProperty("SessionTicket").GetString(), data.GetProperty("PlayFabId").GetString());
    }

    public static async Task<string> CachePlayFabId(string pfSession, string pfId, string msToken, string msId)
    {
        var r = new HttpRequestMessage(HttpMethod.Post, $"{Config.authApiBase}/api/CachePlayFabId");
        foreach (var kv in UH()) r.Headers.TryAddWithoutValidation(kv.Key, kv.Value);
        r.Headers.TryAddWithoutValidation("X-Authorization", pfSession);
        r.Headers.TryAddWithoutValidation("X-PlayerId", pfId);
        r.Content = new StringContent(JsonSerializer.Serialize(new
        {
            Platform = "Steam",
            SessionTicket = pfSession,
            PlayFabId = pfId,
            TitleId = Config.playfabTitleId,
            MothershipEnvId = Config.mothershipEnvId,
            MothershipDeploymentId = Config.mothershipDeploymentId,
            MothershipToken = msToken,
            MothershipId = msId
        }), Encoding.UTF8, "application/json");
        var res = await http.SendAsync(r);
        string t = await res.Content.ReadAsStringAsync();
        if (!res.IsSuccessStatusCode) throw new Exception($"cache {(int)res.StatusCode}: {Trim(t)}");
        using var d = JsonDocument.Parse(t);
        string id = d.RootElement.TryGetProperty("SteamAuthIdForPhoton", out var a) ? a.GetString()
                    : d.RootElement.TryGetProperty("steamAuthIdForPhoton", out var b) ? b.GetString() : null;
        return id ?? throw new Exception("no SteamAuthIdForPhoton");
    }

    static string DeepFind(JsonElement e, string keyLower, int depth = 0)
    {
        if (depth > 6) return null;
        if (e.ValueKind == JsonValueKind.Object)
        {
            foreach (var p in e.EnumerateObject())
                if (p.Name.ToLowerInvariant() == keyLower && (p.Value.ValueKind == JsonValueKind.String || p.Value.ValueKind == JsonValueKind.Number))
                    return p.Value.ToString();
            foreach (var p in e.EnumerateObject())
            {
                var f = DeepFind(p.Value, keyLower, depth + 1);
                if (f != null) return f;
            }
        }
        else if (e.ValueKind == JsonValueKind.Array)
        {
            foreach (var i in e.EnumerateArray())
            {
                var f = DeepFind(i, keyLower, depth + 1);
                if (f != null) return f;
            }
        }
        return null;
    }

    static string Trim(string s) => s == null ? "" : (s.Length <= 300 ? s : s.Substring(0, 300));
}

public static class AuthCache
{
    private sealed class Entry
    {
        public AuthBundle Bundle;
        public DateTime ExpiresUtc;
    }

    private static readonly Dictionary<string, Entry> cache = new(StringComparer.OrdinalIgnoreCase);
    private static readonly System.Collections.Concurrent.ConcurrentDictionary<string, SemaphoreSlim> accountLocks = new(StringComparer.OrdinalIgnoreCase);
    private static readonly object gate = new();
    internal static readonly TimeSpan Ttl = TimeSpan.FromDays(1);

    public static bool IsReady(string username)
    {
        if (string.IsNullOrWhiteSpace(username)) return false;
        lock (gate)
        {
            return cache.TryGetValue(username, out var e)
                && DateTime.UtcNow < e.ExpiresUtc
                && e.Bundle?.Steam != null
                && e.Bundle.Steam.IsSignedIn;
        }
    }

    public static bool NeedsGameAuthWarmup(string username)
    {
        if (string.IsNullOrWhiteSpace(username)) return true;
        lock (gate)
        {
            if (!cache.TryGetValue(username, out var e) || e.Bundle?.Steam == null || !e.Bundle.Steam.IsSignedIn)
                return true;
            return DateTime.UtcNow >= e.ExpiresUtc;
        }
    }

    public static Task<AuthBundle> Get(BotAccount account, Action<string> log) =>
        Get(account, null, log, allowInteractive: true);

    public static async Task<AuthBundle> Get(BotAccount account, SteamSession existingSteam, Action<string> log, bool allowInteractive = true)
    {
        lock (gate)
        {
            if (cache.TryGetValue(account.Username, out var e)
                && DateTime.UtcNow < e.ExpiresUtc
                && e.Bundle?.Steam != null
                && e.Bundle.Steam.IsSignedIn)
            {
                log("using cached login");
                return e.Bundle;
            }
        }

        var acctLock = accountLocks.GetOrAdd(account.Username, _ => new SemaphoreSlim(1, 1));
        await acctLock.WaitAsync();
        try
        {
            lock (gate)
            {
                if (cache.TryGetValue(account.Username, out var e)
                    && DateTime.UtcNow < e.ExpiresUtc
                    && e.Bundle?.Steam != null
                    && e.Bundle.Steam.IsSignedIn)
                {
                    log("using cached login");
                    return e.Bundle;
                }
            }

            AuthBundle bundle;
            if (existingSteam != null && existingSteam.IsSignedIn)
            {
                log($"reusing live steam session ({existingSteam.SteamId})");
                bundle = await Auth.CompleteGameAuth(existingSteam, log);
            }
            else
            {
                bundle = await Auth.FullAuth(account, log, allowInteractive);
            }

            lock (gate)
                cache[account.Username] = new Entry { Bundle = bundle, ExpiresUtc = DateTime.UtcNow + Ttl };
            return bundle;
        }
        finally
        {
            acctLock.Release();
        }
    }

    public static void Invalidate(string username)
    {
        if (string.IsNullOrEmpty(username)) return;
        lock (gate)
        {
            if (cache.TryGetValue(username, out var e))
            {
                try { e.Bundle.Steam?.Dispose(); } catch { }
                cache.Remove(username);
            }
        }
    }

    /// <summary>
    /// Drops only the cached PlayFab/Mothership auth bundle and mints fresh tokens reusing
    /// a still-connected SteamSession (avoiding Steam logon rate limits during Photon auth retries).
    /// </summary>
    public static Task<AuthBundle> RefreshGameAuth(BotAccount account, SteamSession existingSteam, Action<string> log)
    {
        if (account != null && !string.IsNullOrEmpty(account.Username))
        {
            lock (gate)
            {
                if (cache.TryGetValue(account.Username, out var e))
                {
                    if (existingSteam == null && e.Bundle?.Steam != null && e.Bundle.Steam.IsSignedIn)
                        existingSteam = e.Bundle.Steam;
                    cache.Remove(account.Username);
                }
            }
        }
        return Get(account, existingSteam, log, allowInteractive: false);
    }

    /// <summary>
    /// Marks all cached PlayFab/Mothership bundles expired WITHOUT disconnecting live Steam sessions,
    /// so the next sign-in pass cleanly re-mints tokens for an updated MothershipDeploymentId/endpoint.
    /// </summary>
    public static void ClearGameAuthOnly()
    {
        lock (gate)
        {
            foreach (var e in cache.Values)
            {
                e.ExpiresUtc = DateTime.MinValue;
            }
        }
    }

    public static void DisposeAll()
    {
        lock (gate)
        {
            foreach (var e in cache.Values)
            {
                try { e.Bundle.Steam?.Dispose(); } catch { }
            }
            cache.Clear();
        }
    }
}

