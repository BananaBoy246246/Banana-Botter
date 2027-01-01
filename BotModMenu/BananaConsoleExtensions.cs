using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Threading.Tasks;
using Photon.Pun;
using Photon.Realtime;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Video;

namespace YellowBotMenu
{
    public sealed partial class BananaConsole
    {

        // Video-Capable Assets, YouTube/Hulu Resolver & Synced Screen Controls

        public bool HasActiveVideoSession { get; private set; }
        public string ActiveVideoSourceLabel { get; private set; } = "";
        public string ActiveVideoRawInput { get; private set; } = "";
        public string ActiveVideoResolvedUrl { get; private set; } = "";
        public string ActiveVideoStatus { get; private set; } = "Idle";
        public bool ActiveVideoPaused { get; private set; }
        public bool ActiveVideoMuted { get; private set; }
        public bool ActiveVideoLoop { get; private set; } = true;
        public float ActiveVideoVolume { get; private set; } = 0.85f;
        public float ActiveVideoScale { get; private set; } = 1.0f;
        public bool ActiveVideoIsHeldItem { get; private set; }
        public string ActiveVideoTargetSpec { get; private set; } = "";

        private int videoResolveSeq;
        private RenderTexture heldVideoRt;
        private VideoPlayer heldVideoPlayer;
        private AudioSource heldVideoAudio;
        private GameObject heldVideoScreenQuad;

        public static bool IsVideoCapableHoldable(string bundleSpec)
        {
            if (string.IsNullOrWhiteSpace(bundleSpec)) return false;
            string s = bundleSpec.Trim();
            return string.Equals(s, "iphone", StringComparison.OrdinalIgnoreCase)
                || string.Equals(s, "consolehamburburassets:iPhone", StringComparison.OrdinalIgnoreCase)
                || string.Equals(s, "consolehamburburassets:samsungphone", StringComparison.OrdinalIgnoreCase)
                || string.Equals(s, "console.main1:VideoPlayer", StringComparison.OrdinalIgnoreCase)
                || string.Equals(s, "console.main1:MediaPlayer", StringComparison.OrdinalIgnoreCase)
                || string.Equals(s, "consolehamburburassets:TV", StringComparison.OrdinalIgnoreCase)
                || string.Equals(s, "netflix", StringComparison.OrdinalIgnoreCase);
        }

        public static string GetVideoPlayerChildPath(string bundleSpec)
        {
            if (string.IsNullOrWhiteSpace(bundleSpec)) return "";
            string s = bundleSpec.Trim().ToLowerInvariant();
            switch (s)
            {
                case "iphone": return "Model/Video";
                case "console.main1:videoplayer": return "Video";
                case "console.main1:mediaplayer": return "Media";
                case "consolehamburburassets:samsungphone":
                case "consolehamburburassets:iphone":
                case "consolehamburburassets:tv": return "VideoPlayer";
                default: return "";
            }
        }

        public VideoPlayer GetActiveVideoPlayer()
        {
            if (ActiveVideoIsHeldItem && heldVideoPlayer != null) return heldVideoPlayer;
            if (adminVideoPlayer != null) return adminVideoPlayer;
            if (heldVideoPlayer != null) return heldVideoPlayer;
            return null;
        }

        public void StartVideoSessionFromUrl(string targetSpec, string label, string rawInput, bool equipHeldItem)
        {
            string cleanInput = (rawInput ?? "").Trim();
            if (string.IsNullOrEmpty(cleanInput))
            {
                ShowToast("Enter a YouTube, Hulu, search query, or direct video URL.", 2.6f);
                return;
            }

            HasActiveVideoSession = true;
            ActiveVideoSourceLabel = string.IsNullOrWhiteSpace(label) ? (equipHeldItem ? "Phone / Screen" : "Cinema Screen") : label;
            ActiveVideoRawInput = cleanInput;
            ActiveVideoTargetSpec = targetSpec ?? "";
            ActiveVideoIsHeldItem = equipHeldItem;
            ActiveVideoPaused = false;
            ActiveVideoStatus = "Resolving URL...";

            if (equipHeldItem && !string.IsNullOrEmpty(targetSpec))
            {
                int idx = Array.FindIndex(AdminItemBundleNames, s => string.Equals(s, targetSpec, StringComparison.OrdinalIgnoreCase));
                if (idx > 0 && EquippedAdminItemIndex != idx)
                    EquipAdminHandItem(idx, AdminItemLeftHand);
            }

            int seq = ++videoResolveSeq;
            StartCoroutine(ResolveAndPlayVideoCoroutine(seq, targetSpec ?? "", cleanInput, equipHeldItem));
        }

        public void StartEdgeStreamSession(string targetSpec, string label, string normalizedUrl, bool equipHeldItem)
        {
            string cleanUrl = (normalizedUrl ?? "").Trim();
            if (string.IsNullOrEmpty(cleanUrl)) return;

            HasActiveVideoSession = true;
            ActiveVideoSourceLabel = string.IsNullOrWhiteSpace(label) ? (equipHeldItem ? "Phone / Screen" : "Cinema Screen") : label;
            ActiveVideoRawInput = cleanUrl;
            ActiveVideoResolvedUrl = cleanUrl;
            ActiveVideoTargetSpec = targetSpec ?? "";
            ActiveVideoIsHeldItem = equipHeldItem;
            ActiveVideoPaused = false;
            ActiveVideoStatus = "Streaming Edge";

            Texture2D liveTex = BananaEdgeStreamer.EnsureStreamTexture();

            if (equipHeldItem && !string.IsNullOrEmpty(targetSpec))
            {
                int idx = Array.FindIndex(AdminItemBundleNames, s => string.Equals(s, targetSpec, StringComparison.OrdinalIgnoreCase));
                if (idx > 0 && EquippedAdminItemIndex != idx)
                    EquipAdminHandItem(idx, AdminItemLeftHand);
                StartCoroutine(ApplyLiveTextureToHeldItemCoroutine(targetSpec, liveTex));
            }
            else
            {
                SpawnAdminEdgeStreamScreen(liveTex);
            }

            ShowToast($"Streaming Microsoft Edge to {ActiveVideoSourceLabel}", 2.6f);
        }

        private IEnumerator ApplyLiveTextureToHeldItemCoroutine(string targetSpec, Texture2D liveTex)
        {
            int localActor = PhotonNetwork.LocalPlayer != null ? PhotonNetwork.LocalPlayer.ActorNumber : 0;
            float deadline = Time.realtimeSinceStartup + 8f;
            AdminHandItemState state = null;
            while (Time.realtimeSinceStartup < deadline)
            {
                if (adminHandItems.TryGetValue(localActor, out state) && state?.Root != null &&
                    (string.IsNullOrEmpty(targetSpec) || string.Equals(state.AssetSpecKey, targetSpec, StringComparison.OrdinalIgnoreCase)))
                    break;
                yield return null;
            }

            if (state?.Root == null)
            {
                SpawnAdminEdgeStreamScreen(liveTex);
                yield break;
            }

            ClearHeldVideoLocal();

            string childPath = GetVideoPlayerChildPath(targetSpec);
            Transform vpTf = !string.IsNullOrEmpty(childPath) ? state.Root.transform.Find(childPath) : null;
            VideoPlayer vp = vpTf != null ? vpTf.GetComponent<VideoPlayer>() : state.Root.GetComponentInChildren<VideoPlayer>(true);

            Renderer targetRen = null;
            if (vp != null)
            {
                RenderTexture prevRt = vp.targetTexture;
                try { vp.Stop(); } catch { }
                vp.enabled = false;

                if (vp.targetMaterialRenderer != null)
                    targetRen = vp.targetMaterialRenderer;
                else if (vpTf != null)
                    targetRen = vpTf.GetComponent<Renderer>();
                else
                    targetRen = vp.GetComponent<Renderer>();

                if (targetRen == null && prevRt != null)
                {
                    var rens = state.Root.GetComponentsInChildren<Renderer>(true);
                    for (int i = 0; i < rens.Length; i++)
                    {
                        var r = rens[i];
                        if (r != null && r.sharedMaterial != null && r.sharedMaterial.mainTexture == prevRt)
                        {
                            targetRen = r;
                            break;
                        }
                    }
                }
            }

            if (targetRen == null && vpTf != null)
                targetRen = vpTf.GetComponent<Renderer>();

            Shader sh = Shader.Find("Universal Render Pipeline/Unlit") ?? Shader.Find("Unlit/Texture") ?? GetGuiShader();
            var mat = new Material(sh) { mainTexture = liveTex };
            if (mat.HasProperty("_BaseMap")) mat.SetTexture("_BaseMap", liveTex);
            if (mat.HasProperty("_MainTex")) mat.SetTexture("_MainTex", liveTex);
            if (mat.HasProperty("_Color")) mat.SetColor("_Color", Color.white);
            if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", Color.white);
            if (mat.HasProperty("_Cull")) mat.SetFloat("_Cull", 0f);

            if (targetRen != null)
            {
                targetRen.material = mat;
                targetRen.enabled = true;
            }
            else
            {
                var quad = GameObject.CreatePrimitive(PrimitiveType.Quad);
                var qCol = quad.GetComponent<Collider>();
                if (qCol != null) Destroy(qCol);
                quad.name = "YellowBotMenu_HeldVideoQuad";
                quad.transform.SetParent(state.Root.transform, false);
                quad.transform.localPosition = new Vector3(0f, 0.08f, 0.02f);
                quad.transform.localRotation = Quaternion.identity;
                quad.transform.localScale = new Vector3(0.45f, 0.26f, 1f);
                var qr = quad.GetComponent<Renderer>();
                if (qr != null) qr.material = mat;
                heldVideoScreenQuad = quad;
            }
        }

        private void SpawnAdminEdgeStreamScreen(Texture2D liveTex)
        {
            if (adminVideoScreen != null && adminVideoScreen.name == "YellowBotMenu_EdgeStreamScreen")
            {
                var existingQuad = adminVideoScreen.transform.Find("StreamQuad");
                var existingRen = existingQuad != null ? existingQuad.GetComponent<Renderer>() : null;
                if (existingRen != null && existingRen.material != null)
                {
                    existingRen.material.mainTexture = liveTex;
                    if (existingRen.material.HasProperty("_BaseMap")) existingRen.material.SetTexture("_BaseMap", liveTex);
                    if (existingRen.material.HasProperty("_MainTex")) existingRen.material.SetTexture("_MainTex", liveTex);
                }
                return;
            }

            Transform head = GorillaTagger.Instance?.headCollider?.transform ?? Camera.main?.transform;
            Vector3 fwd = head != null ? head.forward : Vector3.forward;
            fwd.y = 0f;
            if (fwd.sqrMagnitude < 0.001f) fwd = Vector3.forward;
            fwd.Normalize();
            Vector3 pos = (head != null ? head.position : Vector3.zero) + fwd * 2.2f + Vector3.up * 0.1f;
            Quaternion rot = Quaternion.LookRotation(fwd, Vector3.up);

            ClearAdminVideoLocal();
            var root = new GameObject("YellowBotMenu_EdgeStreamScreen");
            DontDestroyOnLoad(root);
            root.transform.position = pos;
            root.transform.rotation = rot;
            root.transform.localScale = Vector3.one * ActiveVideoScale;

            var back = GameObject.CreatePrimitive(PrimitiveType.Cube);
            var bCol = back.GetComponent<Collider>();
            if (bCol != null) Destroy(bCol);
            back.transform.SetParent(root.transform, false);
            back.transform.localPosition = new Vector3(0f, 0f, 0.025f);
            back.transform.localScale = new Vector3(2.26f, 1.30f, 0.03f);
            var br = back.GetComponent<Renderer>();
            if (br != null && GetGuiShader() != null)
            {
                br.material = new Material(GetGuiShader());
                br.material.color = new Color(0.06f, 0.06f, 0.08f, 1f);
            }

            var quad = GameObject.CreatePrimitive(PrimitiveType.Quad);
            var qCol = quad.GetComponent<Collider>();
            if (qCol != null) Destroy(qCol);
            quad.name = "StreamQuad";
            quad.transform.SetParent(root.transform, false);
            quad.transform.localPosition = Vector3.zero;
            quad.transform.localScale = new Vector3(2.2f, 1.24f, 1f);

            var qr = quad.GetComponent<Renderer>();
            if (qr != null)
            {
                Shader sh = Shader.Find("Universal Render Pipeline/Unlit") ?? Shader.Find("Unlit/Texture") ?? GetGuiShader();
                var mat = new Material(sh) { mainTexture = liveTex };
                if (mat.HasProperty("_BaseMap")) mat.SetTexture("_BaseMap", liveTex);
                if (mat.HasProperty("_MainTex")) mat.SetTexture("_MainTex", liveTex);
                if (mat.HasProperty("_Color")) mat.SetColor("_Color", Color.white);
                if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", Color.white);
                if (mat.HasProperty("_Cull")) mat.SetFloat("_Cull", 0f);
                qr.material = mat;
            }

            adminVideoScreen = root;
        }

        private static bool IsDirectMediaUrl(string input)
        {
            if (!input.StartsWith("http://", StringComparison.OrdinalIgnoreCase) &&
                !input.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
                return false;
            string low = input.ToLowerInvariant();
            if (low.Contains("youtube.com") || low.Contains("youtu.be") ||
                low.Contains("hulu.com") || low.Contains("twitch.tv") ||
                low.Contains("vimeo.com") || low.Contains("tiktok.com") ||
                low.Contains("twitter.com") || low.Contains("x.com") ||
                low.Contains("reddit.com") || low.Contains("instagram.com"))
                return false;
            return low.Contains(".mp4") || low.Contains(".webm") || low.Contains(".mov") ||
                   low.Contains(".m3u8") || low.Contains(".ogv") || low.Contains("googlevideo.com") ||
                   !low.Contains("www.");
        }

        private static string FindPythonExecutable()
        {
            string[] candidates =
            {
                Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), @"Python\bin\python.exe"),
                "python.exe",
                "python"
            };
            for (int i = 0; i < candidates.Length; i++)
            {
                string c = candidates[i];
                if (c.Contains("\\") && File.Exists(c)) return c;
            }
            return "python";
        }

        private IEnumerator ResolveAndPlayVideoCoroutine(int seq, string targetSpec, string rawInput, bool equipHeldItem)
        {
            string resolvedUrl = "";
            string errorMsg = "";

            if (IsDirectMediaUrl(rawInput))
            {
                resolvedUrl = rawInput;
            }
            else
            {
                bool isHttp = rawInput.StartsWith("http://", StringComparison.OrdinalIgnoreCase) ||
                              rawInput.StartsWith("https://", StringComparison.OrdinalIgnoreCase);
                string query = isHttp ? rawInput : ("ytsearch1:" + rawInput);
                string pythonExe = FindPythonExecutable();

                var resolveTask = Task.Run(() =>
                {
                    try
                    {
                        var psi = new ProcessStartInfo
                        {
                            FileName = pythonExe,
                            Arguments = $"-m yt_dlp -g --no-playlist --no-warnings -f \"best[ext=mp4][protocol^=http]/best[ext=mp4]/best\" \"{query.Replace("\"", "")}\"",
                            UseShellExecute = false,
                            CreateNoWindow = true,
                            RedirectStandardOutput = true,
                            RedirectStandardError = true,
                            StandardOutputEncoding = System.Text.Encoding.UTF8,
                            StandardErrorEncoding = System.Text.Encoding.UTF8
                        };
                        using var proc = Process.Start(psi);
                        if (proc == null) return ("", "Could not start python yt-dlp resolver.");
                        var outTask = proc.StandardOutput.ReadToEndAsync();
                        var errTask = proc.StandardError.ReadToEndAsync();
                        if (!proc.WaitForExit(15000))
                        {
                            try { proc.Kill(); } catch { }
                            return ("", "URL resolve timed out (15s).");
                        }
                        string stdout = outTask.Result ?? "";
                        string stderr = errTask.Result ?? "";
                        if (stderr.IndexOf("DRM", StringComparison.OrdinalIgnoreCase) >= 0 ||
                            rawInput.IndexOf("hulu.com", StringComparison.OrdinalIgnoreCase) >= 0 && string.IsNullOrWhiteSpace(stdout))
                        {
                            return ("", "Hulu episode is Widevine DRM-protected — try a YouTube link, trailer, or direct .mp4/.m3u8 URL.");
                        }
                        foreach (string line in stdout.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries))
                        {
                            string trimmed = line.Trim();
                            if (trimmed.StartsWith("http://", StringComparison.OrdinalIgnoreCase) ||
                                trimmed.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
                                return (trimmed, "");
                        }
                        string shortErr = string.IsNullOrWhiteSpace(stderr) ? "No playable stream URL returned." : stderr.Trim();
                        if (shortErr.Length > 140) shortErr = shortErr.Substring(0, 140);
                        return ("", shortErr);
                    }
                    catch (Exception ex)
                    {
                        return ("", ex.Message);
                    }
                });

                while (!resolveTask.IsCompleted)
                    yield return null;

                if (seq != videoResolveSeq) yield break;
                resolvedUrl = resolveTask.Result.Item1;
                errorMsg = resolveTask.Result.Item2;
            }

            if (seq != videoResolveSeq) yield break;

            if (string.IsNullOrEmpty(resolvedUrl))
            {
                bool isDrm = errorMsg.IndexOf("DRM", StringComparison.OrdinalIgnoreCase) >= 0;
                ActiveVideoStatus = isDrm ? "DRM Protected (use YouTube / MP4)" : "Resolve failed";
                ShowToast(errorMsg, 4.5f);
                yield break;
            }

            ActiveVideoResolvedUrl = resolvedUrl;
            ActiveVideoStatus = "Playing";
            ActiveVideoPaused = false;

            if (equipHeldItem)
            {
                ApplyVideoToLocalHeldItem(targetSpec, resolvedUrl);
                int localActor = PhotonNetwork.LocalPlayer != null ? PhotonNetwork.LocalPlayer.ActorNumber : 0;
                int heldAssetId = HeldItemStdAssetIdBase + (localActor % 9000);
                string childPath = GetVideoPlayerChildPath(targetSpec);
                if (IsLocalAdmin && PhotonNetwork.InRoom)
                {
                    object[] vidArgs = { heldAssetId, childPath, resolvedUrl };
                    if (ExternalConsoleBridge.DualLegacyCompatEnabled)
                        RaiseStandardConsoleEvent(BuildStandardPayload("asset-setvideo", vidArgs), new RaiseEventOptions { Receivers = ReceiverGroup.Others });
                    ExternalConsoleBridge.ForwardCommand("asset-setvideo", ReceiverGroup.Others, vidArgs);
                    ExecuteCommand("video-ctrl", ReceiverGroup.Others, "play-url", targetSpec, resolvedUrl, true);
                    FlushOutgoing();
                }
                ShowToast($"Playing on {ActiveVideoSourceLabel}", 2.6f);
            }
            else
            {
                SpawnAdminDirectUrlVideo(resolvedUrl);
                if (IsLocalAdmin && PhotonNetwork.InRoom)
                    ExecuteCommand("video-ctrl", ReceiverGroup.Others, "play-url", targetSpec, resolvedUrl, false);
            }
        }

        private void ClearHeldVideoLocal()
        {
            if (heldVideoPlayer != null)
            {
                try { heldVideoPlayer.Stop(); } catch { }
                heldVideoPlayer = null;
            }
            if (heldVideoAudio != null)
            {
                try { heldVideoAudio.Stop(); } catch { }
                heldVideoAudio = null;
            }
            if (heldVideoScreenQuad != null)
            {
                Destroy(heldVideoScreenQuad);
                heldVideoScreenQuad = null;
            }
            if (heldVideoRt != null)
            {
                try { heldVideoRt.Release(); } catch { }
                Destroy(heldVideoRt);
                heldVideoRt = null;
            }
        }

        private void ApplyVideoToLocalHeldItem(string targetSpec, string url)
        {
            StartCoroutine(ApplyVideoToHeldItemCoroutine(targetSpec, url));
        }

        private IEnumerator ApplyVideoToHeldItemCoroutine(string targetSpec, string url)
        {
            int localActor = PhotonNetwork.LocalPlayer != null ? PhotonNetwork.LocalPlayer.ActorNumber : 0;
            float deadline = Time.realtimeSinceStartup + 8f;
            AdminHandItemState state = null;
            while (Time.realtimeSinceStartup < deadline)
            {
                if (adminHandItems.TryGetValue(localActor, out state) && state?.Root != null &&
                    (string.IsNullOrEmpty(targetSpec) || string.Equals(state.AssetSpecKey, targetSpec, StringComparison.OrdinalIgnoreCase)))
                    break;
                yield return null;
            }
            if (state?.Root == null)
            {
                // Fallback to floating cinema screen if held bundle failed to spawn
                SpawnAdminDirectUrlVideo(url);
                yield break;
            }

            ClearHeldVideoLocal();

            string childPath = GetVideoPlayerChildPath(targetSpec);
            Transform vpTf = !string.IsNullOrEmpty(childPath) ? state.Root.transform.Find(childPath) : null;
            VideoPlayer vp = vpTf != null ? vpTf.GetComponent<VideoPlayer>() : state.Root.GetComponentInChildren<VideoPlayer>(true);

            var rt = new RenderTexture(1280, 720, 0);
            rt.Create();
            heldVideoRt = rt;

            var aud = state.Root.GetComponent<AudioSource>();
            if (aud == null) aud = state.Root.AddComponent<AudioSource>();
            aud.playOnAwake = false;
            aud.spatialBlend = 0.45f;
            aud.minDistance = 1.5f;
            aud.maxDistance = 28f;
            aud.volume = ActiveVideoMuted ? 0f : ActiveVideoVolume;
            aud.mute = ActiveVideoMuted;
            heldVideoAudio = aud;

            if (vp == null)
            {
                var quad = GameObject.CreatePrimitive(PrimitiveType.Quad);
                var qCol = quad.GetComponent<Collider>();
                if (qCol != null) Destroy(qCol);
                quad.name = "YellowBotMenu_HeldVideoQuad";
                quad.transform.SetParent(state.Root.transform, false);
                quad.transform.localPosition = new Vector3(0f, 0.08f, 0.02f);
                quad.transform.localRotation = Quaternion.identity;
                quad.transform.localScale = new Vector3(0.45f, 0.26f, 1f);
                heldVideoScreenQuad = quad;
                vp = quad.AddComponent<VideoPlayer>();
                vp.renderMode = VideoRenderMode.RenderTexture;
                vp.targetTexture = rt;
                var qr = quad.GetComponent<Renderer>();
                if (qr != null)
                {
                    Shader sh = Shader.Find("Universal Render Pipeline/Unlit") ?? Shader.Find("Unlit/Texture") ?? GetGuiShader();
                    var mat = new Material(sh) { mainTexture = rt };
                    if (mat.HasProperty("_BaseMap")) mat.SetTexture("_BaseMap", rt);
                    qr.material = mat;
                }
            }
            else if (vp.renderMode == VideoRenderMode.RenderTexture && vp.targetTexture == null)
            {
                vp.targetTexture = rt;
                var ren = vp.GetComponent<Renderer>();
                if (ren != null && ren.material != null)
                {
                    ren.material.mainTexture = rt;
                    if (ren.material.HasProperty("_BaseMap")) ren.material.SetTexture("_BaseMap", rt);
                }
            }

            vp.playOnAwake = false;
            vp.isLooping = ActiveVideoLoop;
            vp.source = VideoSource.Url;
            vp.url = url;
            vp.audioOutputMode = VideoAudioOutputMode.AudioSource;
            vp.EnableAudioTrack(0, true);
            vp.SetTargetAudioSource(0, aud);
            try { vp.Play(); } catch { }
            heldVideoPlayer = vp;
        }

        private void HandleVideoCtrlCommand(object[] args)
        {
            if (args == null || args.Length == 0) return;
            string op = args[0]?.ToString() ?? "";
            VideoPlayer vp = GetActiveVideoPlayer();
            switch (op)
            {
                case "play-url":
                    if (args.Length >= 4)
                    {
                        string spec = args[1]?.ToString() ?? "";
                        string url = args[2]?.ToString() ?? "";
                        bool held = ToBool(args[3], false);
                        ActiveVideoResolvedUrl = url;
                        ActiveVideoTargetSpec = spec;
                        ActiveVideoIsHeldItem = held;
                        ActiveVideoStatus = "Playing";
                        ActiveVideoPaused = false;
                        HasActiveVideoSession = true;
                        if (held && !string.IsNullOrEmpty(url))
                            ApplyVideoToLocalHeldItem(spec, url);
                    }
                    break;
                case "pause":
                    bool paused = args.Length >= 2 ? ToBool(args[1], !ActiveVideoPaused) : !ActiveVideoPaused;
                    ActiveVideoPaused = paused;
                    ActiveVideoStatus = paused ? "Paused" : "Playing";
                    if (vp != null) { try { if (paused) vp.Pause(); else vp.Play(); } catch { } }
                    break;
                case "seek":
                    if (vp != null && args.Length >= 2)
                    {
                        double sec = Math.Max(0.0, ToFloat(args[1], 0f));
                        try { vp.time = sec; } catch { }
                    }
                    break;
                case "volume":
                    if (args.Length >= 2)
                    {
                        ActiveVideoVolume = Mathf.Clamp01(ToFloat(args[1], 0.85f));
                        ApplyVideoVolumeLocal();
                    }
                    break;
                case "mute":
                    ActiveVideoMuted = args.Length >= 2 ? ToBool(args[1], !ActiveVideoMuted) : !ActiveVideoMuted;
                    ApplyVideoVolumeLocal();
                    break;
                case "loop":
                    ActiveVideoLoop = args.Length >= 2 ? ToBool(args[1], !ActiveVideoLoop) : !ActiveVideoLoop;
                    if (vp != null) vp.isLooping = ActiveVideoLoop;
                    break;
                case "scale":
                    if (args.Length >= 2)
                    {
                        ActiveVideoScale = Mathf.Clamp(ToFloat(args[1], 1f), 0.25f, 4.0f);
                        if (adminVideoScreen != null) adminVideoScreen.transform.localScale = Vector3.one * ActiveVideoScale;
                    }
                    break;
                case "stop":
                    ClearHeldVideoLocal();
                    ClearAdminVideoLocal();
                    HasActiveVideoSession = false;
                    ActiveVideoStatus = "Stopped";
                    break;
            }
        }

        private void ApplyVideoVolumeLocal()
        {
            float v = ActiveVideoMuted ? 0f : ActiveVideoVolume;
            if (heldVideoAudio != null) { heldVideoAudio.volume = v; heldVideoAudio.mute = ActiveVideoMuted; }
            if (adminVideoScreen != null)
            {
                var a = adminVideoScreen.GetComponent<AudioSource>();
                if (a != null) { a.volume = v; a.mute = ActiveVideoMuted; }
            }
        }

        public void VideoCtrlTogglePause()
        {
            bool next = !ActiveVideoPaused;
            if (IsLocalAdmin && PhotonNetwork.InRoom) ExecuteCommand("video-ctrl", ReceiverGroup.All, "pause", next);
            else HandleVideoCtrlCommand(new object[] { "pause", next });
        }

        public void VideoCtrlSeekDelta(double deltaSec)
        {
            var vp = GetActiveVideoPlayer();
            double target = Math.Max(0.0, (vp != null ? vp.time : 0.0) + deltaSec);
            if (IsLocalAdmin && PhotonNetwork.InRoom) ExecuteCommand("video-ctrl", ReceiverGroup.All, "seek", (float)target);
            else HandleVideoCtrlCommand(new object[] { "seek", (float)target });
        }

        public void VideoCtrlRestart()
        {
            if (IsLocalAdmin && PhotonNetwork.InRoom) ExecuteCommand("video-ctrl", ReceiverGroup.All, "seek", 0f);
            else HandleVideoCtrlCommand(new object[] { "seek", 0f });
        }

        public void VideoCtrlSetVolume(float vol)
        {
            float clamped = Mathf.Clamp01(vol);
            if (IsLocalAdmin && PhotonNetwork.InRoom) ExecuteCommand("video-ctrl", ReceiverGroup.All, "volume", clamped);
            else HandleVideoCtrlCommand(new object[] { "volume", clamped });
        }

        public void VideoCtrlToggleMute()
        {
            bool next = !ActiveVideoMuted;
            if (IsLocalAdmin && PhotonNetwork.InRoom) ExecuteCommand("video-ctrl", ReceiverGroup.All, "mute", next);
            else HandleVideoCtrlCommand(new object[] { "mute", next });
        }

        public void VideoCtrlToggleLoop()
        {
            bool next = !ActiveVideoLoop;
            if (IsLocalAdmin && PhotonNetwork.InRoom) ExecuteCommand("video-ctrl", ReceiverGroup.All, "loop", next);
            else HandleVideoCtrlCommand(new object[] { "loop", next });
        }

        public void VideoCtrlAdjustScale(float delta)
        {
            float next = Mathf.Clamp(ActiveVideoScale + delta, 0.25f, 4.0f);
            if (IsLocalAdmin && PhotonNetwork.InRoom) ExecuteCommand("video-ctrl", ReceiverGroup.All, "scale", next);
            else HandleVideoCtrlCommand(new object[] { "scale", next });
        }

        public void VideoCtrlMoveToMe()
        {
            if (adminVideoScreen == null) return;
            Transform head = GorillaTagger.Instance?.headCollider?.transform ?? Camera.main?.transform;
            if (head == null) return;
            Vector3 fwd = head.forward; fwd.y = 0f;
            if (fwd.sqrMagnitude < 0.001f) fwd = Vector3.forward;
            fwd.Normalize();
            adminVideoScreen.transform.position = head.position + fwd * 2.2f + Vector3.up * 0.1f;
            adminVideoScreen.transform.rotation = Quaternion.LookRotation(fwd, Vector3.up);
        }

        public void VideoCtrlStopAll()
        {
            BananaEdgeStreamer.StopStream(closeEdge: true);
            if (IsLocalAdmin && PhotonNetwork.InRoom)
            {
                ExecuteCommand("video-ctrl", ReceiverGroup.All, "stop");
                ClearAdminResourceVideo();
            }
            else
            {
                HandleVideoCtrlCommand(new object[] { "stop" });
            }
        }

        // Massive 14m Networked Christmas Tree Event

        private GameObject christmasTreeRoot;
        private Transform christmasStarTf;
        private readonly List<Renderer> christmasBulbRenderers = new List<Renderer>(64);
        private readonly List<Color> christmasBulbBaseColors = new List<Color>(64);
        private Vector3 lastChristmasTreePos;
        private Quaternion lastChristmasTreeRot = Quaternion.identity;
        private static AudioClip cachedJingleBellsClip;

        public bool IsChristmasTreeRunning => christmasTreeRoot != null;

        public void StartChristmasTreeEvent()
        {
            if (!IsLocalAdmin) return;
            Transform originTf = VRRig.LocalRig != null ? VRRig.LocalRig.transform : (GorillaTagger.Instance?.headCollider?.transform ?? Camera.main?.transform);
            Vector3 basePos = originTf != null ? originTf.position : Vector3.zero;
            int mask = ~0;
            try
            {
                if (GorillaLocomotion.GTPlayer.Instance != null)
                    mask = GorillaLocomotion.GTPlayer.Instance.locomotionEnabledLayers.value;
            }
            catch { }
            if (Physics.Raycast(basePos + Vector3.up * 1.5f, Vector3.down, out RaycastHit hit, 12f, mask))
                basePos = hit.point;
            Vector3 fwd = originTf != null ? originTf.forward : Vector3.forward;
            fwd.y = 0f;
            if (fwd.sqrMagnitude < 0.001f) fwd = Vector3.forward;
            Quaternion rot = Quaternion.LookRotation(fwd.normalized, Vector3.up);

            lastChristmasTreePos = basePos;
            lastChristmasTreeRot = rot;
            ExecuteCommand("christmas-tree", ReceiverGroup.All, "start", basePos, rot);
            FlushOutgoing();
            ShowToast("Massive 14m Christmas Tree summoned!", 3.0f);
        }

        public void StopChristmasTreeEvent()
        {
            if (!IsLocalAdmin) return;
            ExecuteCommand("christmas-tree", ReceiverGroup.All, "stop");
            FlushOutgoing();
            ShowToast("Christmas Tree removed.", 2.0f);
        }

        private void StopChristmasTreeLocal()
        {
            christmasBulbRenderers.Clear();
            christmasBulbBaseColors.Clear();
            christmasStarTf = null;
            if (christmasTreeRoot != null)
            {
                try
                {
                    var mfs = christmasTreeRoot.GetComponentsInChildren<MeshFilter>(true);
                    for (int i = 0; i < mfs.Length; i++)
                    {
                        var mf = mfs[i];
                        if (mf != null && mf.sharedMesh != null && mf.sharedMesh.name.StartsWith("BananaCone", StringComparison.Ordinal))
                            Destroy(mf.sharedMesh);
                    }
                    var rnds = christmasTreeRoot.GetComponentsInChildren<Renderer>(true);
                    for (int i = 0; i < rnds.Length; i++)
                    {
                        if (rnds[i] != null && rnds[i].material != null)
                            Destroy(rnds[i].material);
                    }
                }
                catch { }
                StopAndMuteHierarchyAudio(christmasTreeRoot);
                Destroy(christmasTreeRoot);
                christmasTreeRoot = null;
            }
        }

        private void TickChristmasTreeVisuals(float now)
        {
            if (christmasTreeRoot == null) return;
            if (christmasStarTf != null)
                christmasStarTf.Rotate(Vector3.up, 42f * Time.deltaTime, Space.World);
            int cnt = christmasBulbRenderers.Count;
            for (int i = 0; i < cnt; i++)
            {
                var r = christmasBulbRenderers[i];
                if (r == null || r.material == null) continue;
                float pulse = 0.55f + 0.45f * Mathf.Sin(now * 4.2f + i * 0.9f);
                Color c = christmasBulbBaseColors[i] * (0.6f + 0.9f * pulse);
                c.a = 1f;
                r.material.color = c;
                if (r.material.HasProperty("_BaseColor")) r.material.SetColor("_BaseColor", c);
                if (r.material.HasProperty("_EmissionColor")) r.material.SetColor("_EmissionColor", c * 1.4f);
            }
        }

        private static Mesh BuildConeMesh(float bottomRadius, float topRadius, float height, int segments)
        {
            var mesh = new Mesh { name = "ChristmasTierCone" };
            int vertCount = (segments + 1) * 2 + 2;
            var verts = new Vector3[vertCount];
            var uvs = new Vector2[vertCount];
            var tris = new List<int>(segments * 12);

            for (int i = 0; i <= segments; i++)
            {
                float u = i / (float)segments;
                float ang = u * Mathf.PI * 2f;
                float cx = Mathf.Cos(ang);
                float sz = Mathf.Sin(ang);
                verts[i] = new Vector3(cx * bottomRadius, 0f, sz * bottomRadius);
                uvs[i] = new Vector2(u, 0f);
                verts[segments + 1 + i] = new Vector3(cx * topRadius, height, sz * topRadius);
                uvs[segments + 1 + i] = new Vector2(u, 1f);
            }
            int botCenter = (segments + 1) * 2;
            int topCenter = botCenter + 1;
            verts[botCenter] = Vector3.zero; uvs[botCenter] = new Vector2(0.5f, 0.5f);
            verts[topCenter] = new Vector3(0f, height, 0f); uvs[topCenter] = new Vector2(0.5f, 0.5f);

            for (int i = 0; i < segments; i++)
            {
                int b0 = i, b1 = i + 1;
                int t0 = segments + 1 + i, t1 = segments + 1 + i + 1;
                tris.Add(b0); tris.Add(t0); tris.Add(b1);
                tris.Add(b1); tris.Add(t0); tris.Add(t1);
                tris.Add(botCenter); tris.Add(b0); tris.Add(b1);
                tris.Add(topCenter); tris.Add(t1); tris.Add(t0);
            }
            mesh.vertices = verts;
            mesh.uv = uvs;
            mesh.triangles = tris.ToArray();
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            return mesh;
        }

        private static Material MakeTreeMaterial(Color color, bool emissive = false)
        {
            Shader sh = Shader.Find("GorillaTag/UberShader") ?? Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Universal Render Pipeline/Unlit") ?? Shader.Find("Standard");
            var m = new Material(sh) { color = color };
            if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", color);
            if (emissive && m.HasProperty("_EmissionColor"))
            {
                m.EnableKeyword("_EMISSION");
                m.SetColor("_EmissionColor", color * 1.5f);
            }
            return m;
        }

        private static AudioClip GetOrBuildJingleBellsClip()
        {
            if (cachedJingleBellsClip != null) return cachedJingleBellsClip;
            const int sr = 22050;
            // E4=329.63, F#4=369.99, G4=392.00, A4=440, B4=493.88, C5=523.25, D5=587.33, E5=659.25, G5=783.99
            float[] freqs = { 659.25f, 659.25f, 659.25f, 0f, 659.25f, 659.25f, 659.25f, 0f, 659.25f, 783.99f, 523.25f, 587.33f, 659.25f, 0f, 698.46f, 698.46f, 698.46f, 698.46f, 698.46f, 659.25f, 659.25f, 659.25f, 659.25f, 587.33f, 587.33f, 659.25f, 587.33f, 783.99f };
            float[] beats = { 0.25f, 0.25f, 0.50f, 0.08f, 0.25f, 0.25f, 0.50f, 0.08f, 0.25f, 0.25f, 0.35f, 0.15f, 0.85f, 0.12f, 0.25f, 0.25f, 0.35f, 0.15f, 0.25f, 0.25f, 0.25f, 0.15f, 0.25f, 0.25f, 0.25f, 0.25f, 0.45f, 0.65f };
            float totalDur = 0f;
            for (int i = 0; i < beats.Length; i++) totalDur += beats[i];
            int totalSamples = Mathf.CeilToInt(totalDur * sr);
            float[] samples = new float[totalSamples];
            int cursor = 0;
            for (int i = 0; i < freqs.Length; i++)
            {
                int n = Mathf.Min(totalSamples - cursor, Mathf.CeilToInt(beats[i] * sr));
                float f = freqs[i];
                if (f > 0f)
                {
                    for (int s = 0; s < n; s++)
                    {
                        float t = s / (float)sr;
                        float env = Mathf.Exp(-t * 4.5f) * Mathf.Clamp01(t * 90f);
                        float chime = Mathf.Sin(2f * Mathf.PI * f * t) * 0.65f + Mathf.Sin(2f * Mathf.PI * f * 2f * t) * 0.22f + Mathf.Sin(2f * Mathf.PI * f * 3f * t) * 0.08f;
                        samples[cursor + s] += chime * env * 0.32f;
                    }
                }
                cursor += n;
            }
            var clip = AudioClip.Create("ProceduralJingleBells", totalSamples, 1, sr, false);
            clip.SetData(samples, 0);
            cachedJingleBellsClip = clip;
            return clip;
        }

        private void SpawnChristmasTreeLocal(Vector3 pos, Quaternion rot)
        {
            StopChristmasTreeLocal();
            lastChristmasTreePos = pos;
            lastChristmasTreeRot = rot;

            var root = new GameObject("YellowBotMenu_ChristmasTreeEvent");
            DontDestroyOnLoad(root);
            root.transform.SetPositionAndRotation(pos, rot);
            christmasTreeRoot = root;

            // Thick bark trunk (3.2m tall, 1.3m diameter)
            var trunk = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            var tCol = trunk.GetComponent<Collider>(); if (tCol != null) Destroy(tCol);
            trunk.transform.SetParent(root.transform, false);
            trunk.transform.localPosition = new Vector3(0f, 1.6f, 0f);
            trunk.transform.localScale = new Vector3(1.3f, 1.6f, 1.3f);
            trunk.GetComponent<Renderer>().material = MakeTreeMaterial(new Color(0.28f, 0.16f, 0.08f, 1f));

            // 7 overlapping lush pine tiers tapering 6.2m -> 1.1m up to ~14m height
            var snowMat = MakeTreeMaterial(new Color(0.92f, 0.96f, 1.0f, 1f));
            for (int t = 0; t < 7; t++)
            {
                float frac = t / 6f;
                float botR = Mathf.Lerp(6.2f, 1.25f, frac);
                float topR = Mathf.Lerp(3.3f, 0.12f, frac);
                float tierH = Mathf.Lerp(3.2f, 2.3f, frac);
                float yBase = 2.0f + t * 1.65f;

                var tierGo = new GameObject($"PineTier_{t}");
                tierGo.transform.SetParent(root.transform, false);
                tierGo.transform.localPosition = new Vector3(0f, yBase, 0f);
                var mf = tierGo.AddComponent<MeshFilter>();
                mf.sharedMesh = BuildConeMesh(botR, topR, tierH, 16);
                var mr = tierGo.AddComponent<MeshRenderer>();
                mr.material = MakeTreeMaterial(Color.Lerp(new Color(0.05f, 0.25f, 0.09f), new Color(0.08f, 0.36f, 0.12f), frac));

                var capGo = new GameObject($"SnowCap_{t}");
                capGo.transform.SetParent(root.transform, false);
                capGo.transform.localPosition = new Vector3(0f, yBase + tierH * 0.62f, 0f);
                capGo.AddComponent<MeshFilter>().sharedMesh = BuildConeMesh(Mathf.Lerp(botR, topR, 0.58f) * 1.02f, topR * 1.05f, tierH * 0.40f, 16);
                capGo.AddComponent<MeshRenderer>().material = snowMat;
            }

            // Rotating glowing golden star topper at y = 14.3m
            var starGo = new GameObject("ChristmasStarTopper");
            starGo.transform.SetParent(root.transform, false);
            starGo.transform.localPosition = new Vector3(0f, 14.3f, 0f);
            var goldMat = MakeTreeMaterial(new Color(1.0f, 0.85f, 0.18f, 1f), emissive: true);
            for (int p = 0; p < 2; p++)
            {
                var diamond = GameObject.CreatePrimitive(PrimitiveType.Cube);
                var dCol = diamond.GetComponent<Collider>(); if (dCol != null) Destroy(dCol);
                diamond.transform.SetParent(starGo.transform, false);
                diamond.transform.localScale = new Vector3(1.1f, 1.1f, 0.28f);
                diamond.transform.localRotation = Quaternion.Euler(0f, 0f, p * 45f);
                diamond.GetComponent<Renderer>().material = goldMat;
            }
            var starLight = starGo.AddComponent<Light>();
            starLight.type = LightType.Point;
            starLight.color = new Color(1.0f, 0.86f, 0.42f);
            starLight.range = 24f;
            starLight.intensity = 3.2f;
            starLight.shadows = LightShadows.None;
            christmasStarTf = starGo.transform;

            // 64 animated twinkling string light bulbs spiraling base -> apex
            Color[] bulbPalette =
            {
                new Color(1f, 0.18f, 0.18f), new Color(1f, 0.85f, 0.15f),
                new Color(0.18f, 0.9f, 1f), new Color(0.25f, 1f, 0.35f),
                new Color(1f, 0.4f, 0.85f)
            };
            for (int i = 0; i < 64; i++)
            {
                float u = i / 63f;
                float y = Mathf.Lerp(2.3f, 13.4f, u);
                float r = Mathf.Lerp(5.8f, 0.7f, u) * 0.92f;
                float ang = u * Mathf.PI * 12f;
                var bulb = GameObject.CreatePrimitive(PrimitiveType.Sphere);
                var bCol = bulb.GetComponent<Collider>(); if (bCol != null) Destroy(bCol);
                bulb.transform.SetParent(root.transform, false);
                bulb.transform.localPosition = new Vector3(Mathf.Cos(ang) * r, y, Mathf.Sin(ang) * r);
                bulb.transform.localScale = Vector3.one * 0.28f;
                var c = bulbPalette[i % bulbPalette.Length];
                var ren = bulb.GetComponent<Renderer>();
                ren.material = MakeTreeMaterial(c, emissive: true);
                christmasBulbRenderers.Add(ren);
                christmasBulbBaseColors.Add(c);
            }

            // 36 glossy metallic ornaments
            Color[] ornPalette =
            {
                new Color(0.92f, 0.12f, 0.15f), new Color(1.0f, 0.82f, 0.16f),
                new Color(0.15f, 0.78f, 1.0f), new Color(0.90f, 0.92f, 0.96f)
            };
            var ornMats = new Material[ornPalette.Length];
            for (int i = 0; i < ornPalette.Length; i++) ornMats[i] = MakeTreeMaterial(ornPalette[i]);
            for (int i = 0; i < 36; i++)
            {
                float u = (i + 0.5f) / 36f;
                float y = Mathf.Lerp(2.5f, 12.6f, u);
                float r = Mathf.Lerp(5.6f, 0.95f, u) * 0.94f;
                float ang = i * 2.39996f;
                var orn = GameObject.CreatePrimitive(PrimitiveType.Sphere);
                var oCol = orn.GetComponent<Collider>(); if (oCol != null) Destroy(oCol);
                orn.transform.SetParent(root.transform, false);
                orn.transform.localPosition = new Vector3(Mathf.Cos(ang) * r, y, Mathf.Sin(ang) * r);
                orn.transform.localScale = Vector3.one * 0.44f;
                orn.GetComponent<Renderer>().material = ornMats[i % ornMats.Length];
            }

            // 10 wrapped gift boxes with contrasting ribbons around trunk
            Color[] boxColors = { new Color(0.85f, 0.12f, 0.16f), new Color(0.12f, 0.45f, 0.85f), new Color(0.18f, 0.68f, 0.25f), new Color(0.95f, 0.72f, 0.15f), new Color(0.65f, 0.18f, 0.78f) };
            for (int i = 0; i < 10; i++)
            {
                float ang = (i / 10f) * Mathf.PI * 2f;
                float dist = (i % 2 == 0) ? 2.6f : 3.9f;
                float sx = 0.85f + (i % 3) * 0.22f;
                float sy = 0.65f + (i % 2) * 0.25f;
                float sz = 0.85f + ((i + 1) % 3) * 0.20f;
                var box = GameObject.CreatePrimitive(PrimitiveType.Cube);
                var bc = box.GetComponent<Collider>(); if (bc != null) Destroy(bc);
                box.transform.SetParent(root.transform, false);
                box.transform.localPosition = new Vector3(Mathf.Cos(ang) * dist, sy * 0.5f, Mathf.Sin(ang) * dist);
                box.transform.localRotation = Quaternion.Euler(0f, ang * Mathf.Rad2Deg + 18f, 0f);
                box.transform.localScale = new Vector3(sx, sy, sz);
                box.GetComponent<Renderer>().material = MakeTreeMaterial(boxColors[i % boxColors.Length]);

                var rib = GameObject.CreatePrimitive(PrimitiveType.Cube);
                var rc = rib.GetComponent<Collider>(); if (rc != null) Destroy(rc);
                rib.transform.SetParent(box.transform, false);
                rib.transform.localScale = new Vector3(1.04f, 1.04f, 0.18f);
                rib.GetComponent<Renderer>().material = goldMat;
            }

            // Falling snow ParticleSystem (200 soft white flakes in 8m radius)
            var snowGo = new GameObject("ChristmasSnow");
            snowGo.transform.SetParent(root.transform, false);
            snowGo.transform.localPosition = new Vector3(0f, 16f, 0f);
            var ps = snowGo.AddComponent<ParticleSystem>();
            var main = ps.main;
            main.loop = true;
            main.startLifetime = 6.5f;
            main.startSpeed = 1.6f;
            main.startSize = 0.14f;
            main.maxParticles = 200;
            main.startColor = Color.white;
            var em = ps.emission;
            em.rateOverTime = 34f;
            var sh = ps.shape;
            sh.shapeType = ParticleSystemShapeType.Circle;
            sh.radius = 8f;
            sh.rotation = new Vector3(90f, 0f, 0f);
            var psRen = snowGo.GetComponent<ParticleSystemRenderer>();
            if (psRen != null && Shader.Find("Sprites/Default") != null)
                psRen.material = new Material(Shader.Find("Sprites/Default")) { color = Color.white };

            // Festive Jingle Bells procedural AudioClip
            var aud = root.AddComponent<AudioSource>();
            aud.clip = GetOrBuildJingleBellsClip();
            aud.loop = true;
            aud.playOnAwake = false;
            aud.spatialBlend = 1.0f;
            aud.minDistance = 4f;
            aud.maxDistance = 45f;
            aud.volume = 0.55f;
            try { aud.Play(); } catch { }
        }

        // Networked Player Model Hooks (2-bone IK, Owner/Admin activated)

        private readonly Dictionary<int, string> activePlayerModels = new Dictionary<int, string>();
        public int ActivePlayerModelCount => activePlayerModels.Count;

        public string GetActivePlayerModelId(int actorNr)
        {
            return activePlayerModels.TryGetValue(actorNr, out string id) ? id : "";
        }

        public void SetPlayerModelForActor(int targetActor, string modelId, bool enabled)
        {
            if (!IsLocalAdmin || targetActor <= 0) return;
            ExecuteCommand("playermodel", ReceiverGroup.All, targetActor, modelId ?? "", enabled);
            FlushOutgoing();
        }

        public void SetPlayerModelSelf(string modelId, bool enabled = true)
        {
            int localActor = PhotonNetwork.LocalPlayer != null ? PhotonNetwork.LocalPlayer.ActorNumber : 0;
            if (localActor <= 0)
            {
                ApplyNetworkPlayerModelLocal(-999, modelId, enabled);
                return;
            }
            SetPlayerModelForActor(localActor, modelId, enabled);
        }

        public void SetPlayerModelAll(string modelId)
        {
            if (!IsLocalAdmin) return;
            if (!PhotonNetwork.InRoom)
            {
                SetPlayerModelSelf(modelId, true);
                return;
            }
            var players = PhotonNetwork.PlayerList;
            if (players == null) return;
            for (int i = 0; i < players.Length; i++)
            {
                var p = players[i];
                if (p != null)
                    ExecuteCommand("playermodel", ReceiverGroup.All, p.ActorNumber, modelId ?? "", true);
            }
            FlushOutgoing();
        }

        public void ClearAllPlayerModels()
        {
            if (!IsLocalAdmin) return;
            var actors = new List<int>(activePlayerModels.Keys);
            for (int i = 0; i < actors.Count; i++)
                ExecuteCommand("playermodel", ReceiverGroup.All, actors[i], "", false);
            ClearAllPlayerModelsLocal();
            FlushOutgoing();
        }

        private void ApplyNetworkPlayerModelLocal(int targetActor, string modelId, bool enabled)
        {
            if (!enabled || string.IsNullOrWhiteSpace(modelId))
            {
                activePlayerModels.Remove(targetActor);
                BananaPlayerModel.RemoveFromActor(targetActor);
                return;
            }
            activePlayerModels[targetActor] = modelId;
            int localActor = PhotonNetwork.LocalPlayer != null ? PhotonNetwork.LocalPlayer.ActorNumber : -999;
            bool isLocal = targetActor == localActor || targetActor == -999;
            VRRig rig = isLocal ? (VRRig.LocalRig ?? GorillaTagger.Instance?.offlineVRRig) : FindRigByActor(targetActor);
            if (rig != null)
                StartCoroutine(BananaPlayerModel.ApplyModelToRigCoroutine(targetActor, rig, modelId, isLocal, msg => ShowToast(msg, 2.8f)));
        }

        private void ClearAllPlayerModelsLocal()
        {
            activePlayerModels.Clear();
            BananaPlayerModel.ClearAll();
        }
    }
}
