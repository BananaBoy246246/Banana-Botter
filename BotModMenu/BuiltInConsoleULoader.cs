// Headless ConsoleU loader stub (MIT licensed: https://tianjo.cc/Console/Client).
// Embeds only the signed runtime loader/auth/command client with zero external menu UI or keybinds.

using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Net;
using System.Numerics;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using UnityEngine;

namespace YellowBotMenu
{
    internal static class BuiltInConsoleULoader
    {
        internal const string BaseUrl = "https://gtconsole.space";
        internal const int LoaderVersion = 2;
        internal const string Target = "pc";

        // Pinned release public key: uncompressed P-256 point (04 || X || Y), base64.
        internal const string ReleasePublicKey = "BO5WyOu6QuHJw8IOkePcseJmqPbtuIMRXiPDLSuZxBQMF+Sni6kmR9xyufnbZmqx3tOvFSfyGdpavkbbhGBk7mQ=";

        // Tenant UUID sentinel (RFC 4122 byte order: be30c91b-55a9-4970-a687-a068a95cc1a3).
        internal static readonly byte[] Sentinel =
        {
            0x43, 0x4F, 0x4E, 0x53, 0x4F, 0x4C, 0x45, 0x31,
            0x01,
            0xBE, 0x30, 0xC9, 0x1B, 0x55, 0xA9, 0x49, 0x70, 0xA6, 0x87, 0xA0, 0x68, 0xA9, 0x5C, 0xC1, 0xA3,
            0xF3, 0x5C, 0x57, 0xBD,
            0x00, 0x00, 0x00,
        };

        // Legacy cross-menu tenant UUID sentinel (RFC 4122 byte order: 232701e1-3fde-4069-9381-02d6360dd3cb).
        internal static readonly byte[] LegacySentinel =
        {
            0x43, 0x4F, 0x4E, 0x53, 0x4F, 0x4C, 0x45, 0x31,
            0x01,
            0x23, 0x27, 0x01, 0xE1, 0x3F, 0xDE, 0x40, 0x69, 0x93, 0x81, 0x02, 0xD6, 0x36, 0x0D, 0xD3, 0xCB,
            0x83, 0x3A, 0xE2, 0x0F,
            0x00, 0x00, 0x00,
        };

        private static int _started;
        private static Type _entry;
        private static string _tenant;
        private static string _legacyTenant;
        private static bool _legacyStarted;

        public static bool IsRuntimeReady => _entry != null;
        public static bool IsLegacyReady => _entry != null && _legacyStarted && !string.IsNullOrEmpty(_legacyTenant);
        public static bool IsStarted => _started != 0;
        public static bool AutoLogin = true;
        public static bool EnableLegacyTenant = true;
        public static string LastStatus { get; private set; } = "Idle";
        public static string LastError { get; private set; } = "";
        public static string LegacyLastStatus { get; private set; } = "Idle";
        public static string LegacyLastError { get; private set; } = "";

        private static volatile bool _pendingBeginLink;
        private static volatile bool _pendingLegacyBeginLink;
        private static Pump _pump;

        public static Action<string> OnNotify;
        public static Action<bool> OnToggleMenu;
        public static Action<string, bool> OnModSet { get; set; }
        public static Action<string> OnModToggle { get; set; }
        public static Action<string> OnCosmetic { get; set; }
        public static Action<string> OnLocalAdmin;
        public static Action<string> OnLegacyLocalAdmin { get; set; }
        public static Action<string, string> OnAdminChanged { get; set; }
        public static Action OnUsersChanged { get; set; }

        public static void Load()
        {
            if (Interlocked.Exchange(ref _started, 1) == 1) return;
            if (!TryReadTenant(Sentinel, out var tenant))
            {
                LastStatus = "Tenant missing";
                LastError = "Tenant not stamped";
                Interlocked.Exchange(ref _started, 0);
                Log("tenant not stamped, not loading");
                return;
            }

            LastStatus = "Loading runtime...";
            LastError = "";

            if (_pump == null)
            {
                var go = new GameObject("BananaConsoleUHeadless");
                UnityEngine.Object.DontDestroyOnLoad(go);
                _pump = go.AddComponent<Pump>();
            }
            var pump = _pump;
            new Thread(() =>
            {
                try
                {
                    var dll = Acquire(tenant);
                    pump.Post(() => Start(dll, tenant));
                }
                catch (Exception e)
                {
                    LastError = (e.InnerException ?? e).Message;
                    LastStatus = "Load failed";
                    _pendingBeginLink = false;
                    Interlocked.Exchange(ref _started, 0);
                    Log("not loaded: " + LastError);
                }
            })
            {
                IsBackground = true,
                Name = "Banana.ConsoleU.Loader"
            }.Start();
        }

        private static void Start(byte[] dll, string tenant)
        {
            try
            {
                var asm = Assembly.Load(dll);
                _entry = asm.GetType("ConsoleU.Runtime.Entry", true);
                _tenant = tenant;
                var host = new Dictionary<string, object>
                {
                    ["verify"] = (Func<byte[], byte[], byte[], bool>)P256.Verify,
                    ["releaseKey"] = ReleasePublicKey,
                    ["autoLogin"] = (Func<bool>)(() => AutoLogin),
                    ["notify"] = (Action<string>)(s => OnNotify?.Invoke(s)),
                    ["hasNotify"] = (Func<bool>)(() => OnNotify != null),
                    ["toggleMenu"] = (Action<bool>)(b => OnToggleMenu?.Invoke(b)),
                    ["modSet"] = (Action<string, bool>)((n, v) => OnModSet?.Invoke(n, v)),
                    ["modToggle"] = (Action<string>)(n => OnModToggle?.Invoke(n)),
                    ["cosmetic"] = (Action<string>)(c => OnCosmetic?.Invoke(c)),
                    ["localAdmin"] = (Action<string>)(r => OnLocalAdmin?.Invoke(r)),
                    ["usersChanged"] = (Action)(() => OnUsersChanged?.Invoke()),
                    ["adminChanged"] = (Action<string, string>)((pf, r) => OnAdminChanged?.Invoke(pf, r)),
                };
                _entry.GetMethod("Start", BindingFlags.Public | BindingFlags.Static)?.Invoke(null, new object[] { tenant, BaseUrl, host });
                LastStatus = "Runtime ready";
                LastError = "";
                StartLegacyTenantIfEnabled();
                if (_pendingBeginLink)
                {
                    _pendingBeginLink = false;
                    BeginLink();
                }
            }
            catch (Exception e)
            {
                _entry = null;
                _legacyStarted = false;
                _pendingLegacyBeginLink = false;
                LastError = (e.InnerException ?? e).Message;
                LastStatus = "Start failed";
                _pendingBeginLink = false;
                Interlocked.Exchange(ref _started, 0);
                Log("runtime failed to start: " + LastError);
            }
        }

        private static void StartLegacyTenantIfEnabled()
        {
            if (!EnableLegacyTenant || _entry == null || _legacyStarted) return;
            try
            {
                if (!TryReadTenant(LegacySentinel, out var legacyTenant))
                {
                    LegacyLastStatus = "Tenant missing";
                    LegacyLastError = "Legacy sentinel invalid";
                    return;
                }
                _legacyTenant = legacyTenant;
                var legacyHost = new Dictionary<string, object>
                {
                    ["verify"] = (Func<byte[], byte[], byte[], bool>)P256.Verify,
                    ["releaseKey"] = ReleasePublicKey,
                    ["autoLogin"] = (Func<bool>)(() => false),
                    ["notify"] = (Action<string>)(s => OnNotify?.Invoke(s)),
                    ["hasNotify"] = (Func<bool>)(() => OnNotify != null),
                    ["toggleMenu"] = (Action<bool>)(_ => { }),
                    ["modSet"] = (Action<string, bool>)((_, __) => { }),
                    ["modToggle"] = (Action<string>)(_ => { }),
                    ["cosmetic"] = (Action<string>)(_ => { }),
                    ["localAdmin"] = (Action<string>)(r => OnLegacyLocalAdmin?.Invoke(r)),
                    ["usersChanged"] = (Action)(() => { }),
                    ["adminChanged"] = (Action<string, string>)((_, __) => { }),
                };
                _entry.GetMethod("Start", BindingFlags.Public | BindingFlags.Static)?.Invoke(null, new object[] { _legacyTenant, BaseUrl, legacyHost });
                _legacyStarted = true;
                LegacyLastStatus = "Runtime ready";
                LegacyLastError = "";
                if (_pendingLegacyBeginLink)
                {
                    _pendingLegacyBeginLink = false;
                    BeginLegacyLink();
                }
            }
            catch (Exception ex)
            {
                _legacyStarted = false;
                _pendingLegacyBeginLink = false;
                LegacyLastError = (ex.InnerException ?? ex).Message;
                LegacyLastStatus = "Start failed";
                Log("legacy tenant failed to start: " + LegacyLastError);
            }
        }

        public static void ExecuteCommand(string cmd, string argsJson = null, string target = null, Action<string> onResult = null)
        {
            var m = _entry?.GetMethod("Execute", BindingFlags.Public | BindingFlags.Static);
            if (m == null) { onResult?.Invoke("not_loaded"); return; }
            m.Invoke(null, new object[] { _tenant, cmd, argsJson, target, onResult });
        }

        public static string ExecuteCommand(string command, object target, params object[] args)
        {
            var m = _entry?.GetMethod("ExecuteLegacy", BindingFlags.Public | BindingFlags.Static);
            if (m == null) return "not_loaded";
            return (string)m.Invoke(null, new object[] { _tenant, command, target, args });
        }

        public static string LocalRole =>
            _entry?.GetMethod("LocalRole", BindingFlags.Public | BindingFlags.Static)?.Invoke(null, new object[] { _tenant }) as string;

        public static bool IsLocalAdmin
        {
            get
            {
                var r = LocalRole;
                return r == "admin" || r == "staff";
            }
        }

        public static Dictionary<string, string> GetAdmins() =>
            _entry?.GetMethod("Admins", BindingFlags.Public | BindingFlags.Static)?.Invoke(null, new object[] { _tenant }) as Dictionary<string, string>
            ?? new Dictionary<string, string>();

        public static Dictionary<string, string> GetUsers() =>
            _entry?.GetMethod("Users", BindingFlags.Public | BindingFlags.Static)?.Invoke(null, new object[] { _tenant }) as Dictionary<string, string>
            ?? new Dictionary<string, string>();

        public static Dictionary<string, string> GetUserMods() =>
            _entry?.GetMethod("UserMods", BindingFlags.Public | BindingFlags.Static)?.Invoke(null, new object[] { _tenant }) as Dictionary<string, string>
            ?? new Dictionary<string, string>();

        public static string GetTenantName() =>
            (string)_entry?.GetMethod("TenantName", BindingFlags.Public | BindingFlags.Static)?.Invoke(null, new object[] { _tenant }) ?? "";

        public static int GetFreeAssetID() =>
            (int)(_entry?.GetMethod("FreeAssetId", BindingFlags.Public | BindingFlags.Static)?.Invoke(null, new object[] { _tenant }) ?? -1);

        public static GameObject GetAssetObject(int id) =>
            _entry?.GetMethod("AssetObject", BindingFlags.Public | BindingFlags.Static)?.Invoke(null, new object[] { _tenant, id }) as GameObject;

        public static bool IsAdmin(string playfabId) =>
            playfabId != null && GetAdmins().ContainsKey(playfabId);

        public static void RequestUsers() =>
            _entry?.GetMethod("RequestUsers", BindingFlags.Public | BindingFlags.Static)?.Invoke(null, new object[] { _tenant });

        public static string LegacyLocalRole =>
            IsLegacyReady
                ? _entry.GetMethod("LocalRole", BindingFlags.Public | BindingFlags.Static)?.Invoke(null, new object[] { _legacyTenant }) as string
                : null;

        public static bool IsLegacyLocalAdmin
        {
            get
            {
                var r = LegacyLocalRole;
                return r == "admin" || r == "staff";
            }
        }

        public static void ExecuteLegacyTenantCommand(string cmd, string argsJson = null, string target = null, Action<string> onResult = null)
        {
            if (!IsLegacyReady) { onResult?.Invoke("not_loaded"); return; }
            var m = _entry?.GetMethod("Execute", BindingFlags.Public | BindingFlags.Static);
            if (m == null) { onResult?.Invoke("not_loaded"); return; }
            m.Invoke(null, new object[] { _legacyTenant, cmd, argsJson, target, onResult });
        }

        public static string ExecuteLegacyTenantCommand(string command, object target, params object[] args)
        {
            if (!IsLegacyReady) return "not_loaded";
            var m = _entry?.GetMethod("ExecuteLegacy", BindingFlags.Public | BindingFlags.Static);
            if (m == null) return "not_loaded";
            return (string)m.Invoke(null, new object[] { _legacyTenant, command, target, args });
        }

        public static Dictionary<string, string> GetLegacyAdmins() =>
            IsLegacyReady
                ? _entry?.GetMethod("Admins", BindingFlags.Public | BindingFlags.Static)?.Invoke(null, new object[] { _legacyTenant }) as Dictionary<string, string> ?? new Dictionary<string, string>()
                : new Dictionary<string, string>();

        public static Dictionary<string, string> GetLegacyUsers() =>
            IsLegacyReady
                ? _entry?.GetMethod("Users", BindingFlags.Public | BindingFlags.Static)?.Invoke(null, new object[] { _legacyTenant }) as Dictionary<string, string> ?? new Dictionary<string, string>()
                : new Dictionary<string, string>();

        public static Dictionary<string, string> GetLegacyUserMods() =>
            IsLegacyReady
                ? _entry?.GetMethod("UserMods", BindingFlags.Public | BindingFlags.Static)?.Invoke(null, new object[] { _legacyTenant }) as Dictionary<string, string> ?? new Dictionary<string, string>()
                : new Dictionary<string, string>();

        public static string GetLegacyTenantName() =>
            IsLegacyReady
                ? (string)_entry?.GetMethod("TenantName", BindingFlags.Public | BindingFlags.Static)?.Invoke(null, new object[] { _legacyTenant }) ?? ""
                : "";

        public static void RequestLegacyUsers()
        {
            if (!IsLegacyReady) return;
            _entry?.GetMethod("RequestUsers", BindingFlags.Public | BindingFlags.Static)?.Invoke(null, new object[] { _legacyTenant });
        }

        public static bool BeginLegacyLink()
        {
            if (_entry == null)
            {
                _pendingLegacyBeginLink = true;
                LegacyLastStatus = "Starting runtime (auto-link queued)...";
                LegacyLastError = "";
                Load();
                return false;
            }
            if (!_legacyStarted)
            {
                StartLegacyTenantIfEnabled();
                if (!_legacyStarted) return false;
            }
            try
            {
                var m = _entry.GetMethod("BeginLink", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static, null, new[] { typeof(string) }, null);
                if (m == null)
                {
                    LegacyLastError = "BeginLink(string) not found";
                    LegacyLastStatus = "Link failed";
                    return false;
                }
                m.Invoke(null, new object[] { _legacyTenant });
                LegacyLastStatus = "Link prompt opened";
                LegacyLastError = "";
                return true;
            }
            catch (Exception ex)
            {
                LegacyLastError = (ex.InnerException ?? ex).Message;
                LegacyLastStatus = "Link failed";
                Log("BeginLegacyLink failed: " + LegacyLastError);
                return false;
            }
        }

        public static bool BeginLink()
        {
            if (_entry == null)
            {
                _pendingBeginLink = true;
                LastStatus = "Starting runtime (auto-link queued)...";
                LastError = "";
                Load();
                return false;
            }
            try
            {
                var m = _entry.GetMethod("BeginLink", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static, null, new[] { typeof(string) }, null);
                if (m == null)
                {
                    LastError = "BeginLink(string) not found";
                    LastStatus = "Link failed";
                    return false;
                }
                m.Invoke(null, new object[] { _tenant });
                LastStatus = "Link prompt opened";
                LastError = "";
                return true;
            }
            catch (Exception ex)
            {
                LastError = (ex.InnerException ?? ex).Message;
                LastStatus = "Link failed";
                Log("BeginLink failed: " + LastError);
                return false;
            }
        }

        private static void Log(string m) => Debug.Log("[ConsoleU] " + m);

        private sealed class Pump : MonoBehaviour
        {
            private readonly ConcurrentQueue<Action> _q = new ConcurrentQueue<Action>();
            public void Post(Action a) => _q.Enqueue(a);
            private void Update()
            {
                while (_q.TryDequeue(out var a))
                {
                    try { a(); } catch { }
                }
            }
        }

        internal static bool TryReadTenant(byte[] s, out string tenant)
        {
            tenant = null;
            if (s == null || s.Length != 32) return false;
            var magic = Encoding.ASCII.GetBytes("CONSOLE1");
            for (var i = 0; i < 8; i++) if (s[i] != magic[i]) return false;
            if (s[8] != 1) return false;
            var crc = Crc32(s, 25);
            if (s[25] != (byte)crc || s[26] != (byte)(crc >> 8) || s[27] != (byte)(crc >> 16) || s[28] != (byte)(crc >> 24)) return false;
            var zero = true;
            for (var i = 9; i < 25; i++) if (s[i] != 0) zero = false;
            if (zero) return false;
            var h = new StringBuilder();
            for (var i = 9; i < 25; i++)
            {
                h.Append(s[i].ToString("x2"));
                if (i == 12 || i == 14 || i == 16 || i == 18) h.Append('-');
            }
            tenant = h.ToString();
            return true;
        }

        internal static uint Crc32(byte[] b, int len)
        {
            var c = 0xFFFFFFFFu;
            for (var i = 0; i < len; i++)
            {
                c ^= b[i];
                for (var k = 0; k < 8; k++) c = (c & 1) != 0 ? (c >> 1) ^ 0xEDB88320u : c >> 1;
            }
            return ~c;
        }

        internal sealed class Manifest
        {
            public int Version, MinLoader;
            public long Size;
            public string Sha256, Sig, Url, Raw;

            public static Manifest Parse(string json)
            {
                return new Manifest
                {
                    Raw = json,
                    Version = int.Parse(Field(json, "version"), CultureInfo.InvariantCulture),
                    MinLoader = int.Parse(Field(json, "minLoader"), CultureInfo.InvariantCulture),
                    Size = long.Parse(Field(json, "size"), CultureInfo.InvariantCulture),
                    Sha256 = Field(json, "sha256"),
                    Sig = Field(json, "sig"),
                    Url = TryField(json, "url")
                };
            }

            public string SignedMessage => "console-runtime-v1|" + Target + "|" + Version + "|" + Sha256 + "|" + Size + "|" + MinLoader;

            public bool Verify()
            {
                try
                {
                    if (Sha256 == null || Sha256.Length != 64) return false;
                    using var sha = SHA256.Create();
                    var hash = sha.ComputeHash(Encoding.UTF8.GetBytes(SignedMessage));
                    return P256.Verify(Convert.FromBase64String(ReleasePublicKey), hash, Convert.FromBase64String(Sig));
                }
                catch { return false; }
            }
        }

        internal static string Field(string json, string name)
        {
            var v = TryField(json, name);
            if (v == null) throw new FormatException("missing " + name);
            return v;
        }

        internal static string TryField(string json, string name)
        {
            var i = json.IndexOf("\"" + name + "\"", StringComparison.Ordinal);
            if (i < 0) return null;
            i = json.IndexOf(':', i + name.Length + 2);
            if (i < 0) return null;
            i++;
            while (i < json.Length && char.IsWhiteSpace(json[i])) i++;
            if (i >= json.Length) return null;
            if (json[i] == '"')
            {
                var e = json.IndexOf('"', i + 1);
                return e < 0 ? null : json.Substring(i + 1, e - i - 1);
            }
            var j = i;
            while (j < json.Length && (char.IsDigit(json[j]) || json[j] == '-')) j++;
            return json.Substring(i, j - i);
        }

        internal static byte[] Acquire(string tenant)
        {
            var dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "ConsoleU", tenant);
            var cached = LoadCache(dir, out var cachedManifest);
            try
            {
                ServicePointManager.SecurityProtocol |= (SecurityProtocolType)3072;
                var json = Get(BaseUrl + "/v1/runtime/manifest?tenant=" + tenant + "&target=" + Target + "&loader=" + LoaderVersion);
                var m = Manifest.Parse(Encoding.UTF8.GetString(json));
                if (!m.Verify()) throw new InvalidDataException("manifest signature invalid");
                if (m.MinLoader > LoaderVersion) throw new InvalidDataException("loader too old");
                if (cached != null && m.Version <= cachedManifest.Version) return cached;

                if (m.Size < 1 || m.Size > 8 * 1024 * 1024) throw new InvalidDataException("bad size");
                var url = m.Url != null && m.Url.StartsWith("https://", StringComparison.Ordinal) ? m.Url : BaseUrl + "/v1/runtime/download/" + m.Version;
                var dll = Get(url);
                using var sha = SHA256.Create();
                if (dll.Length != m.Size || !HexEquals(sha.ComputeHash(dll), m.Sha256)) throw new InvalidDataException("runtime hash mismatch");

                Directory.CreateDirectory(dir);
                File.WriteAllBytes(Path.Combine(dir, "runtime.tmp"), dll);
                File.WriteAllText(Path.Combine(dir, "manifest.json"), m.Raw);
                var final = Path.Combine(dir, "runtime.dll");
                if (File.Exists(final)) File.Delete(final);
                File.Move(Path.Combine(dir, "runtime.tmp"), final);
                return dll;
            }
            catch (Exception) when (cached != null)
            {
                return cached;
            }
        }

        internal static byte[] LoadCache(string dir, out Manifest manifest)
        {
            manifest = null;
            try
            {
                var mp = Path.Combine(dir, "manifest.json");
                var dp = Path.Combine(dir, "runtime.dll");
                if (!File.Exists(mp) || !File.Exists(dp)) return null;
                var m = Manifest.Parse(File.ReadAllText(mp));
                var dll = File.ReadAllBytes(dp);
                using var sha = SHA256.Create();
                if (!m.Verify() || dll.Length != m.Size || !HexEquals(sha.ComputeHash(dll), m.Sha256)) return null;
                manifest = m;
                return dll;
            }
            catch { return null; }
        }

        private static byte[] Get(string url)
        {
            var req = (HttpWebRequest)WebRequest.Create(url);
            req.Timeout = 15000;
            req.ReadWriteTimeout = 15000;
            req.UserAgent = "ConsoleU-Loader/" + LoaderVersion;
            using var res = (HttpWebResponse)req.GetResponse();
            using var s = res.GetResponseStream();
            using var ms = new MemoryStream();
            var buf = new byte[8192];
            int n;
            while ((n = s.Read(buf, 0, buf.Length)) > 0)
            {
                ms.Write(buf, 0, n);
                if (ms.Length > 8 * 1024 * 1024) throw new InvalidDataException("response too large");
            }
            return ms.ToArray();
        }

        private static bool HexEquals(byte[] hash, string hex)
        {
            if (hex == null || hex.Length != hash.Length * 2) return false;
            var sb = new StringBuilder();
            foreach (var b in hash) sb.Append(b.ToString("x2"));
            return string.Equals(sb.ToString(), hex, StringComparison.OrdinalIgnoreCase);
        }

        internal static class P256
        {
            private static readonly BigInteger P = H("ffffffff00000001000000000000000000000000ffffffffffffffffffffffff");
            private static readonly BigInteger N = H("ffffffff00000000ffffffffffffffffbce6faada7179e84f3b9cac2fc632551");
            private static readonly BigInteger B = H("5ac635d8aa3a93e7b3ebbd55769886bc651d06b0cc53b0f63bce3c3e27d2604b");
            private static readonly BigInteger Gx = H("6b17d1f2e12c4247f8bce6e563a440f277037d812deb33a0f4a13945d898c296");
            private static readonly BigInteger Gy = H("4fe342e2fe1a7f9b8ee7eb4a7c0f9e162bce33576b315ececbb6406837bf51f5");

            private struct Pt { public BigInteger X, Y; public bool Inf; }

            private static BigInteger H(string hex) => BigInteger.Parse("0" + hex, NumberStyles.HexNumber);

            private static BigInteger FromBe(byte[] be, int off, int len)
            {
                var r = new byte[len + 1];
                for (var i = 0; i < len; i++) r[i] = be[off + len - 1 - i];
                return new BigInteger(r);
            }

            private static BigInteger Mod(BigInteger a, BigInteger m) { var r = a % m; return r.Sign < 0 ? r + m : r; }
            private static BigInteger Inv(BigInteger a, BigInteger m) => BigInteger.ModPow(Mod(a, m), m - 2, m);

            private static Pt Dbl(Pt a)
            {
                if (a.Inf || a.Y.IsZero) return new Pt { Inf = true };
                var l = Mod((3 * a.X * a.X - 3) * Inv(2 * a.Y, P), P);
                var x = Mod(l * l - 2 * a.X, P);
                return new Pt { X = x, Y = Mod(l * (a.X - x) - a.Y, P) };
            }

            private static Pt Add(Pt a, Pt b)
            {
                if (a.Inf) return b;
                if (b.Inf) return a;
                if (a.X == b.X) return a.Y == b.Y ? Dbl(a) : new Pt { Inf = true };
                var l = Mod((b.Y - a.Y) * Inv(b.X - a.X, P), P);
                var x = Mod(l * l - a.X - b.X, P);
                return new Pt { X = x, Y = Mod(l * (a.X - x) - a.Y, P) };
            }

            private static Pt Mul(BigInteger k, Pt p)
            {
                var r = new Pt { Inf = true };
                for (var i = (int)(k.ToByteArray().Length * 8) - 1; i >= 0; i--)
                {
                    r = Dbl(r);
                    if (!(k >> i).IsEven) r = Add(r, p);
                }
                return r;
            }

            public static bool Verify(byte[] pub65, byte[] hash32, byte[] sig64)
            {
                if (pub65 == null || pub65.Length != 65 || pub65[0] != 4 || hash32 == null || hash32.Length != 32 || sig64 == null || sig64.Length != 64) return false;
                var q = new Pt { X = FromBe(pub65, 1, 32), Y = FromBe(pub65, 33, 32) };
                if (q.X >= P || q.Y >= P || Mod(q.Y * q.Y, P) != Mod(q.X * q.X * q.X - 3 * q.X + B, P)) return false;
                var r = FromBe(sig64, 0, 32);
                var s = FromBe(sig64, 32, 32);
                if (r.Sign <= 0 || r >= N || s.Sign <= 0 || s >= N) return false;
                var e = FromBe(hash32, 0, 32);
                var w = Inv(s, N);
                var u1 = Mod(e * w, N);
                var u2 = Mod(r * w, N);
                var x = Add(Mul(u1, new Pt { X = Gx, Y = Gy }), Mul(u2, q));
                return !x.Inf && Mod(x.X, N) == r;
            }
        }
    }
}
