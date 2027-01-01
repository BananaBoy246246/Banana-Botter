using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Text;
using UnityEngine;
using UnityEngine.UI;

namespace YellowBotMenu
{
    public static class BananaPlayerModel
    {
        public sealed class ModelEntry
        {
            public string Id;
            public string Label;
            public bool IsBuiltIn;
            public string ResourceOrFile;
        }

        public static bool HideLocalHeadInFirstPerson = true;
        public static bool SyncGorillaAppearance = true;
        public static int TargetMode = 0; // 0 = Self, 1 = Selected Target, 2 = All Menu Users
        public static readonly string[] TargetModeLabels = { "Self (Admin)", "Selected Target", "All Players in Lobby" };

        private static readonly List<ModelEntry> catalog = new List<ModelEntry>
        {
            // 4 Built-in embedded 8-bone BMPM models from source.blend rigs
            new ModelEntry { Id = "builtin:buff_gorilla", Label = "Buff Gorilla (Built-In)", IsBuiltIn = true, ResourceOrFile = "YellowBotMenu.Resources.Models.buff_gorilla.bmpm" },
            new ModelEntry { Id = "builtin:monkus", Label = "Monkus (Built-In)", IsBuiltIn = true, ResourceOrFile = "YellowBotMenu.Resources.Models.monkus.bmpm" },
            new ModelEntry { Id = "builtin:penguin_paradise", Label = "Penguin Paradise (Built-In)", IsBuiltIn = true, ResourceOrFile = "YellowBotMenu.Resources.Models.penguin_paradise.bmpm" },
            new ModelEntry { Id = "builtin:yeeps", Label = "Yeeps Hide & Seek (Built-In)", IsBuiltIn = true, ResourceOrFile = "YellowBotMenu.Resources.Models.yeeps.bmpm" },

            // 19 Built-in embedded 2-bone IK.gtmodel presets
            new ModelEntry { Id = "gt:Amogus.gtmodel", Label = "Amogus (.gtmodel)", IsBuiltIn = true, ResourceOrFile = "YellowBotMenu.Resources.Models.gtmodels.Amogus.gtmodel" },
            new ModelEntry { Id = "gt:Babbling Baboon.gtmodel", Label = "Babbling Baboon (.gtmodel)", IsBuiltIn = true, ResourceOrFile = "YellowBotMenu.Resources.Models.gtmodels.Babbling Baboon.gtmodel" },
            new ModelEntry { Id = "gt:Beautifulboy.gtmodel", Label = "Beautifulboy (.gtmodel)", IsBuiltIn = true, ResourceOrFile = "YellowBotMenu.Resources.Models.gtmodels.Beautifulboy.gtmodel" },
            new ModelEntry { Id = "gt:Buff Gorilla.gtmodel", Label = "Buff Gorilla (.gtmodel)", IsBuiltIn = true, ResourceOrFile = "YellowBotMenu.Resources.Models.gtmodels.Buff Gorilla.gtmodel" },
            new ModelEntry { Id = "gt:Golden Tamarin Monkey.gtmodel", Label = "Golden Tamarin (.gtmodel)", IsBuiltIn = true, ResourceOrFile = "YellowBotMenu.Resources.Models.gtmodels.Golden Tamarin Monkey.gtmodel" },
            new ModelEntry { Id = "gt:Grimace.gtmodel", Label = "Grimace (.gtmodel)", IsBuiltIn = true, ResourceOrFile = "YellowBotMenu.Resources.Models.gtmodels.Grimace.gtmodel" },
            new ModelEntry { Id = "gt:HazmatGorilla.gtmodel", Label = "Hazmat Gorilla (.gtmodel)", IsBuiltIn = true, ResourceOrFile = "YellowBotMenu.Resources.Models.gtmodels.HazmatGorilla.gtmodel" },
            new ModelEntry { Id = "gt:Kyle The Robot.gtmodel", Label = "Kyle The Robot (.gtmodel)", IsBuiltIn = true, ResourceOrFile = "YellowBotMenu.Resources.Models.gtmodels.Kyle The Robot.gtmodel" },
            new ModelEntry { Id = "gt:Lar Gibbon.gtmodel", Label = "Lar Gibbon (.gtmodel)", IsBuiltIn = true, ResourceOrFile = "YellowBotMenu.Resources.Models.gtmodels.Lar Gibbon.gtmodel" },
            new ModelEntry { Id = "gt:Lucy.gtmodel", Label = "Lucy (.gtmodel)", IsBuiltIn = true, ResourceOrFile = "YellowBotMenu.Resources.Models.gtmodels.Lucy.gtmodel" },
            new ModelEntry { Id = "gt:RobotMonke.gtmodel", Label = "Robot Monke (.gtmodel)", IsBuiltIn = true, ResourceOrFile = "YellowBotMenu.Resources.Models.gtmodels.RobotMonke.gtmodel" },
            new ModelEntry { Id = "gt:Siamang Gibbon.gtmodel", Label = "Siamang Gibbon (.gtmodel)", IsBuiltIn = true, ResourceOrFile = "YellowBotMenu.Resources.Models.gtmodels.Siamang Gibbon.gtmodel" },
            new ModelEntry { Id = "gt:Skeleton.gtmodel", Label = "Skeleton (.gtmodel)", IsBuiltIn = true, ResourceOrFile = "YellowBotMenu.Resources.Models.gtmodels.Skeleton.gtmodel" },
            new ModelEntry { Id = "gt:The Ape.gtmodel", Label = "The Ape (.gtmodel)", IsBuiltIn = true, ResourceOrFile = "YellowBotMenu.Resources.Models.gtmodels.The Ape.gtmodel" },
            new ModelEntry { Id = "gt:The Chimp.gtmodel", Label = "The Chimp (.gtmodel)", IsBuiltIn = true, ResourceOrFile = "YellowBotMenu.Resources.Models.gtmodels.The Chimp.gtmodel" },
            new ModelEntry { Id = "gt:Toon Gorilla.gtmodel", Label = "Toon Gorilla (.gtmodel)", IsBuiltIn = true, ResourceOrFile = "YellowBotMenu.Resources.Models.gtmodels.Toon Gorilla.gtmodel" },
            new ModelEntry { Id = "gt:WhiteCheekGibbon.gtmodel", Label = "White Cheek Gibbon (.gtmodel)", IsBuiltIn = true, ResourceOrFile = "YellowBotMenu.Resources.Models.gtmodels.WhiteCheekGibbon.gtmodel" },
            new ModelEntry { Id = "gt:WhiteGibbon.gtmodel", Label = "White Gibbon (.gtmodel)", IsBuiltIn = true, ResourceOrFile = "YellowBotMenu.Resources.Models.gtmodels.WhiteGibbon.gtmodel" },
            new ModelEntry { Id = "gt:character stump.gtmodel", Label = "Character Stump (.gtmodel)", IsBuiltIn = true, ResourceOrFile = "YellowBotMenu.Resources.Models.gtmodels.character stump.gtmodel" }
        };

        public static IReadOnlyList<ModelEntry> Catalog => catalog;

        private sealed class AppliedInstance
        {
            public int ActorNr;
            public string ModelId;
            public VRRig Rig;
            public bool IsLocal;
            public GameObject Root;
            public Transform HeadBone;
            public Vector3 HeadOrigScale = Vector3.one;
            public List<GameObject> CleanupObjects = new List<GameObject>(8);
            public List<Renderer> HiddenRigRenderers = new List<Renderer>(6);
            public List<Material> ColorMaterials = new List<Material>(4);
            public List<Renderer> ModelRenderers = new List<Renderer>(4);
            public RigSyncHelper SyncHelper;

            // Built-in BMPM 8-bone zero-stretch driving references
            public bool IsBuiltInRig;
            public Transform BuiltInBodyRoot;
            public Transform BuiltInHead;
            public Transform BuiltInUpperL, BuiltInForearmL, BuiltInHandL;
            public Transform BuiltInUpperR, BuiltInForearmR, BuiltInHandR;
            public Vector3 RestDirUpperL, RestDirForearmL;
            public Vector3 RestDirUpperR, RestDirForearmR;
            public Transform GtBodyRig, GtHeadTarget;
            public Transform GtUpperL, GtForearmL, GtHandL;
            public Transform GtUpperR, GtForearmR, GtHandR;
        }

        private static readonly Dictionary<int, AppliedInstance> activeInstances = new Dictionary<int, AppliedInstance>();
        private static readonly Dictionary<int, int> actorApplyGen = new Dictionary<int, int>();
        private static readonly Dictionary<string, AssetBundle> gtBundleCache = new Dictionary<string, AssetBundle>(StringComparer.OrdinalIgnoreCase);

        private static Shader cachedUberShader;
        private static Shader GetStereoShader()
        {
            if (cachedUberShader != null) return cachedUberShader;
            cachedUberShader = Shader.Find("GorillaTag/UberShader")
                ?? Shader.Find("Universal Render Pipeline/Lit")
                ?? Shader.Find("Universal Render Pipeline/Unlit")
                ?? Shader.Find("Standard");
            return cachedUberShader;
        }

        public static Material ConvertToStereoMaterial(Material oldMat, Color? overrideColor = null)
        {
            Shader sh = GetStereoShader();
            var newMat = new Material(sh);
            if (oldMat != null)
            {
                newMat.name = oldMat.name;
                string colProp = "_Color";
                string texProp = "_MainTex";
                if (oldMat.shader != null &&
                    (oldMat.shader.name == "Custom/playermodel_new" || oldMat.shader.name == "Custom/playermodel"))
                {
                    texProp = "_texture";
                }
                if (oldMat.HasProperty(colProp))
                {
                    Color c = oldMat.GetColor(colProp);
                    newMat.color = c;
                    if (newMat.HasProperty("_BaseColor")) newMat.SetColor("_BaseColor", c);
                }
                else if (oldMat.HasProperty("_BaseColor"))
                {
                    Color c = oldMat.GetColor("_BaseColor");
                    newMat.color = c;
                    if (newMat.HasProperty("_BaseColor")) newMat.SetColor("_BaseColor", c);
                }
                Texture tex = oldMat.HasProperty(texProp)
                    ? oldMat.GetTexture(texProp)
                    : (oldMat.HasProperty("_BaseMap") ? oldMat.GetTexture("_BaseMap") : null);
                if (tex != null)
                {
                    newMat.mainTexture = tex;
                    if (newMat.HasProperty("_BaseMap")) newMat.SetTexture("_BaseMap", tex);
                    newMat.EnableKeyword("_USE_TEXTURE");
                }
            }
            if (overrideColor.HasValue)
            {
                newMat.color = overrideColor.Value;
                if (newMat.HasProperty("_BaseColor")) newMat.SetColor("_BaseColor", overrideColor.Value);
            }
            // Double-sided so thin/flipped shells never disappear in either VR eye.
            if (newMat.HasProperty("_Cull"))
                newMat.SetFloat("_Cull", 0f);
            return newMat;
        }

        private static string GetPlayerModelsDir()
        {
            try
            {
                string dir = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "BananaBotMenu", "PlayerModels");
                if (!Directory.Exists(dir)) Directory.CreateDirectory(dir);
                return dir;
            }
            catch
            {
                return "";
            }
        }

        public static void RemoveFromActor(int actorNr)
        {
            actorApplyGen.TryGetValue(actorNr, out int g);
            actorApplyGen[actorNr] = g + 1;
            if (!activeInstances.TryGetValue(actorNr, out var inst) || inst == null)
                return;
            activeInstances.Remove(actorNr);
            RestoreInstance(inst);
        }

        public static void ClearAll()
        {
            var keys = new List<int>(activeInstances.Keys);
            for (int i = 0; i < keys.Count; i++)
                RemoveFromActor(keys[i]);
            foreach (var kv in gtBundleCache)
            {
                try { if (kv.Value != null) kv.Value.Unload(true); } catch { }
            }
            gtBundleCache.Clear();
        }

        private static void RestoreInstance(AppliedInstance inst)
        {
            try
            {
                if (inst.SyncHelper != null)
                    UnityEngine.Object.Destroy(inst.SyncHelper);
                for (int i = 0; i < inst.HiddenRigRenderers.Count; i++)
                {
                    var r = inst.HiddenRigRenderers[i];
                    if (r != null) r.forceRenderingOff = false;
                }
                for (int i = 0; i < inst.CleanupObjects.Count; i++)
                {
                    var go = inst.CleanupObjects[i];
                    if (go != null) UnityEngine.Object.Destroy(go);
                }
                if (inst.Root != null)
                    UnityEngine.Object.Destroy(inst.Root);
            }
            catch { }
        }

        private static ModelEntry FindEntry(string modelId)
        {
            for (int i = 0; i < catalog.Count; i++)
            {
                if (string.Equals(catalog[i].Id, modelId, StringComparison.OrdinalIgnoreCase))
                    return catalog[i];
            }
            return null;
        }

        public static IEnumerator ApplyModelToRigCoroutine(int actorNr, VRRig rig, string modelId, bool isLocal, Action<string> toast = null)
        {
            if (rig == null || string.IsNullOrWhiteSpace(modelId)) yield break;
            RemoveFromActor(actorNr);
            int myGen = actorApplyGen.TryGetValue(actorNr, out int curG) ? curG : 0;

            ModelEntry entry = FindEntry(modelId);

            if (modelId.StartsWith("builtin:", StringComparison.OrdinalIgnoreCase))
            {
                if (entry == null) yield break;
                byte[] bytes = LoadEmbeddedBytes(entry.ResourceOrFile);
                if (bytes == null || bytes.Length < 16)
                {
                    toast?.Invoke($"Missing embedded model: {entry.Label}");
                    yield break;
                }
                var inst = BuildBuiltInModelOnRig(actorNr, rig, modelId, isLocal, bytes);
                if (inst != null)
                {
                    activeInstances[actorNr] = inst;
                    toast?.Invoke($"Applied {entry.Label}");
                }
                yield break;
            }

            if (modelId.StartsWith("gt:", StringComparison.OrdinalIgnoreCase))
            {
                string fileName = modelId.Substring(3).Trim();
                string cacheKey = entry != null ? entry.ResourceOrFile : fileName;
                AssetBundle bundle = null;
                if (!gtBundleCache.TryGetValue(cacheKey, out bundle) || bundle == null)
                {
                    // Always prefer built-in embedded resource (instant, works offline)
                    if (entry != null && !string.IsNullOrEmpty(entry.ResourceOrFile))
                    {
                        byte[] embBytes = LoadEmbeddedBytes(entry.ResourceOrFile);
                        if (embBytes != null && embBytes.Length >= 1024)
                        {
                            bundle = AssetBundle.LoadFromMemory(embBytes);
                        }
                    }

                    // Fallback to external custom.gtmodel dropped in BananaBotMenu/PlayerModels/
                    if (bundle == null)
                    {
                        string dir = GetPlayerModelsDir();
                        string localPath = !string.IsNullOrEmpty(dir) ? Path.Combine(dir, fileName) : "";
                        if (!string.IsNullOrEmpty(localPath) && File.Exists(localPath))
                        {
                            var fileReq = AssetBundle.LoadFromFileAsync(localPath);
                            yield return fileReq;
                            bundle = fileReq.assetBundle;
                            if (actorApplyGen.TryGetValue(actorNr, out int postGen) && postGen != myGen)
                                yield break;
                        }
                    }

                    if (bundle != null) gtBundleCache[cacheKey] = bundle;
                }

                if (bundle == null || rig == null)
                {
                    toast?.Invoke($"Missing model bundle: {fileName}");
                    yield break;
                }

                var inst = BuildGtModelOnRig(actorNr, rig, modelId, isLocal, bundle);
                if (inst != null)
                {
                    activeInstances[actorNr] = inst;
                    toast?.Invoke($"Applied {Path.GetFileNameWithoutExtension(fileName)}");
                }
            }
        }

        private static byte[] LoadEmbeddedBytes(string resourceName)
        {
            var asm = Assembly.GetExecutingAssembly();
            using var s = asm.GetManifestResourceStream(resourceName);
            if (s == null) return null;
            using var ms = new MemoryStream();
            s.CopyTo(ms);
            return ms.ToArray();
        }

        private static void HideGorillaRig(VRRig rig, bool isLocal, List<Renderer> hidden)
        {
            void HideSingle(VRRig r)
            {
                if (r == null) return;
                void HideRen(Renderer ren)
                {
                    if (ren != null && !ren.forceRenderingOff)
                    {
                        ren.forceRenderingOff = true;
                        hidden.Add(ren);
                    }
                }
                if (r.mainSkin != null) HideRen(r.mainSkin);
                var face = r.transform.Find("rig/body/head/gorillaface");
                if (face != null) HideRen(face.GetComponent<Renderer>());
                var chest = r.transform.Find("rig/body/gorillachest");
                if (chest != null) HideRen(chest.GetComponent<Renderer>());
            }

            HideSingle(rig);
            if (isLocal)
            {
                var off = GorillaTagger.Instance != null ? GorillaTagger.Instance.offlineVRRig : null;
                if (off != null && off != rig) HideSingle(off);
            }
        }

        private static void ResolveRigTargets(
            VRRig rig,
            out Transform bodyRig,
            out Transform headTarget,
            out Transform upperL,
            out Transform forearmL,
            out Transform handL,
            out Transform upperR,
            out Transform forearmR,
            out Transform handR)
        {
            bodyRig = rig.transform.Find("rig/body") ?? rig.transform.Find("rig/body_pivot") ?? rig.transform;
            headTarget = rig.transform.Find("rig/body/head") ?? (rig.headMesh != null ? rig.headMesh.transform : bodyRig);
            upperL = rig.transform.Find("rig/body/shoulder.L/upper_arm.L");
            forearmL = rig.transform.Find("rig/body/shoulder.L/upper_arm.L/forearm.L");
            handL = rig.transform.Find("rig/body/shoulder.L/upper_arm.L/forearm.L/hand.L") ?? rig.leftHandTransform ?? bodyRig;
            upperR = rig.transform.Find("rig/body/shoulder.R/upper_arm.R");
            forearmR = rig.transform.Find("rig/body/shoulder.R/upper_arm.R/forearm.R");
            handR = rig.transform.Find("rig/body/shoulder.R/upper_arm.R/forearm.R/hand.R") ?? rig.rightHandTransform ?? bodyRig;
        }

        private static AppliedInstance BuildBuiltInModelOnRig(int actorNr, VRRig rig, string modelId, bool isLocal, byte[] bytes)
        {
            using var ms = new MemoryStream(bytes);
            using var br = new BinaryReader(ms);

            string magic = Encoding.ASCII.GetString(br.ReadBytes(4));
            if (magic != "BMPM") return null;
            uint version = br.ReadUInt32();
            if (version != 1) return null;

            uint boneCount = br.ReadUInt32();
            int[] canon = new int[10];
            for (int i = 0; i < 10; i++) canon[i] = br.ReadInt32();

            var boneNames = new string[boneCount];
            var boneParents = new int[boneCount];
            var boneLocalPos = new Vector3[boneCount];
            for (int i = 0; i < boneCount; i++)
            {
                ushort nameLen = br.ReadUInt16();
                boneNames[i] = Encoding.UTF8.GetString(br.ReadBytes(nameLen));
                boneParents[i] = br.ReadInt32();
                boneLocalPos[i] = new Vector3(br.ReadSingle(), br.ReadSingle(), br.ReadSingle());
            }

            uint texCount = br.ReadUInt32();
            var textures = new Texture2D[texCount];
            for (int i = 0; i < texCount; i++)
            {
                br.ReadUInt16(); // width
                br.ReadUInt16(); // height
                uint pngLen = br.ReadUInt32();
                byte[] png = br.ReadBytes((int)pngLen);
                var tex = new Texture2D(2, 2, TextureFormat.RGBA32, false);
                tex.LoadImage(png);
                textures[i] = tex;
            }

            bool allowColorTint = string.Equals(modelId, "builtin:buff_gorilla", StringComparison.OrdinalIgnoreCase);
            uint matCount = br.ReadUInt32();
            var mats = new Material[matCount];
            var colorMats = new List<Material>(2);
            Shader sh = GetStereoShader();
            for (int i = 0; i < matCount; i++)
            {
                Color c = new Color(br.ReadSingle(), br.ReadSingle(), br.ReadSingle(), br.ReadSingle());
                int ti = br.ReadInt32();
                var m = new Material(sh) { color = c };
                if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", c);
                if (ti >= 0 && ti < textures.Length && textures[ti] != null)
                {
                    m.mainTexture = textures[ti];
                    if (m.HasProperty("_BaseMap")) m.SetTexture("_BaseMap", textures[ti]);
                    m.EnableKeyword("_USE_TEXTURE");
                }
                if (m.HasProperty("_Cull")) m.SetFloat("_Cull", 0f);
                mats[i] = m;
                if (allowColorTint && i == 0) colorMats.Add(m);
            }

            uint vertCount = br.ReadUInt32();
            var verts = new Vector3[vertCount];
            for (int i = 0; i < vertCount; i++) verts[i] = new Vector3(br.ReadSingle(), br.ReadSingle(), br.ReadSingle());
            var norms = new Vector3[vertCount];
            for (int i = 0; i < vertCount; i++) norms[i] = new Vector3(br.ReadSingle(), br.ReadSingle(), br.ReadSingle());
            var uvs = new Vector2[vertCount];
            for (int i = 0; i < vertCount; i++) uvs[i] = new Vector2(br.ReadSingle(), br.ReadSingle());

            var bWeights = new BoneWeight[vertCount];
            var biTmp = new int[vertCount * 4];
            for (int i = 0; i < biTmp.Length; i++) biTmp[i] = br.ReadInt32();
            for (int i = 0; i < vertCount; i++)
            {
                int b = i * 4;
                bWeights[i] = new BoneWeight
                {
                    boneIndex0 = Mathf.Clamp(biTmp[b + 0], 0, (int)boneCount - 1),
                    boneIndex1 = Mathf.Clamp(biTmp[b + 1], 0, (int)boneCount - 1),
                    boneIndex2 = Mathf.Clamp(biTmp[b + 2], 0, (int)boneCount - 1),
                    boneIndex3 = Mathf.Clamp(biTmp[b + 3], 0, (int)boneCount - 1),
                    weight0 = br.ReadSingle(),
                    weight1 = br.ReadSingle(),
                    weight2 = br.ReadSingle(),
                    weight3 = br.ReadSingle()
                };
            }

            uint subCount = br.ReadUInt32();
            var mesh = new Mesh { name = modelId, subMeshCount = (int)subCount };
            mesh.vertices = verts;
            mesh.normals = norms;
            mesh.uv = uvs;
            mesh.boneWeights = bWeights;

            var assignedMats = new Material[subCount];
            for (int s = 0; s < subCount; s++)
            {
                int mi = br.ReadInt32();
                uint tc = br.ReadUInt32();
                int[] tris = new int[tc];
                for (int k = 0; k < tc; k++) tris[k] = br.ReadInt32();
                mesh.SetTriangles(tris, s);
                assignedMats[s] = (mi >= 0 && mi < mats.Length) ? mats[mi] : mats[0];
            }

            ResolveRigTargets(rig, out Transform bodyRig, out Transform headTarget,
                out Transform gtUpperL, out Transform gtForearmL, out Transform gtHandL,
                out Transform gtUpperR, out Transform gtForearmR, out Transform gtHandR);

            var root = new GameObject($"YellowBotMenu_PlayerModel_{actorNr}");
            root.layer = 0;
            root.transform.SetParent(bodyRig, false);
            root.transform.localPosition = Vector3.zero;
            root.transform.localRotation = Quaternion.identity;
            root.transform.localScale = Vector3.one;

            var boneTfs = new Transform[boneCount];
            for (int i = 0; i < boneCount; i++)
            {
                var bg = new GameObject(boneNames[i]);
                bg.layer = 0;
                boneTfs[i] = bg.transform;
            }
            for (int i = 0; i < boneCount; i++)
            {
                int p = boneParents[i];
                boneTfs[i].SetParent((p >= 0 && p < boneCount) ? boneTfs[p] : root.transform, false);
                boneTfs[i].localPosition = boneLocalPos[i];
                boneTfs[i].localRotation = Quaternion.identity;
            }

            var bindPoses = new Matrix4x4[boneCount];
            for (int i = 0; i < boneCount; i++)
                bindPoses[i] = boneTfs[i].worldToLocalMatrix * root.transform.localToWorldMatrix;
            mesh.bindposes = bindPoses;
            mesh.RecalculateBounds();

            var smrGo = new GameObject("BodyMesh");
            smrGo.layer = 0;
            smrGo.transform.SetParent(root.transform, false);
            var smr = smrGo.AddComponent<SkinnedMeshRenderer>();
            smr.sharedMesh = mesh;
            smr.bones = boneTfs;
            smr.rootBone = (canon[0] >= 0 && canon[0] < boneCount) ? boneTfs[canon[0]] : (boneCount > 0 ? boneTfs[0] : root.transform);
            smr.materials = assignedMats;
            smr.updateWhenOffscreen = true;

            Transform GetBone(int slot) => (slot >= 0 && slot < boneCount) ? boneTfs[slot] : null;
            Transform bHead = GetBone(canon[1]);
            Transform bUpperL = GetBone(canon[3]);
            Transform bForearmL = GetBone(canon[4]);
            Transform bHandL = GetBone(canon[5]);
            Transform bUpperR = GetBone(canon[7]);
            Transform bForearmR = GetBone(canon[8]);
            Transform bHandR = GetBone(canon[9]);

            // Keep ALL 8 bones connected under root (zero detaching, zero stretching!).
            var applied = new AppliedInstance
            {
                ActorNr = actorNr,
                ModelId = modelId,
                Rig = rig,
                IsLocal = isLocal,
                Root = root,
                HeadBone = bHead,
                HeadOrigScale = bHead != null ? bHead.localScale : Vector3.one,
                ColorMaterials = colorMats,
                ModelRenderers = new List<Renderer> { smr },
                IsBuiltInRig = true,
                BuiltInBodyRoot = root.transform,
                BuiltInHead = bHead,
                BuiltInUpperL = bUpperL,
                BuiltInForearmL = bForearmL,
                BuiltInHandL = bHandL,
                BuiltInUpperR = bUpperR,
                BuiltInForearmR = bForearmR,
                BuiltInHandR = bHandR,
                RestDirUpperL = bForearmL != null ? bForearmL.localPosition.normalized : Vector3.left,
                RestDirForearmL = bHandL != null ? bHandL.localPosition.normalized : Vector3.left,
                RestDirUpperR = bForearmR != null ? bForearmR.localPosition.normalized : Vector3.right,
                RestDirForearmR = bHandR != null ? bHandR.localPosition.normalized : Vector3.right,
                GtBodyRig = bodyRig,
                GtHeadTarget = headTarget,
                GtUpperL = gtUpperL,
                GtForearmL = gtForearmL,
                GtHandL = gtHandL,
                GtUpperR = gtUpperR,
                GtForearmR = gtForearmR,
                GtHandR = gtHandR
            };

            HideGorillaRig(rig, isLocal, applied.HiddenRigRenderers);
            var helper = root.AddComponent<RigSyncHelper>();
            helper.Init(applied);
            applied.SyncHelper = helper;
            return applied;
        }

        private static bool NamesMatch(string matName, string targetName)
        {
            if (string.IsNullOrEmpty(matName) || string.IsNullOrEmpty(targetName)) return false;
            if (string.Equals(matName, targetName, StringComparison.OrdinalIgnoreCase)) return true;
            string a = matName.Replace(" (Instance)", "").Trim();
            string b = targetName.Replace(" (Instance)", "").Trim();
            return string.Equals(a, b, StringComparison.OrdinalIgnoreCase);
        }

        private static AppliedInstance BuildGtModelOnRig(int actorNr, VRRig rig, string modelId, bool isLocal, AssetBundle bundle)
        {
            GameObject prefab = bundle.LoadAsset<GameObject>("playermodel.ParentObject");
            if (prefab == null) return null;

            ResolveRigTargets(rig, out Transform bodyRig, out Transform headTarget,
                out _, out _, out Transform handL,
                out _, out _, out Transform handR);

            var parentAsset = UnityEngine.Object.Instantiate(prefab);
            parentAsset.name = $"YellowBotMenu_GTModel_{actorNr}";
            var txtComp = parentAsset.GetComponent<Text>();
            string[] info = txtComp != null && !string.IsNullOrEmpty(txtComp.text) ? txtComp.text.Split('$') : Array.Empty<string>();
            if (txtComp != null) txtComp.enabled = false;

            bool customColors = info.Length >= 3 ? (bool.TryParse(info[2], out bool cc) && cc) : true;
            string colorMatName = info.Length > 4 ? info[4] : "";
            bool isV3Scale100 = info.Length == 7;

            // Convert all materials to double-sided GorillaTag/UberShader so BOTH VR eyes render identically
            var smrs = parentAsset.GetComponentsInChildren<SkinnedMeshRenderer>(true);
            var colorMats = new List<Material>(4);
            var modelRens = new List<Renderer>(smrs.Length);
            for (int i = 0; i < smrs.Length; i++)
            {
                var smr = smrs[i];
                if (smr == null) continue;
                smr.gameObject.layer = 0;
                smr.updateWhenOffscreen = true;
                var orig = smr.materials;
                var conv = new Material[orig.Length];
                for (int m = 0; m < orig.Length; m++)
                {
                    conv[m] = ConvertToStereoMaterial(orig[m]);
                    if (customColors)
                    {
                        if (info.Length <= 4)
                        {
                            if (m == 0) colorMats.Add(conv[m]);
                        }
                        else if (!string.IsNullOrEmpty(colorMatName) && NamesMatch(conv[m].name, colorMatName))
                        {
                            colorMats.Add(conv[m]);
                        }
                    }
                }
                smr.materials = conv;
                modelRens.Add(smr);
            }

            Transform FindDeep(Transform root, string targetName)
            {
                if (root == null) return null;
                if (string.Equals(root.name, targetName, StringComparison.OrdinalIgnoreCase)) return root;
                for (int i = 0; i < root.childCount; i++)
                {
                    var r = FindDeep(root.GetChild(i), targetName);
                    if (r != null) return r;
                }
                return null;
            }

            Transform torso = FindDeep(parentAsset.transform, "playermodel.torso");
            Transform head = FindDeep(parentAsset.transform, "playermodel.head");
            Transform boneHandL = FindDeep(parentAsset.transform, "playermodel.lefthand");
            Transform boneHandR = FindDeep(parentAsset.transform, "playermodel.righthand");

            var applied = new AppliedInstance
            {
                ActorNr = actorNr,
                ModelId = modelId,
                Rig = rig,
                IsLocal = isLocal,
                Root = parentAsset,
                HeadBone = head,
                HeadOrigScale = head != null ? head.localScale : Vector3.one,
                ColorMaterials = colorMats,
                ModelRenderers = modelRens
            };

            // Parent torso onto bodyRig first and apply V3 100x scale BEFORE measuring IK bone lengths!
            if (torso != null)
            {
                torso.SetParent(bodyRig, false);
                torso.localPosition = Vector3.zero;
                torso.localRotation = Quaternion.identity;
                if (isV3Scale100) torso.localScale = Vector3.one * 100f;
                applied.CleanupObjects.Add(torso.gameObject);
            }

            // Wire exact 2-bone IK offsetL/R, poleL/R, lefthandpos/righthandpos, boneHandL/R (+20/-20 Z), and FastIKFabric
            var offsetL = new GameObject($"PM_GT_OffsetL_{actorNr}");
            offsetL.transform.SetParent(handL, false);
            offsetL.transform.localPosition = Vector3.zero;
            offsetL.transform.localRotation = Quaternion.identity;
            applied.CleanupObjects.Add(offsetL);

            var offsetR = new GameObject($"PM_GT_OffsetR_{actorNr}");
            offsetR.transform.SetParent(handR, false);
            offsetR.transform.localPosition = Vector3.zero;
            offsetR.transform.localRotation = Quaternion.identity;
            applied.CleanupObjects.Add(offsetR);

            Transform poleParent = torso != null ? torso : parentAsset.transform;
            var poleL = new GameObject($"PM_GT_PoleL_{actorNr}");
            poleL.transform.SetParent(poleParent, false);
            poleL.transform.localPosition = new Vector3(-5f, -5f, -10f);
            applied.CleanupObjects.Add(poleL);

            var poleR = new GameObject($"PM_GT_PoleR_{actorNr}");
            poleR.transform.SetParent(poleParent, false);
            poleR.transform.localPosition = new Vector3(5f, -5f, -10f);
            applied.CleanupObjects.Add(poleR);

            if (boneHandL != null && boneHandL.parent != null && boneHandL.parent.parent != null)
            {
                var lefthandpos = new GameObject($"PM_GT_HandPosL_{actorNr}");
                lefthandpos.transform.SetParent(boneHandL.parent, false);
                lefthandpos.transform.SetPositionAndRotation(boneHandL.position, boneHandL.rotation);

                boneHandL.SetPositionAndRotation(handL.position, handL.rotation);
                Vector3 eL = boneHandL.localRotation.eulerAngles;
                boneHandL.localRotation = Quaternion.Euler(eL.x, eL.y, eL.z + 20f);
                boneHandL.SetParent(handL, true);
                applied.CleanupObjects.Add(boneHandL.gameObject);

                var ikL = lefthandpos.AddComponent<FastIKFabric>();
                ikL.ConfigureAndInit(offsetL.transform, poleL.transform, 2, 10);
            }

            if (boneHandR != null && boneHandR.parent != null && boneHandR.parent.parent != null)
            {
                var righthandpos = new GameObject($"PM_GT_HandPosR_{actorNr}");
                righthandpos.transform.SetParent(boneHandR.parent, false);
                righthandpos.transform.SetPositionAndRotation(boneHandR.position, boneHandR.rotation);

                boneHandR.SetPositionAndRotation(handR.position, handR.rotation);
                Vector3 eR = boneHandR.localRotation.eulerAngles;
                boneHandR.localRotation = Quaternion.Euler(eR.x, eR.y, eR.z - 20f);
                boneHandR.SetParent(handR, true);
                applied.CleanupObjects.Add(boneHandR.gameObject);

                var ikR = righthandpos.AddComponent<FastIKFabric>();
                ikR.ConfigureAndInit(offsetR.transform, poleR.transform, 2, 10);
            }

            // Head parenting AssignModel
            if (head != null)
            {
                head.SetParent(headTarget, true);
                head.localPosition = Vector3.zero;
                head.localRotation = Quaternion.Euler(-8f, 0f, 0f);
                if (isV3Scale100) head.localScale = Vector3.one * 100f;
                applied.HeadOrigScale = head.localScale;
                applied.CleanupObjects.Add(head.gameObject);
            }

            HideGorillaRig(rig, isLocal, applied.HiddenRigRenderers);
            var helper = parentAsset.AddComponent<RigSyncHelper>();
            helper.Init(applied);
            applied.SyncHelper = helper;
            return applied;
        }

        private sealed class RigSyncHelper : MonoBehaviour
        {
            private AppliedInstance inst;
            private Color lastColor = new Color(-1f, -1f, -1f, -1f);

            public void Init(AppliedInstance instance) { inst = instance; }

            private static void AlignSegment(Transform bone, Transform child, Vector3 restLocalDir, Vector3 desiredWorldDir)
            {
                if (bone == null || child == null || desiredWorldDir.sqrMagnitude < 1e-6f) return;
                Quaternion parentRot = bone.parent != null ? bone.parent.rotation : Quaternion.identity;
                Vector3 restWorldDir = parentRot * restLocalDir;
                if (restWorldDir.sqrMagnitude < 1e-6f) return;
                bone.rotation = Quaternion.FromToRotation(restWorldDir, desiredWorldDir) * parentRot;
            }

            private void LateUpdate()
            {
                if (inst == null || inst.Rig == null) return;

                // Zero-stretch segment-aligned bone driving for built-in 8-bone BMPM models
                if (inst.IsBuiltInRig)
                {
                    if (inst.BuiltInHead != null && inst.GtHeadTarget != null)
                    {
                        inst.BuiltInHead.rotation = inst.GtHeadTarget.rotation;
                    }
                    if (inst.GtUpperL != null && inst.GtForearmL != null)
                    {
                        AlignSegment(inst.BuiltInUpperL, inst.BuiltInForearmL, inst.RestDirUpperL, inst.GtForearmL.position - inst.GtUpperL.position);
                    }
                    if (inst.GtForearmL != null && inst.GtHandL != null)
                    {
                        AlignSegment(inst.BuiltInForearmL, inst.BuiltInHandL, inst.RestDirForearmL, inst.GtHandL.position - inst.GtForearmL.position);
                    }
                    if (inst.GtUpperR != null && inst.GtForearmR != null)
                    {
                        AlignSegment(inst.BuiltInUpperR, inst.BuiltInForearmR, inst.RestDirUpperR, inst.GtForearmR.position - inst.GtUpperR.position);
                    }
                    if (inst.GtForearmR != null && inst.GtHandR != null)
                    {
                        AlignSegment(inst.BuiltInForearmR, inst.BuiltInHandR, inst.RestDirForearmR, inst.GtHandR.position - inst.GtForearmR.position);
                    }
                }

                // Local 1st-person head scale guard: hides ONLY own head inside camera while keeping body/arms visible in BOTH VR eyes!
                if (inst.HeadBone != null)
                {
                    bool hideHead = inst.IsLocal && HideLocalHeadInFirstPerson && Camera.main != null &&
                                    Vector3.Distance(Camera.main.transform.position, inst.HeadBone.position) < 0.22f;
                    inst.HeadBone.localScale = hideHead ? new Vector3(0.001f, 0.001f, 0.001f) : inst.HeadOrigScale;
                }

                if (SyncGorillaAppearance && inst.ColorMaterials.Count > 0)
                {
                    Color c = inst.Rig.playerColor;
                    if (Mathf.Abs(c.r - lastColor.r) > 0.02f || Mathf.Abs(c.g - lastColor.g) > 0.02f || Mathf.Abs(c.b - lastColor.b) > 0.02f)
                    {
                        lastColor = c;
                        for (int i = 0; i < inst.ColorMaterials.Count; i++)
                        {
                            var m = inst.ColorMaterials[i];
                            if (m == null) continue;
                            m.color = c;
                            if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", c);
                        }
                    }
                }
            }
        }

        /// <summary>
        /// Exact 2-bone FABRIK IK solver custom implementation,
        /// with explicit ConfigureAndInit so Awake never initializes before Target/Pole are wired.
        /// </summary>
        public sealed class FastIKFabric : MonoBehaviour
        {
            public int ChainLength = 2;
            public Transform Target;
            public Transform Pole;
            public int Iterations = 10;
            public float Delta = 0.001f;
            [Range(0f, 1f)] public float SnapBackStrength = 1f;

            private float[] BonesLength;
            private float CompleteLength;
            private Transform[] Bones;
            private Vector3[] Positions;
            private Vector3[] StartDirectionSucc;
            private Quaternion[] StartRotationBone;
            private Quaternion StartRotationTarget;
            private Transform Root;
            private bool initialized;

            public void ConfigureAndInit(Transform target, Transform pole, int chainLength = 2, int iterations = 10)
            {
                Target = target;
                Pole = pole;
                ChainLength = chainLength;
                Iterations = iterations;
                Init();
            }

            private void Init()
            {
                initialized = false;
                if (Target == null || ChainLength <= 0) return;

                Bones = new Transform[ChainLength + 1];
                Positions = new Vector3[ChainLength + 1];
                BonesLength = new float[ChainLength];
                StartDirectionSucc = new Vector3[ChainLength + 1];
                StartRotationBone = new Quaternion[ChainLength + 1];

                Root = transform;
                for (int i = 0; i <= ChainLength; i++)
                {
                    if (Root == null) return;
                    Root = Root.parent;
                }
                if (Root == null) return;

                StartRotationTarget = GetRotationRootSpace(Target);

                Transform current = transform;
                CompleteLength = 0f;
                for (int i = Bones.Length - 1; i >= 0; i--)
                {
                    Bones[i] = current;
                    StartRotationBone[i] = GetRotationRootSpace(current);

                    if (i == Bones.Length - 1)
                    {
                        StartDirectionSucc[i] = GetPositionRootSpace(Target) - GetPositionRootSpace(current);
                    }
                    else
                    {
                        StartDirectionSucc[i] = GetPositionRootSpace(Bones[i + 1]) - GetPositionRootSpace(current);
                        BonesLength[i] = StartDirectionSucc[i].magnitude;
                        CompleteLength += BonesLength[i];
                    }
                    current = current.parent;
                }

                initialized = CompleteLength > 1e-5f;
            }

            private void LateUpdate()
            {
                if (!initialized || Target == null || Root == null || Bones == null || Bones[0] == null)
                    return;

                for (int i = 0; i < Bones.Length; i++)
                    Positions[i] = GetPositionRootSpace(Bones[i]);

                Vector3 targetPosition = GetPositionRootSpace(Target);
                Quaternion targetRotation = GetRotationRootSpace(Target);

                if ((targetPosition - GetPositionRootSpace(Bones[0])).sqrMagnitude >= CompleteLength * CompleteLength)
                {
                    Vector3 direction = (targetPosition - Positions[0]).normalized;
                    for (int i = 1; i < Positions.Length; i++)
                        Positions[i] = Positions[i - 1] + direction * BonesLength[i - 1];
                }
                else
                {
                    for (int i = 0; i < Positions.Length - 1; i++)
                        Positions[i + 1] = Vector3.Lerp(Positions[i + 1], Positions[i] + StartDirectionSucc[i], SnapBackStrength);

                    for (int iteration = 0; iteration < Iterations; iteration++)
                    {
                        for (int i = Positions.Length - 1; i > 0; i--)
                        {
                            if (i == Positions.Length - 1)
                                Positions[i] = targetPosition;
                            else
                                Positions[i] = Positions[i + 1] + (Positions[i] - Positions[i + 1]).normalized * BonesLength[i];
                        }

                        for (int i = 1; i < Positions.Length; i++)
                            Positions[i] = Positions[i - 1] + (Positions[i] - Positions[i - 1]).normalized * BonesLength[i - 1];

                        if ((Positions[Positions.Length - 1] - targetPosition).sqrMagnitude < Delta * Delta)
                            break;
                    }
                }

                if (Pole != null)
                {
                    Vector3 polePosition = GetPositionRootSpace(Pole);
                    for (int i = 1; i < Positions.Length - 1; i++)
                    {
                        var plane = new Plane(Positions[i + 1] - Positions[i - 1], Positions[i - 1]);
                        Vector3 projectedPole = plane.ClosestPointOnPlane(polePosition);
                        Vector3 projectedBone = plane.ClosestPointOnPlane(Positions[i]);
                        float angle = Vector3.SignedAngle(projectedBone - Positions[i - 1], projectedPole - Positions[i - 1], plane.normal);
                        Positions[i] = Quaternion.AngleAxis(angle, plane.normal) * (Positions[i] - Positions[i - 1]) + Positions[i - 1];
                    }
                }

                for (int i = 0; i < Positions.Length; i++)
                {
                    if (i == Positions.Length - 1)
                        SetRotationRootSpace(Bones[i], Quaternion.Inverse(targetRotation) * StartRotationTarget * Quaternion.Inverse(StartRotationBone[i]));
                    else
                        SetRotationRootSpace(Bones[i], Quaternion.FromToRotation(StartDirectionSucc[i], Positions[i + 1] - Positions[i]) * Quaternion.Inverse(StartRotationBone[i]));
                    SetPositionRootSpace(Bones[i], Positions[i]);
                }
            }

            private Vector3 GetPositionRootSpace(Transform current)
            {
                if (Root == null) return current.position;
                return Quaternion.Inverse(Root.rotation) * (current.position - Root.position);
            }

            private void SetPositionRootSpace(Transform current, Vector3 position)
            {
                if (Root == null) current.position = position;
                else current.position = Root.rotation * position + Root.position;
            }

            private Quaternion GetRotationRootSpace(Transform current)
            {
                // Exact 2-bone IK formula: inverse(after) * before
                if (Root == null) return current.rotation;
                return Quaternion.Inverse(current.rotation) * Root.rotation;
            }

            private void SetRotationRootSpace(Transform current, Quaternion rotation)
            {
                if (Root == null) current.rotation = rotation;
                else current.rotation = Root.rotation * rotation;
            }
        }
    }
}
