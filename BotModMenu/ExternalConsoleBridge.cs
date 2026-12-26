using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Reflection;
using System.Threading;
using Newtonsoft.Json;
using Photon.Pun;
using Photon.Realtime;
using UnityEngine;

namespace YellowBotMenu
{
    internal static class ExternalConsoleBridge
    {
        private const BindingFlags StaticFlags = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static;

        private enum ConsoleUTargetMode
        {
            BuiltInPrimary,
            BuiltInLegacy,
            ExternalClient
        }

        public static bool DualLegacyCompatEnabled = true;

        private sealed class ExternalConsoleUClient
        {
            public string Label;
            public Type LoaderType;
            public FieldInfo EntryField;
            public PropertyInfo IsLocalAdminProp;
            public PropertyInfo LocalRoleProp;
            public MethodInfo GetUsersMethod;
            public MethodInfo GetUserModsMethod;
            public MethodInfo GetTenantNameMethod;
            public MethodInfo GetAdminsMethod;
            public MethodInfo RequestUsersMethod;
            public MethodInfo BeginLinkMethod;
            public MethodInfo ExecLegacyMethod;
            public MethodInfo ExecJsonMethod;

            public bool IsReady()
            {
                try
                {
                    return LoaderType != null && EntryField != null && EntryField.GetValue(null) != null;
                }
                catch { return false; }
            }

            public bool IsAdmin()
            {
                if (!IsReady()) return false;
                try
                {
                    if (IsLocalAdminProp != null && IsLocalAdminProp.GetValue(null, null) is bool cuAdmin && cuAdmin)
                        return true;
                }
                catch { }
                return false;
            }

            public string GetRole()
            {
                if (!IsReady()) return "";
                try
                {
                    if (LocalRoleProp != null && LocalRoleProp.GetValue(null, null) is string role)
                        return role.Trim();
                }
                catch { }
                return "";
            }
        }

        private sealed class Ev68ConsolePlugin
        {
            public string Label;
            public Type ConsoleType;
            public byte EventByte;
            public MethodInfo ExecReceiver;
            public MethodInfo ExecActor;
            public MethodInfo ExecActors;
            public MethodInfo ExecRaiseOpts;
            public Func<bool> IsLocalAdminCheck;

            public bool IsLocalAdmin()
            {
                if (IsLocalAdminCheck == null) return false;
                try { return IsLocalAdminCheck(); } catch { return false; }
            }

            public bool HasAnyExecMethod =>
                ExecReceiver != null || ExecActor != null || ExecActors != null || ExecRaiseOpts != null;
        }

        private static bool sInit;
        private static bool sForwarding;
        private static float sNextUserSyncAt = -10f;

        private static readonly List<ExternalConsoleUClient> sExternalConsoleUClients = new List<ExternalConsoleUClient>();
        private static readonly HashSet<Type> sRegisteredCuTypes = new HashSet<Type>();

        private static readonly List<Ev68ConsolePlugin> sEv68Plugins = new List<Ev68ConsolePlugin>();
        private static readonly HashSet<Type> sRegisteredEv68Types = new HashSet<Type>();

        private static Type sIiConsoleType;
        private static PropertyInfo sIiIsAdminProp;
        private static MethodInfo sIiExecReceiverMethod;
        private static MethodInfo sIiExecActorMethod;
        private static MethodInfo sIiExecActorsMethod;

        private static Ev68ConsolePlugin sHamburburPlugin;
        private static Ev68ConsolePlugin sDtasloiPlugin;
        private static Ev68ConsolePlugin sStdPlugin;

        private static int sExtProbeStarted;
        private static string sExtProbeUid = "";
        private static volatile string sHambZlothYAdminState = "Checking";
        private static volatile string sDtasloiAdminState = "Checking";
        private static volatile string sPixelythAdminState = "Checking";
        private static volatile string sSeralythAdminState = "Checking";
        private static volatile string sHzmgtxAdminState = "Checking";

        public static string LastConsoleUResult { get; private set; } = "";

        private static readonly string[] SkippedAssemblyPrefixes =
        {
            "System", "mscorlib", "netstandard", "Mono.", "Microsoft.",
            "UnityEngine", "Unity.", "Photon", "ExitGames",
            "0Harmony", "Harmony", "BepInEx", "Newtonsoft", "PlayFab",
            "Fusion", "Oculus", "Meta.", "Valve", "Steamworks",
            "Cinemachine", "TMPro", "DOTween", "Facepunch", "Sirenix",
            "NAudio", "Concentus", "WebSocketSharp", "Assembly-CSharp"
        };

        private static readonly HashSet<string> SafeForwardCommands = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "isusing", "kick", "silkick", "kickall", "join", "togglemenu", "cosmetic",
            "tp", "tpnv", "tpsmooth", "smoothtp", "vel", "scale", "shake", "vibrate",
            "notify", "laser", "lr", "strike",
            "mute", "unmute", "muteall", "unmuteall", "nocone",
            "asset-spawn", "asset-destroy", "asset-destroycolliders",
            "asset-setposition", "asset-setlocalposition",
            "asset-setrotation", "asset-setlocalrotation",
            "asset-setscale", "asset-setanchor",
            "asset-playanimation", "asset-playsound", "asset-stopsound",
            "asset-setsound", "asset-setvideo", "asset-setvolume",
            "asset-setcolor", "asset-settexture", "sb"
        };

        private static readonly HashSet<string> IiConsoleMappedCommands = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "isusing", "kick", "silkick", "kickall", "join", "togglemenu",
            "tp", "tpnv", "vel", "scale", "vibrate",
            "notify", "laser", "lr", "strike",
            "mute", "unmute", "muteall", "unmuteall", "nocone"
        };

        private static bool IsSkippableAssembly(Assembly asm)
        {
            if (asm == null || asm.IsDynamic) return true;
            if (asm == typeof(ExternalConsoleBridge).Assembly) return true;
            string name = "";
            try { name = asm.GetName().Name ?? ""; } catch { return true; }
            if (string.IsNullOrEmpty(name)) return true;
            for (int i = 0; i < SkippedAssemblyPrefixes.Length; i++)
            {
                if (name.StartsWith(SkippedAssemblyPrefixes[i], StringComparison.OrdinalIgnoreCase))
                    return true;
            }
            return false;
        }

        private static Type SafeFindType(string fullName)
        {
            if (string.IsNullOrEmpty(fullName)) return null;
            try
            {
                var asms = AppDomain.CurrentDomain.GetAssemblies();
                for (int i = 0; i < asms.Length; i++)
                {
                    var asm = asms[i];
                    if (asm == null) continue;
                    try
                    {
                        Type t = asm.GetType(fullName, false);
                        if (t != null) return t;
                    }
                    catch (ReflectionTypeLoadException) { }
                    catch { }
                }
            }
            catch { }
            return null;
        }

        private static ExternalConsoleUClient BuildConsoleUClient(Type loaderType, string label)
        {
            return new ExternalConsoleUClient
            {
                Label = label,
                LoaderType = loaderType,
                EntryField = loaderType.GetField("_entry", StaticFlags),
                IsLocalAdminProp = loaderType.GetProperty("IsLocalAdmin", StaticFlags),
                LocalRoleProp = loaderType.GetProperty("LocalRole", StaticFlags),
                GetUsersMethod = loaderType.GetMethod("GetUsers", StaticFlags, null, Type.EmptyTypes, null),
                GetUserModsMethod = loaderType.GetMethod("GetUserMods", StaticFlags, null, Type.EmptyTypes, null),
                GetTenantNameMethod = loaderType.GetMethod("GetTenantName", StaticFlags, null, Type.EmptyTypes, null),
                GetAdminsMethod = loaderType.GetMethod("GetAdmins", StaticFlags, null, Type.EmptyTypes, null),
                RequestUsersMethod = loaderType.GetMethod("RequestUsers", StaticFlags, null, Type.EmptyTypes, null),
                BeginLinkMethod = loaderType.GetMethod("BeginLink", StaticFlags, null, Type.EmptyTypes, null),
                ExecLegacyMethod = loaderType.GetMethod(
                    "ExecuteCommand",
                    StaticFlags,
                    null,
                    new[] { typeof(string), typeof(object), typeof(object[]) },
                    null),
                ExecJsonMethod = loaderType.GetMethod(
                    "ExecuteCommand",
                    StaticFlags,
                    null,
                    new[] { typeof(string), typeof(string), typeof(string), typeof(Action<string>) },
                    null)
            };
        }

        private static void RegisterConsoleUClient(Type loaderType, string label)
        {
            if (loaderType == null || !sRegisteredCuTypes.Add(loaderType)) return;
            sExternalConsoleUClients.Add(BuildConsoleUClient(loaderType, string.IsNullOrWhiteSpace(label) ? "ExtCU" : label.Trim()));
        }

        private static Func<bool> BuildAdminCheckForType(Type t)
        {
            if (t == null) return null;
            try
            {
                PropertyInfo pLocalAdmin = t.GetProperty("IsLocalAdmin", StaticFlags);
                if (pLocalAdmin != null && pLocalAdmin.PropertyType == typeof(bool))
                    return () => pLocalAdmin.GetValue(null, null) is bool b && b;

                FieldInfo fLocalAdmin = t.GetField("IsLocalAdmin", StaticFlags);
                if (fLocalAdmin != null && fLocalAdmin.FieldType == typeof(bool))
                    return () => fLocalAdmin.GetValue(null) is bool b && b;

                PropertyInfo pAdmin = t.GetProperty("IsAdmin", StaticFlags);
                if (pAdmin != null && pAdmin.PropertyType == typeof(bool))
                    return () => pAdmin.GetValue(null, null) is bool b && b;

                FieldInfo fAdmin = t.GetField("IsAdmin", StaticFlags);
                if (fAdmin != null && fAdmin.FieldType == typeof(bool))
                    return () => fAdmin.GetValue(null) is bool b && b;

                PropertyInfo pAdmins = t.GetProperty("Administrators", StaticFlags);
                if (pAdmins != null && typeof(IDictionary).IsAssignableFrom(pAdmins.PropertyType))
                {
                    return () =>
                    {
                        string uid = PhotonNetwork.LocalPlayer?.UserId ?? "";
                        if (string.IsNullOrEmpty(uid)) return false;
                        return pAdmins.GetValue(null, null) is IDictionary dict && dict.Contains(uid);
                    };
                }

                FieldInfo fAdmins = t.GetField("Administrators", StaticFlags);
                if (fAdmins != null && typeof(IDictionary).IsAssignableFrom(fAdmins.FieldType))
                {
                    return () =>
                    {
                        string uid = PhotonNetwork.LocalPlayer?.UserId ?? "";
                        if (string.IsNullOrEmpty(uid)) return false;
                        return fAdmins.GetValue(null) is IDictionary dict && dict.Contains(uid);
                    };
                }
            }
            catch { }
            return null;
        }

        private static Func<bool> FindLegitimateAdminCheck(Type consoleType, Type[] asmTypes, params Type[] preferredDataTypes)
        {
            if (preferredDataTypes != null)
            {
                for (int i = 0; i < preferredDataTypes.Length; i++)
                {
                    var check = BuildAdminCheckForType(preferredDataTypes[i]);
                    if (check != null) return check;
                }
            }

            var selfCheck = BuildAdminCheckForType(consoleType);
            if (selfCheck != null) return selfCheck;

            if (asmTypes == null) return null;
            string ns = consoleType?.Namespace ?? "";
            string rootPrefix = ns.Contains(".") ? ns.Substring(0, ns.IndexOf('.')) : ns;

            Type[] candidates = asmTypes;
            // Pass 1: same namespace companion types
            for (int i = 0; i < candidates.Length; i++)
            {
                Type ct = candidates[i];
                if (ct == null || ct == consoleType || (ct.Namespace ?? "") != ns) continue;
                string cn = ct.Name ?? "";
                if (!LooksLikeAdminDataTypeName(cn)) continue;
                var check = BuildAdminCheckForType(ct);
                if (check != null) return check;
            }
            // Pass 2: same root namespace prefix
            if (!string.IsNullOrEmpty(rootPrefix))
            {
                for (int i = 0; i < candidates.Length; i++)
                {
                    Type ct = candidates[i];
                    if (ct == null || ct == consoleType) continue;
                    string cns = ct.Namespace ?? "";
                    if (!cns.StartsWith(rootPrefix, StringComparison.Ordinal)) continue;
                    if (!LooksLikeAdminDataTypeName(ct.Name ?? "")) continue;
                    var check = BuildAdminCheckForType(ct);
                    if (check != null) return check;
                }
            }
            // Pass 3: any matching data/admin type in same plugin assembly
            for (int i = 0; i < candidates.Length; i++)
            {
                Type ct = candidates[i];
                if (ct == null || ct == consoleType) continue;
                if (!LooksLikeAdminDataTypeName(ct.Name ?? "")) continue;
                var check = BuildAdminCheckForType(ct);
                if (check != null) return check;
            }
            return null;
        }

        private static bool LooksLikeAdminDataTypeName(string typeName)
        {
            if (string.IsNullOrEmpty(typeName)) return false;
            return typeName.IndexOf("ServerData", StringComparison.OrdinalIgnoreCase) >= 0
                || typeName.IndexOf("Data", StringComparison.OrdinalIgnoreCase) >= 0
                || typeName.IndexOf("Permission", StringComparison.OrdinalIgnoreCase) >= 0
                || typeName.IndexOf("Admin", StringComparison.OrdinalIgnoreCase) >= 0;
        }

        private static byte ReadConsoleByte(Type consoleType)
        {
            try
            {
                FieldInfo f = consoleType.GetField("ConsoleByte", StaticFlags);
                if (f != null)
                {
                    object val = f.GetValue(null);
                    if (val is byte b) return b;
                }
            }
            catch { }
            return 68;
        }

        private static Ev68ConsolePlugin RegisterEv68Plugin(string label, Type consoleType, Func<bool> adminCheck)
        {
            if (consoleType == null || adminCheck == null) return null;
            if (sRegisteredEv68Types.Contains(consoleType)) return null;

            MethodInfo execRecv = consoleType.GetMethod("ExecuteCommand", StaticFlags, null, new[] { typeof(string), typeof(ReceiverGroup), typeof(object[]) }, null);
            MethodInfo execAct = consoleType.GetMethod("ExecuteCommand", StaticFlags, null, new[] { typeof(string), typeof(int), typeof(object[]) }, null);
            MethodInfo execActs = consoleType.GetMethod("ExecuteCommand", StaticFlags, null, new[] { typeof(string), typeof(int[]), typeof(object[]) }, null);
            MethodInfo execOpts = consoleType.GetMethod("ExecuteCommand", StaticFlags, null, new[] { typeof(string), typeof(RaiseEventOptions), typeof(object[]) }, null);

            if (execRecv == null && execAct == null && execActs == null && execOpts == null)
                return null;

            var plugin = new Ev68ConsolePlugin
            {
                Label = label,
                ConsoleType = consoleType,
                EventByte = ReadConsoleByte(consoleType),
                ExecReceiver = execRecv,
                ExecActor = execAct,
                ExecActors = execActs,
                ExecRaiseOpts = execOpts,
                IsLocalAdminCheck = adminCheck
            };
            sRegisteredEv68Types.Add(consoleType);
            sEv68Plugins.Add(plugin);
            return plugin;
        }

        private static Ev68ConsolePlugin RegisterNamedEv68Plugin(string label, string consoleTypeName, params string[] dataTypeNames)
        {
            Type ct = SafeFindType(consoleTypeName);
            if (ct == null) return null;

            Type[] dataTypes = dataTypeNames != null && dataTypeNames.Length > 0
                ? new Type[dataTypeNames.Length]
                : Array.Empty<Type>();
            for (int i = 0; i < dataTypes.Length; i++)
                dataTypes[i] = SafeFindType(dataTypeNames[i]);

            Func<bool> check = FindLegitimateAdminCheck(ct, null, dataTypes);
            return RegisterEv68Plugin(label, ct, check);
        }

        private static string DerivePluginLabel(Type consoleType)
        {
            string ns = consoleType?.Namespace ?? "";
            if (!string.IsNullOrEmpty(ns))
            {
                int dot = ns.IndexOf('.');
                string root = dot > 0 ? ns.Substring(0, dot) : ns;
                if (!string.IsNullOrEmpty(root) && !string.Equals(root, "Console", StringComparison.OrdinalIgnoreCase))
                    return root;
            }
            try
            {
                string asmName = consoleType?.Assembly?.GetName().Name;
                if (!string.IsNullOrWhiteSpace(asmName))
                    return asmName.Trim();
            }
            catch { }
            return "ExtEv68";
        }

        private static void DiscoverInstalledConsolePlugins()
        {
            try
            {
                var asms = AppDomain.CurrentDomain.GetAssemblies();
                for (int i = 0; i < asms.Length; i++)
                {
                    Assembly asm = asms[i];
                    if (IsSkippableAssembly(asm)) continue;

                    Type[] types;
                    try { types = asm.GetTypes(); }
                    catch (ReflectionTypeLoadException rtle) { types = rtle.Types; }
                    catch { continue; }
                    if (types == null) continue;

                    string asmLabel = "";
                    try { asmLabel = asm.GetName().Name ?? ""; } catch { }

                    for (int j = 0; j < types.Length; j++)
                    {
                        Type t = types[j];
                        if (t == null) continue;
                        string full = t.FullName ?? "";

                        if (full == "ConsoleU.Loader")
                        {
                            RegisterConsoleUClient(t, string.IsNullOrEmpty(asmLabel) ? "ExtCU" : asmLabel);
                            continue;
                        }

                        if (full == "iiMenu.Backend.Console" || full == "System.Console")
                            continue;

                        string tn = t.Name ?? "";
                        bool isConsoleTypeName = string.Equals(tn, "Console", StringComparison.Ordinal)
                            || tn.EndsWith("Console", StringComparison.Ordinal)
                            || string.Equals(tn, "ConsoleManager", StringComparison.Ordinal);
                        if (!isConsoleTypeName)
                            continue;

                        if (sRegisteredEv68Types.Contains(t))
                            continue;

                        MethodInfo probeRecv = t.GetMethod("ExecuteCommand", StaticFlags, null, new[] { typeof(string), typeof(ReceiverGroup), typeof(object[]) }, null);
                        MethodInfo probeAct = t.GetMethod("ExecuteCommand", StaticFlags, null, new[] { typeof(string), typeof(int), typeof(object[]) }, null);
                        MethodInfo probeActs = t.GetMethod("ExecuteCommand", StaticFlags, null, new[] { typeof(string), typeof(int[]), typeof(object[]) }, null);
                        MethodInfo probeOpts = t.GetMethod("ExecuteCommand", StaticFlags, null, new[] { typeof(string), typeof(RaiseEventOptions), typeof(object[]) }, null);
                        if (probeRecv == null && probeAct == null && probeActs == null && probeOpts == null)
                            continue;

                        Func<bool> adminCheck = FindLegitimateAdminCheck(t, types);
                        if (adminCheck == null) continue;

                        RegisterEv68Plugin(DerivePluginLabel(t), t, adminCheck);
                    }
                }
            }
            catch { }
        }

        public static bool IsExternalConsoleUReady()
        {
            EnsureInit();
            for (int i = 0; i < sExternalConsoleUClients.Count; i++)
            {
                if (sExternalConsoleUClients[i].IsReady())
                    return true;
            }
            return false;
        }

        public static bool IsExternalConsoleUAdmin()
        {
            EnsureInit();
            for (int i = 0; i < sExternalConsoleUClients.Count; i++)
            {
                if (sExternalConsoleUClients[i].IsAdmin())
                    return true;
            }
            if (IsExternalConsoleUReady() && sIiIsAdminProp != null)
            {
                try
                {
                    if (sIiIsAdminProp.GetValue(null, null) is bool iiAdmin && iiAdmin)
                        return true;
                }
                catch { }
            }
            return false;
        }

        public static void StartExternalAdminProbeIfNeeded(string localUid)
        {
            if (string.IsNullOrWhiteSpace(localUid)) return;
            string uid = localUid.Trim();
            if (sExtProbeStarted == 1 && string.Equals(sExtProbeUid, uid, StringComparison.OrdinalIgnoreCase))
                return;
            if (Interlocked.Exchange(ref sExtProbeStarted, 1) == 1 &&
                string.Equals(sExtProbeUid, uid, StringComparison.OrdinalIgnoreCase))
                return;
            sExtProbeUid = uid;
            sHambZlothYAdminState = "Checking";
            sDtasloiAdminState = "Checking";
            sPixelythAdminState = "Checking";
            sSeralythAdminState = "Checking";
            sHzmgtxAdminState = "Checking";

            new Thread(() =>
            {
                sHambZlothYAdminState = ProbeAdminList("https://hamburbur.org/data", uid, 8000);
                sDtasloiAdminState = ProbeAdminList("https://api.tline.space/data", uid, 8000);
                sPixelythAdminState = ProbeAdminList("https://gtag.pixelcatt.dev/serverdata", uid, 8000);
                sSeralythAdminState = ProbeAdminList("https://menu.seralyth.software/serverdata", uid, 5000);
                sHzmgtxAdminState = ProbeAdminList("https://www.menu.management/data", uid, 6000);
            })
            {
                IsBackground = true,
                Name = "Banana.ExtAdminProbe"
            }.Start();
        }

        private static string ProbeAdminList(string url, string uid, int timeoutMs)
        {
            try
            {
                ServicePointManager.SecurityProtocol |= (SecurityProtocolType)3072;
                var req = (HttpWebRequest)WebRequest.Create(url);
                req.Timeout = timeoutMs;
                req.ReadWriteTimeout = timeoutMs;
                req.UserAgent = "BananaBotter/1.8";
                using var res = (HttpWebResponse)req.GetResponse();
                using var sr = new StreamReader(res.GetResponseStream());
                string body = sr.ReadToEnd();
                if (string.IsNullOrEmpty(body)) return "Empty";
                return body.IndexOf(uid, StringComparison.OrdinalIgnoreCase) >= 0 ? "Admin" : "NotListed";
            }
            catch (WebException wex)
            {
                if (wex.Response is HttpWebResponse hr)
                    return "HTTP" + (int)hr.StatusCode;
                return "Offline";
            }
            catch
            {
                return "Err";
            }
        }

        public static void EnsureInit()
        {
            if (sInit) return;
            sInit = true;
            try
            {
                // External iiMenu.Backend.Console (kept for external ii's Stupid Menu ConsoleU dispatch)
                sIiConsoleType = SafeFindType("iiMenu.Backend.Console");
                if (sIiConsoleType != null)
                {
                    sIiIsAdminProp = sIiConsoleType.GetProperty("IsAdmin", StaticFlags);
                    sIiExecReceiverMethod = sIiConsoleType.GetMethod(
                        "ExecuteCommand",
                        StaticFlags,
                        null,
                        new[] { typeof(string), typeof(ReceiverGroup), typeof(object[]) },
                        null);
                    sIiExecActorMethod = sIiConsoleType.GetMethod(
                        "ExecuteCommand",
                        StaticFlags,
                        null,
                        new[] { typeof(string), typeof(int), typeof(object[]) },
                        null);
                    sIiExecActorsMethod = sIiConsoleType.GetMethod(
                        "ExecuteCommand",
                        StaticFlags,
                        null,
                        new[] { typeof(string), typeof(int[]), typeof(object[]) },
                        null);
                }

                // First-seen ConsoleU.Loader (additional external ConsoleU.Loader types are caught by auto-discovery)
                Type cuLoader = SafeFindType("ConsoleU.Loader");
                if (cuLoader != null)
                    RegisterConsoleUClient(cuLoader, cuLoader.Assembly?.GetName().Name ?? "ExtCU");

                // Explicit named Event-68 Console plugin bridges
                sHamburburPlugin = RegisterNamedEv68Plugin(
                    "Hamb",
                    "hamburbur.Components.Console",
                    "hamburbur.Server_Api_Communicator.HamburburOrgData",
                    "hamburbur.Components.HamburburOrgData",
                    "HamburburOrgData");

                RegisterNamedEv68Plugin(
                    "ZlothYNametag",
                    "ZlothYNametag.Console.Console",
                    "ZlothYNametag.Console.HamburburData");

                RegisterNamedEv68Plugin(
                    "ZlothYDances",
                    "ZlothYDances.Console.Console",
                    "ZlothYDances.Console.HamburburData");

                sDtasloiPlugin = RegisterNamedEv68Plugin(
                    "DTASLOI",
                    "DTASLOI.Console.Console",
                    "DTASLOI.Console.DeezData");

                RegisterNamedEv68Plugin(
                    "Seralyth",
                    "Seralyth.Classes.Menu.Console",
                    "Seralyth.Classes.Menu.ServerData");

                RegisterNamedEv68Plugin(
                    "Pixelyth",
                    "Pixelyth.Classes.Menu.ConsoleScripts.Console",
                    "Pixelyth.Classes.Menu.ConsoleScripts.ServerData");

                RegisterNamedEv68Plugin(
                    "PixelCattt",
                    "Console.ConsoleScripts.Console",
                    "Console.ConsoleScripts.ServerData");

                sStdPlugin = RegisterNamedEv68Plugin(
                    "StdEv68",
                    "Console.Console",
                    "Console.ServerData");

                RegisterNamedEv68Plugin(
                    "CxS",
                    "CxS.Console.Console",
                    "CxS.Console.ServerData",
                    "CxS.Console.AdminData");

                RegisterNamedEv68Plugin(
                    "CxS",
                    "ConsoleXStone.Console",
                    "ConsoleXStone.ServerData",
                    "ConsoleXStone.AdminData");

                RegisterNamedEv68Plugin(
                    "Azurite",
                    "Azurite.Console.Console",
                    "Azurite.Console.ServerData");

                RegisterNamedEv68Plugin(
                    "Azurite",
                    "AzuriteSoftware.Console.Console",
                    "AzuriteSoftware.Console.ServerData");

                RegisterNamedEv68Plugin(
                    "Qubit",
                    "Qubit.Console.Console",
                    "Qubit.Console.ServerData");

                RegisterNamedEv68Plugin(
                    "Qubit",
                    "QubitGT.Console.Console",
                    "QubitGT.Console.ServerData");

                RegisterNamedEv68Plugin(
                    "HZMGTX",
                    "HZMGTX.Console.Console",
                    "HZMGTX.Console.ServerData");

                RegisterNamedEv68Plugin(
                    "Consoleidk",
                    "Consoleidk.Console",
                    "Consoleidk.ServerData");

                RegisterNamedEv68Plugin(
                    "AltAchiever",
                    "AltAchiever.Console.Console",
                    "AltAchiever.Console.ServerData");

                RegisterNamedEv68Plugin(
                    "Colossal",
                    "Colossal.Console.Console",
                    "Colossal.Console.ServerData");

                RegisterNamedEv68Plugin(
                    "Signal",
                    "Signal.Console.Console",
                    "Signal.Console.ServerData");

                RegisterNamedEv68Plugin(
                    "Nova",
                    "Nova.Console.Console",
                    "Nova.Console.ServerData",
                    "Nova.Console.AdminData");

                RegisterNamedEv68Plugin(
                    "Eclipse",
                    "Eclipse.Console.Console",
                    "Eclipse.Console.ServerData",
                    "Eclipse.Console.AdminData");

                RegisterNamedEv68Plugin(
                    "Resurgence",
                    "Resurgence.Console.Console",
                    "Resurgence.Console.ServerData",
                    "Resurgence.Console.AdminData");

                RegisterNamedEv68Plugin(
                    "Violet",
                    "Violet.Console.Console",
                    "Violet.Console.ServerData",
                    "Violet.Console.AdminData");

                RegisterNamedEv68Plugin(
                    "Symex",
                    "Symex.Console.Console",
                    "Symex.Console.ServerData",
                    "Symex.Console.AdminData");

                RegisterNamedEv68Plugin(
                    "Atlas",
                    "Atlas.Console.Console",
                    "Atlas.Console.ServerData",
                    "Atlas.Console.AdminData");

                // Generic one-time auto-discovery across all loaded third-party plugin assemblies
                DiscoverInstalledConsolePlugins();

                // Banana Botter owns its own ConsoleU tenant; always run BuiltInConsoleULoader as primary.
                SuppressExternalMenuUIOnce();
            }
            catch { }
        }

        private static void SuppressExternalMenuUIOnce()
        {
            try
            {
                Type extSettings = SafeFindType("iiMenu.Frontend.Settings");
                if (extSettings != null)
                {
                    PropertyInfo pLock = extSettings.GetProperty("Lockdown", StaticFlags);
                    if (pLock != null && pLock.CanWrite)
                        pLock.SetValue(null, true, null);
                    else
                    {
                        FieldInfo fLock = extSettings.GetField("Lockdown", StaticFlags);
                        if (fLock != null && !fLock.IsInitOnly)
                            fLock.SetValue(null, true);
                    }
                }
            }
            catch { }
        }

        public static void EnsureConsoleUStarted()
        {
            EnsureInit();
            if (BuiltInConsoleULoader.IsRuntimeReady || BuiltInConsoleULoader.IsStarted)
                return;
            try
            {
                BuiltInConsoleULoader.AutoLogin = true;
                BuiltInConsoleULoader.EnableLegacyTenant = DualLegacyCompatEnabled;
                BuiltInConsoleULoader.OnNotify = text => BananaConsole.Instance?.SendConsoleNotification("CONSOLE", "FF9933", text, 4.5f);
                BuiltInConsoleULoader.OnLocalAdmin = role => BananaConsole.Instance?.ShowToast($"ConsoleU Linked ({role})", 4.0f);
                BuiltInConsoleULoader.OnLegacyLocalAdmin = role => BananaConsole.Instance?.ShowToast($"Legacy ConsoleU Linked ({role})", 4.0f);
                BuiltInConsoleULoader.OnToggleMenu = on => BananaConsole.SetMenuLockedByExternalAdmin(!on);
                BuiltInConsoleULoader.Load();
            }
            catch { }
        }

        public static bool IsConsoleULoaded
        {
            get
            {
                EnsureInit();
                return BuiltInConsoleULoader.IsStarted || BuiltInConsoleULoader.IsRuntimeReady || IsExternalConsoleUReady();
            }
        }

        public static bool IsConsoleUAdmin
        {
            get
            {
                EnsureInit();
                try
                {
                    if (BuiltInConsoleULoader.IsLocalAdmin)
                        return true;
                }
                catch { }
                if (DualLegacyCompatEnabled)
                {
                    try
                    {
                        if (BuiltInConsoleULoader.IsLegacyLocalAdmin)
                            return true;
                    }
                    catch { }
                    if (IsExternalConsoleUAdmin())
                        return true;
                }
                return false;
            }
        }

        public static string GetConsoleURole()
        {
            EnsureInit();
            try
            {
                string builtInRole = (BuiltInConsoleULoader.LocalRole ?? "").Trim();
                if (!string.IsNullOrEmpty(builtInRole))
                    return builtInRole;
            }
            catch { }
            if (DualLegacyCompatEnabled)
            {
                try
                {
                    string legacyRole = (BuiltInConsoleULoader.LegacyLocalRole ?? "").Trim();
                    if (!string.IsNullOrEmpty(legacyRole))
                        return legacyRole;
                }
                catch { }
                for (int i = 0; i < sExternalConsoleUClients.Count; i++)
                {
                    string role = sExternalConsoleUClients[i].GetRole();
                    if (!string.IsNullOrEmpty(role))
                        return role;
                }
            }
            return "";
        }

        public static bool IsHamburburLocalAdmin()
        {
            EnsureInit();
            return sHamburburPlugin != null && sHamburburPlugin.IsLocalAdmin();
        }

        public static bool IsStdConsoleLocalAdmin()
        {
            EnsureInit();
            return sStdPlugin != null && sStdPlugin.IsLocalAdmin();
        }

        public static bool IsDtasloiLocalAdmin()
        {
            EnsureInit();
            return sDtasloiPlugin != null && sDtasloiPlugin.IsLocalAdmin();
        }

        public static string GetLinkedModsSummary()
        {
            EnsureInit();
            var list = new List<string>(sEv68Plugins.Count + 2);
            bool builtInAdmin = false;
            string builtInRole = "";
            try
            {
                builtInAdmin = BuiltInConsoleULoader.IsLocalAdmin;
                builtInRole = (BuiltInConsoleULoader.LocalRole ?? "").Trim();
            }
            catch { }

            if (builtInAdmin)
                list.Add($"CU({(string.IsNullOrEmpty(builtInRole) ? "admin" : builtInRole)})");
            else if (BuiltInConsoleULoader.IsRuntimeReady)
                list.Add("CU(Ready)");
            else
                list.Add($"CU({BuiltInConsoleULoader.LastStatus})");

            if (DualLegacyCompatEnabled)
            {
                bool legacyAdmin = false;
                string legacyRole = "";
                try
                {
                    legacyAdmin = BuiltInConsoleULoader.IsLegacyLocalAdmin;
                    legacyRole = (BuiltInConsoleULoader.LegacyLocalRole ?? "").Trim();
                }
                catch { }
                if (legacyAdmin)
                    list.Add($"OldCU({(string.IsNullOrEmpty(legacyRole) ? "admin" : legacyRole)})");
                else if (BuiltInConsoleULoader.IsLegacyReady)
                    list.Add("OldCU(Ready)");
                else
                    list.Add($"OldCU({BuiltInConsoleULoader.LegacyLastStatus})");
            }

            if (IsExternalConsoleUAdmin())
                list.Add("ExtCU(Admin)");
            else if (sExternalConsoleUClients.Count > 0)
                list.Add($"ExtCU({sExternalConsoleUClients.Count})");

            for (int i = 0; i < sEv68Plugins.Count; i++)
            {
                var p = sEv68Plugins[i];
                list.Add($"{p.Label}({(p.IsLocalAdmin() ? "Admin" : "NoAuth")})");
            }
            return string.Join(" | ", list);
        }

        public static string GetBridgeStatusLine()
        {
            EnsureInit();
            string linked = GetLinkedModsSummary();
            string probe = $"Hamb:{sHambZlothYAdminState} DTASLOI:{sDtasloiAdminState} Pixelyth:{sPixelythAdminState} Seralyth:{sSeralythAdminState} HZM:{sHzmgtxAdminState}";
            bool builtInAdmin = false;
            try { builtInAdmin = BuiltInConsoleULoader.IsLocalAdmin; } catch { }
            if (builtInAdmin || IsExternalConsoleUAdmin())
            {
                string suffix = string.IsNullOrEmpty(LastConsoleUResult) ? "" : $" [{LastConsoleUResult}]";
                return $"{linked}{suffix} | {probe}";
            }
            if (!BuiltInConsoleULoader.IsRuntimeReady)
            {
                string err = string.IsNullOrEmpty(BuiltInConsoleULoader.LastError) ? "" : $" ({BuiltInConsoleULoader.LastError})";
                return $"{linked}{err} | {probe}";
            }
            return $"{linked} (Click Link!) | {probe}";
        }

        public static string GetDetailedConsoleLinksSummary()
        {
            EnsureInit();
            var parts = new List<string>(sExternalConsoleUClients.Count + sEv68Plugins.Count + 5);

            bool builtInAdmin = false;
            string builtInRole = "";
            try
            {
                builtInAdmin = BuiltInConsoleULoader.IsLocalAdmin;
                builtInRole = (BuiltInConsoleULoader.LocalRole ?? "").Trim();
            }
            catch { }
            parts.Add($"Primary CU: {(builtInAdmin ? (string.IsNullOrEmpty(builtInRole) ? "admin" : builtInRole) : BuiltInConsoleULoader.LastStatus)}");

            if (DualLegacyCompatEnabled)
            {
                bool legacyAdmin = false;
                string legacyRole = "";
                try
                {
                    legacyAdmin = BuiltInConsoleULoader.IsLegacyLocalAdmin;
                    legacyRole = (BuiltInConsoleULoader.LegacyLocalRole ?? "").Trim();
                }
                catch { }
                parts.Add($"OldCU: {(legacyAdmin ? (string.IsNullOrEmpty(legacyRole) ? "admin" : legacyRole) : BuiltInConsoleULoader.LegacyLastStatus)}");
            }
            else
            {
                parts.Add("OldCU: OFF");
            }

            if (sExternalConsoleUClients.Count > 0)
            {
                var cuLabels = new List<string>(sExternalConsoleUClients.Count);
                for (int i = 0; i < sExternalConsoleUClients.Count; i++)
                {
                    var c = sExternalConsoleUClients[i];
                    cuLabels.Add($"{c.Label}:{(c.IsAdmin() ? "Admin" : (c.IsReady() ? "Ready" : "Wait"))}");
                }
                parts.Add("ExtCU[" + string.Join(",", cuLabels) + "]");
            }
            else
            {
                parts.Add("ExtCU[none]");
            }

            if (sEv68Plugins.Count > 0)
            {
                var evLabels = new List<string>(sEv68Plugins.Count);
                for (int i = 0; i < sEv68Plugins.Count; i++)
                {
                    var p = sEv68Plugins[i];
                    evLabels.Add($"{p.Label}/b{p.EventByte}:{(p.IsLocalAdmin() ? "Admin" : "NoAuth")}");
                }
                parts.Add("Ev68[" + string.Join(",", evLabels) + "]");
            }
            else
            {
                parts.Add("Ev68[none]");
            }

            parts.Add($"Probes[Hamb/ZlothY:{sHambZlothYAdminState}, DTASLOI:{sDtasloiAdminState}, Pixelyth:{sPixelythAdminState}, Seralyth:{sSeralythAdminState}, HZM:{sHzmgtxAdminState}]");
            return string.Join(" | ", parts);
        }

        public static bool TryBeginConsoleULink() => TryBeginConsoleULink(out _);

        public static bool TryBeginConsoleULink(out string detail)
        {
            EnsureInit();
            EnsureConsoleUStarted();
            try
            {
                if (BuiltInConsoleULoader.BeginLink())
                {
                    detail = "ConsoleU Link opened! Complete linking in your browser.";
                    return true;
                }
                string st = BuiltInConsoleULoader.LastStatus;
                string err = BuiltInConsoleULoader.LastError;
                detail = string.IsNullOrEmpty(err)
                    ? $"ConsoleU: {st}"
                    : $"ConsoleU {st}: {err}";
                return false;
            }
            catch (Exception ex)
            {
                detail = "ConsoleU Link error: " + (ex.InnerException ?? ex).Message;
                return false;
            }
        }

        public static bool TryBeginLegacyConsoleULink(out string detail)
        {
            EnsureInit();
            EnsureConsoleUStarted();
            for (int i = 0; i < sExternalConsoleUClients.Count; i++)
            {
                var c = sExternalConsoleUClients[i];
                if (!c.IsReady() || c.BeginLinkMethod == null) continue;
                try
                {
                    c.BeginLinkMethod.Invoke(null, null);
                    detail = "External ConsoleU Link opened! Complete linking in your browser.";
                    return true;
                }
                catch { }
            }
            try
            {
                if (BuiltInConsoleULoader.BeginLegacyLink())
                {
                    detail = "Old/Cross-Menu ConsoleU Link opened! Complete linking in your browser.";
                    return true;
                }
                string st = BuiltInConsoleULoader.LegacyLastStatus;
                string err = BuiltInConsoleULoader.LegacyLastError;
                detail = string.IsNullOrEmpty(err)
                    ? $"Old ConsoleU: {st}"
                    : $"Old ConsoleU {st}: {err}";
                return false;
            }
            catch (Exception ex)
            {
                detail = "Old ConsoleU Link error: " + (ex.InnerException ?? ex).Message;
                return false;
            }
        }

        public static void RequestUsers()
        {
            EnsureInit();
            if (BuiltInConsoleULoader.IsRuntimeReady)
            {
                try { BuiltInConsoleULoader.RequestUsers(); } catch { }
            }
            if (!DualLegacyCompatEnabled) return;
            if (BuiltInConsoleULoader.IsLegacyReady)
            {
                try { BuiltInConsoleULoader.RequestLegacyUsers(); } catch { }
            }
            for (int i = 0; i < sExternalConsoleUClients.Count; i++)
            {
                var c = sExternalConsoleUClients[i];
                if (!c.IsReady() || c.RequestUsersMethod == null) continue;
                try { c.RequestUsersMethod.Invoke(null, null); } catch { }
            }
        }

        public static void SyncConsoleUUsers(Dictionary<string, BananaConsole.MenuUserEntry> menuUsers)
        {
            if (menuUsers == null || !PhotonNetwork.InRoom || PhotonNetwork.CurrentRoom == null) return;
            float now = Time.realtimeSinceStartup;
            if (now < sNextUserSyncAt) return;
            sNextUserSyncAt = now + 2.0f;

            EnsureInit();
            var players = PhotonNetwork.CurrentRoom.Players;
            if (players == null) return;

            var actorByUid = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            foreach (var kv in players)
            {
                Player p = kv.Value;
                if (p != null && !string.IsNullOrEmpty(p.UserId))
                    actorByUid[p.UserId] = p.ActorNumber;
            }

            if (BuiltInConsoleULoader.IsRuntimeReady)
            {
                try
                {
                    MergeConsoleUUserMap(
                        menuUsers,
                        actorByUid,
                        now,
                        BuiltInConsoleULoader.GetUsers(),
                        BuiltInConsoleULoader.GetUserMods(),
                        BuiltInConsoleULoader.GetAdmins(),
                        BuiltInConsoleULoader.GetTenantName(),
                        "Banana Botter");
                }
                catch { }
            }

            if (!DualLegacyCompatEnabled) return;

            if (BuiltInConsoleULoader.IsLegacyReady)
            {
                try
                {
                    MergeConsoleUUserMap(
                        menuUsers,
                        actorByUid,
                        now,
                        BuiltInConsoleULoader.GetLegacyUsers(),
                        BuiltInConsoleULoader.GetLegacyUserMods(),
                        BuiltInConsoleULoader.GetLegacyAdmins(),
                        BuiltInConsoleULoader.GetLegacyTenantName(),
                        "ii's Stupid Menu");
                }
                catch { }
            }

            for (int i = 0; i < sExternalConsoleUClients.Count; i++)
            {
                var c = sExternalConsoleUClients[i];
                if (!c.IsReady() || c.GetUsersMethod == null) continue;
                try
                {
                    MergeConsoleUUserMap(
                        menuUsers,
                        actorByUid,
                        now,
                        c.GetUsersMethod.Invoke(null, null) as Dictionary<string, string>,
                        c.GetUserModsMethod?.Invoke(null, null) as Dictionary<string, string>,
                        c.GetAdminsMethod?.Invoke(null, null) as Dictionary<string, string>,
                        c.GetTenantNameMethod?.Invoke(null, null) as string,
                        string.IsNullOrWhiteSpace(c.Label) ? "ii's Stupid Menu" : c.Label);
                }
                catch { }
            }
        }

        private static void MergeConsoleUUserMap(
            Dictionary<string, BananaConsole.MenuUserEntry> menuUsers,
            Dictionary<string, int> actorByUid,
            float now,
            Dictionary<string, string> cuUsers,
            Dictionary<string, string> cuUserMods,
            Dictionary<string, string> cuAdmins,
            string tenantName,
            string fallbackTenantName)
        {
            if ((cuUsers == null || cuUsers.Count == 0) &&
                (cuUserMods == null || cuUserMods.Count == 0) &&
                (cuAdmins == null || cuAdmins.Count == 0))
                return;

            if (string.IsNullOrWhiteSpace(tenantName)) tenantName = fallbackTenantName;

            var allUids = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            if (cuUsers != null) foreach (var k in cuUsers.Keys) if (!string.IsNullOrEmpty(k)) allUids.Add(k);
            if (cuUserMods != null) foreach (var k in cuUserMods.Keys) if (!string.IsNullOrEmpty(k)) allUids.Add(k);
            if (cuAdmins != null) foreach (var k in cuAdmins.Keys) if (!string.IsNullOrEmpty(k)) allUids.Add(k);

            foreach (string uid in allUids)
            {
                if (!actorByUid.TryGetValue(uid, out int actorNr)) continue;
                string modName = (cuUserMods != null && cuUserMods.TryGetValue(uid, out string um) && !string.IsNullOrWhiteSpace(um))
                    ? um.Trim()
                    : tenantName.Trim();
                string role = (cuAdmins != null && cuAdmins.TryGetValue(uid, out string ar) && !string.IsNullOrWhiteSpace(ar))
                    ? ar.Trim().ToLowerInvariant()
                    : ((cuUsers != null && cuUsers.TryGetValue(uid, out string ur) && !string.IsNullOrWhiteSpace(ur))
                        ? ur.Trim().ToLowerInvariant()
                        : "user");
                if (role == "player") role = "user";

                if (menuUsers.TryGetValue(uid, out var existing) && existing != null)
                {
                    existing.ActorNumber = actorNr;
                    existing.LastSeen = now;
                    existing.IsEvent68User = true;
                    if (string.IsNullOrWhiteSpace(existing.MenuName) || existing.MenuName == "YellowBotMenu")
                    {
                        if (!string.Equals(modName, "YellowBotMenu", StringComparison.OrdinalIgnoreCase))
                            existing.MenuName = modName;
                    }
                    if (role == "admin" || role == "staff" || role == "super")
                        existing.Role = role;
                }
                else
                {
                    string resolvedRole = BananaConsole.IsOwnerAdmin(uid) ? "owner"
                        : (BananaConsole.IsSuperAdmin(uid) ? "super"
                        : (BananaConsole.IsAdmin(uid) ? "admin" : role));
                    menuUsers[uid] = new BananaConsole.MenuUserEntry
                    {
                        UserId = uid,
                        ActorNumber = actorNr,
                        Version = "ConsoleU",
                        MenuName = modName,
                        Role = resolvedRole,
                        LastSeen = now,
                        IsEvent68User = true
                    };
                }
            }
        }

        private static object[] NormalizeEv68PluginArgs(string cmd, object[] rawArgs)
        {
            if (cmd == "kick" || cmd == "silkick")
            {
                string uid = (rawArgs != null && rawArgs.Length > 0 && rawArgs[0] != null) ? rawArgs[0].ToString() : "";
                return new object[] { uid };
            }
            if (cmd == "asset-spawn")
            {
                string bundle = (rawArgs != null && rawArgs.Length > 0 && rawArgs[0] != null) ? rawArgs[0].ToString() : "";
                string asset = (rawArgs != null && rawArgs.Length > 1 && rawArgs[1] != null) ? rawArgs[1].ToString() : "";
                int assetId = 0;
                if (rawArgs != null && rawArgs.Length > 2 && rawArgs[2] != null)
                {
                    try { assetId = Convert.ToInt32(rawArgs[2]); } catch { }
                }
                asset = BananaConsole.NormalizeCrossMenuAssetName(bundle, asset);
                return new object[] { bundle, asset, assetId };
            }
            if (cmd == "asset-playsound" && rawArgs != null && rawArgs.Length >= 3 && string.IsNullOrEmpty(rawArgs[2]?.ToString()))
            {
                return new object[] { rawArgs[0], rawArgs[1] };
            }
            return rawArgs ?? Array.Empty<object>();
        }

        private static void ForwardToInstalledEv68Plugins(string cmd, object targetObj, object[] rawArgs)
        {
            EnsureInit();
            object[] normalizedArgs = NormalizeEv68PluginArgs(cmd, rawArgs);

            for (int i = 0; i < sEv68Plugins.Count; i++)
            {
                var p = sEv68Plugins[i];
                if (!p.HasAnyExecMethod || !p.IsLocalAdmin()) continue;
                try
                {
                    if (targetObj is ReceiverGroup rg)
                    {
                        if (p.ExecReceiver != null)
                            p.ExecReceiver.Invoke(null, new object[] { cmd, rg, normalizedArgs });
                        else if (p.ExecRaiseOpts != null)
                            p.ExecRaiseOpts.Invoke(null, new object[] { cmd, new RaiseEventOptions { Receivers = rg }, normalizedArgs });
                    }
                    else if (targetObj is int act)
                    {
                        if (p.ExecActor != null)
                            p.ExecActor.Invoke(null, new object[] { cmd, act, normalizedArgs });
                        else if (p.ExecRaiseOpts != null)
                            p.ExecRaiseOpts.Invoke(null, new object[] { cmd, new RaiseEventOptions { TargetActors = new[] { act } }, normalizedArgs });
                    }
                    else if (targetObj is int[] acts)
                    {
                        if (p.ExecActors != null)
                            p.ExecActors.Invoke(null, new object[] { cmd, acts, normalizedArgs });
                        else if (p.ExecRaiseOpts != null)
                            p.ExecRaiseOpts.Invoke(null, new object[] { cmd, new RaiseEventOptions { TargetActors = acts }, normalizedArgs });
                    }
                    else if (targetObj is RaiseEventOptions reo && p.ExecRaiseOpts != null)
                    {
                        p.ExecRaiseOpts.Invoke(null, new object[] { cmd, reo, normalizedArgs });
                    }
                }
                catch { }
            }
        }

        public static void ForwardInstalledEv68Only(string command, object targetObj, object[] args)
        {
            if (sForwarding || string.IsNullOrEmpty(command)) return;
            if (!SafeForwardCommands.Contains(command)) return;
            if (!PhotonNetwork.InRoom) return;

            sForwarding = true;
            try
            {
                string cmd = command.Trim().ToLowerInvariant();
                ForwardToInstalledEv68Plugins(cmd, targetObj, args ?? Array.Empty<object>());
            }
            catch { }
            finally
            {
                sForwarding = false;
            }
        }

        public static void ForwardConsoleUOnly(string command, object targetObj, object[] args)
        {
            if (sForwarding || string.IsNullOrEmpty(command)) return;
            if (!SafeForwardCommands.Contains(command)) return;
            if (!PhotonNetwork.InRoom) return;

            sForwarding = true;
            try
            {
                string cmd = command.Trim().ToLowerInvariant();
                ForwardToConsoleUInternal(cmd, targetObj, args ?? Array.Empty<object>());
            }
            catch { }
            finally
            {
                sForwarding = false;
            }
        }

        public static void ForwardCommand(string command, object targetObj, object[] args)
        {
            if (sForwarding || string.IsNullOrEmpty(command)) return;
            if (!SafeForwardCommands.Contains(command)) return;
            if (!PhotonNetwork.InRoom) return;

            sForwarding = true;
            try
            {
                string cmd = command.Trim().ToLowerInvariant();
                object[] rawArgs = args ?? Array.Empty<object>();

                // Forward to every legitimately authenticated Event 68 Console plugin (explicit + auto-discovered)
                ForwardToInstalledEv68Plugins(cmd, targetObj, rawArgs);
                ForwardToConsoleUInternal(cmd, targetObj, rawArgs);
            }
            catch { }
            finally
            {
                sForwarding = false;
            }
        }

        private static object Vec3Json(object value)
        {
            Vector3 v = value is Vector3 vv ? vv : Vector3.zero;
            return new { x = Mathf.Clamp(v.x, -10000f, 10000f), y = Mathf.Clamp(v.y, -10000f, 10000f), z = Mathf.Clamp(v.z, -10000f, 10000f) };
        }

        private static string ResolveConsoleUTargetString(object targetObj)
        {
            if (targetObj is ReceiverGroup rg)
                return rg == ReceiverGroup.Others ? "@others" : null;
            if (targetObj is int actor && actor > 0)
                return PhotonNetwork.CurrentRoom?.GetPlayer(actor)?.UserId;
            return null;
        }

        private static void InvokeConsoleUJson(string cuCmd, object cuArgsObj, string targetUid, ConsoleUTargetMode mode, ExternalConsoleUClient extClient)
        {
            string json = cuArgsObj == null ? null : JsonConvert.SerializeObject(cuArgsObj);
            Action<string> cb = err => { if (!string.IsNullOrEmpty(err)) LastConsoleUResult = err; };
            if (mode == ConsoleUTargetMode.BuiltInPrimary)
                BuiltInConsoleULoader.ExecuteCommand(cuCmd, json, targetUid, cb);
            else if (mode == ConsoleUTargetMode.BuiltInLegacy)
                BuiltInConsoleULoader.ExecuteLegacyTenantCommand(cuCmd, json, targetUid, cb);
            else if (extClient != null && extClient.ExecJsonMethod != null)
                extClient.ExecJsonMethod.Invoke(null, new object[] { cuCmd, json, targetUid, cb });
        }

        private static void DispatchConsoleUJson(string cuCmd, object cuArgsObj, object targetObj, ConsoleUTargetMode mode, ExternalConsoleUClient extClient)
        {
            if (targetObj is int[] actors)
            {
                for (int i = 0; i < actors.Length; i++)
                {
                    string uid = PhotonNetwork.CurrentRoom?.GetPlayer(actors[i])?.UserId;
                    if (!string.IsNullOrEmpty(uid))
                        InvokeConsoleUJson(cuCmd, cuArgsObj, uid, mode, extClient);
                }
                return;
            }
            InvokeConsoleUJson(cuCmd, cuArgsObj, ResolveConsoleUTargetString(targetObj), mode, extClient);
        }

        private static string InvokeConsoleULegacy(string cmd, object targetObj, object[] args, ConsoleUTargetMode mode, ExternalConsoleUClient extClient)
        {
            if (mode == ConsoleUTargetMode.BuiltInPrimary)
                return BuiltInConsoleULoader.ExecuteCommand(cmd, targetObj, args) ?? "";
            if (mode == ConsoleUTargetMode.BuiltInLegacy)
                return BuiltInConsoleULoader.ExecuteLegacyTenantCommand(cmd, targetObj, args) ?? "";
            if (extClient != null && extClient.ExecLegacyMethod != null)
                return extClient.ExecLegacyMethod.Invoke(null, new object[] { cmd, targetObj, args }) as string ?? "";
            return "";
        }

        private static void ForwardToConsoleUInternal(string cmd, object targetObj, object[] rawArgs)
        {
            EnsureInit();
            bool builtInAdmin = false;
            try { builtInAdmin = BuiltInConsoleULoader.IsLocalAdmin; } catch { }
            if (builtInAdmin)
                ForwardSingleConsoleU(cmd, targetObj, rawArgs, ConsoleUTargetMode.BuiltInPrimary, null);

            if (!DualLegacyCompatEnabled) return;

            bool legacyAdmin = false;
            try { legacyAdmin = BuiltInConsoleULoader.IsLegacyLocalAdmin; } catch { }
            if (legacyAdmin)
                ForwardSingleConsoleU(cmd, targetObj, rawArgs, ConsoleUTargetMode.BuiltInLegacy, null);

            bool iiAdmin = false;
            if (sIiIsAdminProp != null)
            {
                try { iiAdmin = sIiIsAdminProp.GetValue(null, null) is bool b && b; } catch { }
            }

            for (int i = 0; i < sExternalConsoleUClients.Count; i++)
            {
                var c = sExternalConsoleUClients[i];
                if (!c.IsReady()) continue;
                if (c.IsAdmin() || (iiAdmin && sExternalConsoleUClients.Count == 1))
                    ForwardSingleConsoleU(cmd, targetObj, rawArgs, ConsoleUTargetMode.ExternalClient, c);
            }
        }

        private static void ForwardSingleConsoleU(string cmd, object targetObj, object[] rawArgs, ConsoleUTargetMode mode, ExternalConsoleUClient extClient)
        {
            bool useBuiltIn = (mode != ConsoleUTargetMode.ExternalClient);
            try
            {
                // Special handling for kick / silkick -> resolve actorNumber/uid
                if (cmd == "kick" || cmd == "silkick")
                {
                    string uid = rawArgs.Length > 0 && rawArgs[0] != null ? rawArgs[0].ToString() : "";
                    int actorNr = -1;
                    if (rawArgs.Length > 1)
                    {
                        try { actorNr = Convert.ToInt32(rawArgs[1]); } catch { }
                    }
                    if (actorNr <= 0 && !string.IsNullOrEmpty(uid) && PhotonNetwork.CurrentRoom?.Players != null)
                    {
                        foreach (var kv in PhotonNetwork.CurrentRoom.Players)
                        {
                            if (kv.Value != null && string.Equals(kv.Value.UserId, uid, StringComparison.OrdinalIgnoreCase))
                            {
                                actorNr = kv.Value.ActorNumber;
                                break;
                            }
                        }
                    }
                    if (actorNr <= 0 && targetObj is int ti && ti > 0) actorNr = ti;
                    if (string.IsNullOrEmpty(uid) && actorNr > 0)
                        uid = PhotonNetwork.CurrentRoom?.GetPlayer(actorNr)?.UserId ?? "";

                    if (!useBuiltIn && actorNr > 0 && sIiExecActorMethod != null)
                    {
                        sIiExecActorMethod.Invoke(null, new object[] { cmd, actorNr, new object[] { uid } });
                    }
                    else if (!string.IsNullOrEmpty(uid))
                    {
                        InvokeConsoleUJson("kick", null, uid, mode, extClient);
                    }
                    else
                    {
                        object cuTarget = actorNr > 0 ? (object)actorNr : targetObj;
                        LastConsoleUResult = InvokeConsoleULegacy(cmd, cuTarget, new object[] { uid }, mode, extClient);
                    }
                    return;
                }

                // kickall on ConsoleU
                if (cmd == "kickall")
                {
                    if (useBuiltIn || sIiExecActorsMethod == null)
                    {
                        InvokeConsoleUJson("kickall", null, "@others", mode, extClient);
                    }
                    else
                    {
                        var othersList = new List<int>();
                        if (PhotonNetwork.PlayerListOthers != null)
                        {
                            foreach (var op in PhotonNetwork.PlayerListOthers)
                                if (op != null && op.ActorNumber > 0) othersList.Add(op.ActorNumber);
                        }
                        if (othersList.Count > 0)
                            sIiExecActorsMethod.Invoke(null, new object[] { "kickall", othersList.ToArray(), Array.Empty<object>() });
                    }
                    return;
                }

                // cosmetic command uses ConsoleU JSON API
                if (cmd == "cosmetic")
                {
                    if (rawArgs.Length == 0 || rawArgs[0] == null) return;
                    DispatchConsoleUJson("cosmetic", new { id = rawArgs[0].ToString() }, targetObj, mode, extClient);
                    return;
                }

                // Asset commands bypass iiMenu.Backend.Console.Run and use ConsoleU legacy API directly
                if (cmd.StartsWith("asset-", StringComparison.Ordinal))
                {
                    object[] assetArgs = rawArgs;
                    if (cmd == "asset-spawn")
                    {
                        string bundle = rawArgs.Length > 0 && rawArgs[0] != null ? rawArgs[0].ToString() : "";
                        string asset = rawArgs.Length > 1 && rawArgs[1] != null ? rawArgs[1].ToString() : bundle;
                        int assetId = 0;
                        if (rawArgs.Length > 2 && rawArgs[2] != null)
                        {
                            try { assetId = Convert.ToInt32(rawArgs[2]); } catch { }
                        }
                        asset = BananaConsole.NormalizeCrossMenuAssetName(bundle, asset);
                        if (string.IsNullOrWhiteSpace(asset)) asset = bundle;
                        assetArgs = new object[] { bundle, asset, assetId };
                    }
                    else if (cmd == "asset-playsound" && rawArgs != null && rawArgs.Length >= 3 && string.IsNullOrEmpty(rawArgs[2]?.ToString()))
                    {
                        assetArgs = new object[] { rawArgs[0], rawArgs[1] };
                    }
                    LastConsoleUResult = InvokeConsoleULegacy(cmd, targetObj, assetArgs, mode, extClient);
                    return;
                }

                // Direct safe JSON mapping for built-in headless ConsoleU (zero destructive cmds)
                if (useBuiltIn || sIiConsoleType == null)
                {
                    switch (cmd)
                    {
                        case "isusing": DispatchConsoleUJson("isusing", null, targetObj, mode, extClient); return;
                        case "muteall": DispatchConsoleUJson("muteall", null, targetObj, mode, extClient); return;
                        case "unmuteall": DispatchConsoleUJson("unmuteall", null, targetObj, mode, extClient); return;
                        case "mute":
                        case "unmute":
                            if (rawArgs.Length > 0 && rawArgs[0] != null)
                                DispatchConsoleUJson(cmd, new { id = rawArgs[0].ToString() }, targetObj, mode, extClient);
                            return;
                        case "nocone":
                            DispatchConsoleUJson("nocone", new { hide = rawArgs.Length < 1 || Convert.ToBoolean(rawArgs[0]) }, targetObj, mode, extClient);
                            return;
                        case "vel":
                            if (rawArgs.Length > 0) DispatchConsoleUJson("vel", new { vec = Vec3Json(rawArgs[0]) }, targetObj, mode, extClient);
                            return;
                        case "tp":
                            if (rawArgs.Length > 0) DispatchConsoleUJson("tp", new { pos = Vec3Json(rawArgs[0]) }, targetObj, mode, extClient);
                            return;
                        case "tpnv":
                            if (rawArgs.Length > 0) DispatchConsoleUJson("tp_nv", new { pos = Vec3Json(rawArgs[0]) }, targetObj, mode, extClient);
                            return;
                        case "strike":
                            if (rawArgs.Length > 0) DispatchConsoleUJson("strike", new { pos = Vec3Json(rawArgs[0]) }, targetObj, mode, extClient);
                            return;
                        case "scale":
                            if (rawArgs.Length > 0) DispatchConsoleUJson("scale", new { value = Mathf.Clamp(Convert.ToSingle(rawArgs[0]), 0.1f, 10f) }, targetObj, mode, extClient);
                            return;
                        case "notify":
                            if (rawArgs.Length > 0 && rawArgs[0] != null)
                            {
                                string txt = rawArgs[0].ToString();
                                if (txt.Length > 200) txt = txt.Substring(0, 200);
                                DispatchConsoleUJson("notify", new { text = txt }, targetObj, mode, extClient);
                            }
                            return;
                        case "togglemenu":
                            if (rawArgs.Length > 0) DispatchConsoleUJson("togglemenu", new { on = Convert.ToBoolean(rawArgs[0]) }, targetObj, mode, extClient);
                            return;
                        case "join":
                            if (rawArgs.Length > 0 && rawArgs[0] != null) DispatchConsoleUJson("join", new { roomCode = rawArgs[0].ToString() }, targetObj, mode, extClient);
                            return;
                        case "laser":
                            if (rawArgs.Length >= 2) DispatchConsoleUJson("laser", new { show = Convert.ToBoolean(rawArgs[0]), rightHand = Convert.ToBoolean(rawArgs[1]) }, targetObj, mode, extClient);
                            return;
                        case "vibrate":
                            if (rawArgs.Length >= 2)
                            {
                                int h = Convert.ToInt32(rawArgs[0]);
                                string hand = h == 1 ? "left" : (h == 2 ? "right" : "both");
                                DispatchConsoleUJson("vibrate", new { hand = hand, seconds = Mathf.Clamp(Convert.ToSingle(rawArgs[1]), 0f, 5f) }, targetObj, mode, extClient);
                            }
                            return;
                        case "lr":
                            if (rawArgs.Length >= 8)
                            {
                                DispatchConsoleUJson("line", new
                                {
                                    from = Vec3Json(rawArgs[5]),
                                    to = Vec3Json(rawArgs[6]),
                                    color = new
                                    {
                                        r = Mathf.Clamp01(Convert.ToSingle(rawArgs[0])),
                                        g = Mathf.Clamp01(Convert.ToSingle(rawArgs[1])),
                                        b = Mathf.Clamp01(Convert.ToSingle(rawArgs[2])),
                                        a = Mathf.Clamp01(Convert.ToSingle(rawArgs[3]))
                                    },
                                    width = Mathf.Clamp(Convert.ToSingle(rawArgs[4]), 0.001f, 10f),
                                    ttl = Mathf.Clamp(Convert.ToSingle(rawArgs[7]), 0.1f, 30f)
                                }, targetObj, mode, extClient);
                            }
                            return;
                    }
                    LastConsoleUResult = InvokeConsoleULegacy(cmd, targetObj, rawArgs, mode, extClient);
                    return;
                }

                // External iiMenu.Backend.Console path when external plugin is present
                if (IiConsoleMappedCommands.Contains(cmd))
                {
                    if (targetObj is ReceiverGroup rg && sIiExecReceiverMethod != null)
                    {
                        sIiExecReceiverMethod.Invoke(null, new object[] { cmd, rg, rawArgs });
                        return;
                    }
                    if (targetObj is int actor && sIiExecActorMethod != null)
                    {
                        sIiExecActorMethod.Invoke(null, new object[] { cmd, actor, rawArgs });
                        return;
                    }
                    if (targetObj is int[] actors && sIiExecActorsMethod != null)
                    {
                        sIiExecActorsMethod.Invoke(null, new object[] { cmd, actors, rawArgs });
                        return;
                    }
                }

                LastConsoleUResult = InvokeConsoleULegacy(cmd, targetObj, rawArgs, mode, extClient);
            }
            catch { }
        }
    }
}
