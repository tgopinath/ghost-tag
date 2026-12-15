using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using GhostTag.Characters;
using GhostTag.Gameplay;
using GhostTag.UI;
using Unity.AI.Navigation;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using Object = UnityEngine.Object;

namespace GhostTag.EditorTools
{
    /// <summary>
    /// Rebuilds Ghost Tag's generated content, idempotently: player settings and physics layers, materials,
    /// character prefabs (human + ghost look in one), audio bank, the Moonlit Manor scene (from Kenney Furniture and
    /// Graveyard kits on a 2.2 m grid) with its NavMesh, and the title scene.
    /// Menu: Ghost Tag/Rebuild Everything.  Batch: -executeMethod GhostTag.EditorTools.ProjectSetup.ApplyBatch
    /// </summary>
    public static class ProjectSetup
    {
        public const string ArenaScene = "Assets/Scenes/GameMaps/Manor.unity";
        public const string MenuScene = "Assets/Scenes/Menu.unity";
        const string Mat = "Assets/Art/Materials";
        const string Vfx = "Assets/Art/VFX";
        const string PChar = "Assets/Prefabs/Characters";
        const string Furn = KenneyDecor.Root + "/FurnitureKit";
        const string Grave = KenneyDecor.Root + "/GraveyardKit";

        public const float C = 2.2f;          // grid cell (m); Kenney furniture pieces are 1 unit -> scaled by C
        const float WallH = 1.3f;             // wall height scale: cut-away "dollhouse" walls (~1.7 m)
        public const float Up = 2.6f;         // upstairs wing floor height

        [MenuItem("Ghost Tag/Rebuild Everything")]
        public static void Apply()
        {
            ApplyPlayerSettings();
            AssetDatabase.Refresh();
            var mats = BuildMaterials();
            BuildFighterPrefabs(mats);
            BuildAudioBank();
            BuildManor(mats);
            AssetDatabase.SaveAssets();
            Debug.Log("[GT] Setup complete.");
        }

        public static void ApplyBatch()
        {
            try { Apply(); EditorApplication.Exit(0); }
            catch (Exception e) { Debug.LogException(e); EditorApplication.Exit(1); }
        }

        // ---------------------------------------------------------------- settings
        static void ApplyPlayerSettings()
        {
            SetLayers();
            PlayerSettings.companyName = "BANIANTREEE";
            PlayerSettings.productName = "Ghost Tag";
            PlayerSettings.SetApplicationIdentifier(NamedBuildTarget.Android, "com.baniantreee.ghosttag");
            PlayerSettings.SetScriptingBackend(NamedBuildTarget.Android, ScriptingImplementation.IL2CPP);
            PlayerSettings.Android.targetArchitectures = AndroidArchitecture.ARM64;
            PlayerSettings.Android.forceInternetPermission = true; // online play (Photon Fusion)
            PlayerSettings.runInBackground = true;                 // keep the host ticking if its screen dims
            PlayerSettings.Android.minSdkVersion = AndroidSdkVersions.AndroidApiLevel26;
            PlayerSettings.defaultInterfaceOrientation = UIOrientation.AutoRotation;
            PlayerSettings.allowedAutorotateToPortrait = false;
            PlayerSettings.allowedAutorotateToPortraitUpsideDown = false;
            PlayerSettings.allowedAutorotateToLandscapeLeft = true;
            PlayerSettings.allowedAutorotateToLandscapeRight = true;
            PlayerSettings.bundleVersion = "0.1.0";
            PlayerSettings.Android.bundleVersionCode = 1;
            EditorUserBuildSettings.androidBuildSubtarget = MobileTextureSubtarget.ASTC;
        }

        /// <summary>User layers: Human 8, Ghost 9, GhostWall 10 (ghost-only passages block humans only).</summary>
        static void SetLayers()
        {
            var tm = new SerializedObject(AssetDatabase.LoadAllAssetsAtPath("ProjectSettings/TagManager.asset")[0]);
            var layers = tm.FindProperty("layers");
            layers.GetArrayElementAtIndex(Fighter.HumanLayer).stringValue = "Human";
            layers.GetArrayElementAtIndex(Fighter.GhostLayer).stringValue = "Ghost";
            layers.GetArrayElementAtIndex(Fighter.GhostWallLayer).stringValue = "GhostWall";
            tm.ApplyModifiedProperties();
            Physics.IgnoreLayerCollision(Fighter.GhostLayer, Fighter.GhostWallLayer, true);
        }

        // ---------------------------------------------------------------- materials
        public class Mats
        {
            public Material Grass, Stone, Path, Wood, Rug, GhostWall, Beam, Star, Smoke, Spark, Wisp;
            public Material[] Fighters, Ghosts;
        }

        static readonly (string name, Color col)[] FighterColours =
        {
            ("Blue", Hex("3FA9F5")), ("Red", Hex("E8453C")), ("Green", Hex("5DBB46")),
            ("Yellow", Hex("F7C531")), ("Purple", Hex("8E5BD9")), ("Pink", Hex("F27BB0")),
        };

        static Mats BuildMaterials()
        {
            Directory.CreateDirectory(Mat); Directory.CreateDirectory(Vfx);
            var lit = Shader.Find("Universal Render Pipeline/Lit");
            var m = new Mats
            {
                Grass = LitMat("GT_Grass", lit, Hex("3E6B5A"), null, 0.05f),
                Stone = LitMat("GT_Stone", lit, Hex("6D6585"), null, 0.1f),
                Path = LitMat("GT_Path", lit, Hex("A08F7A"), null, 0.05f),
                Wood = LitMat("GT_WoodFloor", lit, Hex("A8744A"), null, 0.25f),
                Rug = LitMat("GT_Carpet", lit, Hex("7A3B5C"), null, 0.05f),
            };
            m.Fighters = FighterColours.Select(c => LitMat("GT_Fighter_" + c.name, lit, c.col, null, 0.35f)).ToArray();
            var ghostTex = AssetDatabase.LoadAssetAtPath<Texture2D>($"{Grave}/Textures/colormap.png");
            m.Ghosts = FighterColours.Select(c => GhostMat("GT_Ghost_" + c.name, ghostTex, Color.Lerp(Color.white, c.col, 0.55f))).ToArray();

            var unlit = Shader.Find("Universal Render Pipeline/Unlit");
            m.GhostWall = Transparent("GT_GhostPassage", unlit, new Color(0.65f, 0.4f, 1f, 0.35f), false);
            m.Beam = Transparent("GT_LightBeam", Shader.Find("Universal Render Pipeline/Particles/Unlit"), new Color(1f, 0.92f, 0.55f, 0.22f), true);

            var dot = MakeTexture("GT_SoftDot", (u, v) => Mathf.Clamp01(1 - Mathf.Sqrt(u * u + v * v)));
            var star = MakeTexture("GT_Star", StarShape);
            m.Star = ParticleMat("GT_VFX_Star", FindKenneyParticle("star_06") ?? star, true);
            m.Smoke = ParticleMat("GT_VFX_Smoke", FindKenneyParticle("smoke_07") ?? dot, false);
            m.Spark = ParticleMat("GT_VFX_Spark", FindKenneyParticle("circle_05") ?? dot, true);
            m.Wisp = ParticleMat("GT_VFX_Wisp", FindKenneyParticle("smoke_07") ?? dot, true);
            return m;
        }

        static Material GhostMat(string name, Texture tex, Color tint) => ShaderMat(name, Shader.Find("Universal Render Pipeline/Lit"), mat =>
        {
            mat.SetTexture("_BaseMap", tex); mat.SetColor("_BaseColor", tint); mat.SetFloat("_Smoothness", 0.4f);
            mat.EnableKeyword("_EMISSION"); mat.SetColor("_EmissionColor", tint * 0.35f); mat.SetTexture("_EmissionMap", tex);
        });

        static Material Transparent(string name, Shader sh, Color c, bool additive) => ShaderMat(name, sh, mat =>
        {
            mat.SetColor("_BaseColor", c);
            mat.SetFloat("_Surface", 1); mat.SetFloat("_Blend", additive ? 2 : 0);
            mat.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha); mat.SetFloat("_DstBlend", (float)(additive ? BlendMode.One : BlendMode.OneMinusSrcAlpha));
            mat.SetFloat("_ZWrite", 0); mat.SetFloat("_Cull", 0);
            mat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT"); mat.renderQueue = (int)RenderQueue.Transparent; mat.SetOverrideTag("RenderType", "Transparent");
        });

        static Texture2D FindKenneyParticle(string prefix)
        {
            var guid = AssetDatabase.FindAssets(prefix + " t:Texture2D", new[] { "Assets/Art/VFX" }).FirstOrDefault();
            return guid == null ? null : AssetDatabase.LoadAssetAtPath<Texture2D>(AssetDatabase.GUIDToAssetPath(guid));
        }

        static Material ShaderMat(string name, Shader shader, Action<Material> setup)
        {
            string path = $"{Mat}/{name}.mat";
            var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (mat == null) { mat = new Material(shader); AssetDatabase.CreateAsset(mat, path); }
            mat.shader = shader; setup(mat); EditorUtility.SetDirty(mat);
            return mat;
        }

        static Material LitMat(string name, Shader shader, Color c, Texture tex, float smooth) => ShaderMat(name, shader, mat =>
        { mat.SetColor("_BaseColor", c); mat.SetTexture("_BaseMap", tex); mat.SetFloat("_Smoothness", smooth); mat.enableInstancing = true; });

        static Material ParticleMat(string name, Texture tex, bool additive) => ShaderMat(name, Shader.Find("Universal Render Pipeline/Particles/Unlit"), mat =>
        {
            mat.SetTexture("_BaseMap", tex); mat.SetColor("_BaseColor", Color.white);
            mat.SetFloat("_Surface", 1); mat.SetFloat("_Blend", additive ? 2 : 0);
            mat.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha); mat.SetFloat("_DstBlend", (float)(additive ? BlendMode.One : BlendMode.OneMinusSrcAlpha));
            mat.SetFloat("_ZWrite", 0); mat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            mat.renderQueue = (int)RenderQueue.Transparent; mat.SetOverrideTag("RenderType", "Transparent");
        });

        static float StarShape(float u, float v)
        {
            float a = Mathf.Atan2(v, u), r = Mathf.Sqrt(u * u + v * v);
            return Mathf.Clamp01((0.55f + 0.35f * Mathf.Cos(5 * a) - r) * 12f);
        }

        static Texture2D MakeTexture(string name, Func<float, float, float> alpha)
        {
            string path = $"{Vfx}/{name}.png";
            if (!File.Exists(path))
            {
                const int n = 128;
                var t = new Texture2D(n, n, TextureFormat.RGBA32, false);
                for (int y = 0; y < n; y++) for (int x = 0; x < n; x++)
                    { float u = (x + 0.5f) / n * 2 - 1, v = (y + 0.5f) / n * 2 - 1; t.SetPixel(x, y, new Color(1, 1, 1, alpha(u, v))); }
                File.WriteAllBytes(path, t.EncodeToPNG()); Object.DestroyImmediate(t); AssetDatabase.ImportAsset(path);
            }
            return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
        }

        static T Add<T>(GameObject go) where T : Component { var c = go.GetComponent<T>(); return c != null ? c : go.AddComponent<T>(); }

        static GameObject Save(GameObject go, string folder, string name)
        {
            Directory.CreateDirectory(folder);
            var prefab = PrefabUtility.SaveAsPrefabAsset(go, $"{folder}/{name}.prefab");
            Object.DestroyImmediate(go);
            return prefab;
        }

        /// <summary>A simple cone mesh (apex at origin, opening along +Z) for the flashlight beam.</summary>
        static Mesh BeamMesh()
        {
            const string path = "Assets/Art/Materials/GT_BeamCone.asset";
            var mesh = AssetDatabase.LoadAssetAtPath<Mesh>(path);
            if (mesh != null) return mesh;
            const int seg = 20; float len = 7f, rad = Mathf.Tan(26 * Mathf.Deg2Rad) * len;
            var v = new List<Vector3> { Vector3.zero }; var tris = new List<int>();
            for (int i = 0; i <= seg; i++) { float a = i / (float)seg * Mathf.PI * 2; v.Add(new Vector3(Mathf.Cos(a) * rad, Mathf.Sin(a) * rad * 0.35f, len)); }
            for (int i = 1; i <= seg; i++) { tris.Add(0); tris.Add(i); tris.Add(i + 1); }
            mesh = new Mesh { name = "GT_BeamCone" }; mesh.SetVertices(v); mesh.SetTriangles(tris, 0); mesh.RecalculateNormals(); mesh.RecalculateBounds();
            AssetDatabase.CreateAsset(mesh, path);
            return mesh;
        }

        // ---------------------------------------------------------------- characters
        static readonly string[] FighterModels =
            { "character-male-a", "character-female-b", "character-robot", "character-male-e", "character-alien", "character-female-d" };

        static void BuildFighterPrefabs(Mats m)
        {
            var humanCtrl = KenneyCharacters.BuildController();
            var ghostCtrl = KenneyCharacters.BuildGhostController();
            var ghostModel = AssetDatabase.LoadAssetAtPath<GameObject>(KenneyCharacters.GhostModelPath);
            var beamMesh = BeamMesh();
            for (int i = 0; i < FighterColours.Length; i++)
            {
                var root = new GameObject("PF_Fighter_" + FighterColours[i].name) { layer = Fighter.HumanLayer };
                var cc = root.AddComponent<CharacterController>();
                cc.height = 1.7f; cc.radius = 0.4f; cc.center = new Vector3(0, 0.87f, 0); cc.stepOffset = 0.35f; cc.slopeLimit = 50; cc.skinWidth = 0.05f;
                var f = root.AddComponent<Fighter>(); f.TeamColour = FighterColours[i].col;

                var visual = new GameObject("Visual"); visual.transform.SetParent(root.transform, false);
                KenneyCharacters.Attach(FighterModels[i], visual.transform, humanCtrl);
                var ghostV = new GameObject("GhostVisual"); ghostV.transform.SetParent(root.transform, false);
                var g = KenneyCharacters.AttachModel(ghostModel, ghostV.transform, ghostCtrl, 1.55f);
                foreach (var r in g.GetComponentsInChildren<Renderer>()) r.sharedMaterials = r.sharedMaterials.Select(_ => m.Ghosts[i]).ToArray();
                var glow = new GameObject("Glow").AddComponent<Light>(); glow.transform.SetParent(ghostV.transform, false);
                glow.transform.localPosition = new Vector3(0, 0.9f, 0); glow.type = LightType.Point; glow.range = 3.5f; glow.intensity = 1.6f;
                glow.color = Color.Lerp(new Color(0.7f, 0.55f, 1f), FighterColours[i].col, 0.3f); glow.shadows = LightShadows.None;
                Wisps(ghostV.transform, m, FighterColours[i].col);
                ghostV.SetActive(false);

                var ring = GameObject.CreatePrimitive(PrimitiveType.Cylinder); ring.name = "TeamRing";
                Object.DestroyImmediate(ring.GetComponent<Collider>());
                ring.transform.SetParent(root.transform, false); ring.transform.localPosition = new Vector3(0, 0.03f, 0); ring.transform.localScale = new Vector3(1.05f, 0.012f, 1.05f);
                var rr = ring.GetComponent<MeshRenderer>(); rr.sharedMaterial = m.Fighters[i]; rr.shadowCastingMode = ShadowCastingMode.Off;

                // flashlight: spot light + soft visible cone, both off until the light button is held
                var lamp = new GameObject("Flashlight"); lamp.transform.SetParent(root.transform, false); lamp.transform.localPosition = new Vector3(0.25f, 1.05f, 0.35f);
                lamp.transform.localRotation = Quaternion.Euler(8, 0, 0);
                var spot = lamp.AddComponent<Light>(); spot.type = LightType.Spot; spot.range = 9f; spot.spotAngle = 56; spot.innerSpotAngle = 30; spot.intensity = 3.2f;
                spot.color = new Color(1f, 0.93f, 0.7f); spot.shadows = LightShadows.None; spot.enabled = false;
                var beam = new GameObject("Beam"); beam.transform.SetParent(lamp.transform, false);
                beam.AddComponent<MeshFilter>().sharedMesh = beamMesh;
                var br = beam.AddComponent<MeshRenderer>(); br.sharedMaterial = m.Beam; br.shadowCastingMode = ShadowCastingMode.Off; br.receiveShadows = false;
                beam.SetActive(false);

                var anim = root.AddComponent<FighterAnimator>(); anim.Fighter = f; anim.VisualRoot = visual.transform;
                root.AddComponent<Fusion.NetworkObject>();
                root.AddComponent<Fusion.NetworkCharacterController>();
                var nf = root.AddComponent<NetworkFighter>();
                nf.Visual = visual.transform; nf.GhostVisual = ghostV.transform; nf.TeamRing = ring; nf.Flashlight = spot; nf.Beam = beam;
                Save(root, PChar, root.name);
            }
        }

        static void Wisps(Transform parent, Mats m, Color tint)
        {
            var go = new GameObject("Wisps"); go.transform.SetParent(parent, false); go.transform.localPosition = new Vector3(0, 0.5f, 0);
            var ps = go.AddComponent<ParticleSystem>(); ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = ps.main; main.loop = true; main.startLifetime = new ParticleSystem.MinMaxCurve(0.6f, 1.1f); main.startSpeed = 0.2f;
            main.startSize = new ParticleSystem.MinMaxCurve(0.3f, 0.6f); main.simulationSpace = ParticleSystemSimulationSpace.World; main.maxParticles = 40;
            main.startColor = Color.Lerp(new Color(0.75f, 0.6f, 1f, 0.5f), tint, 0.3f); main.gravityModifier = -0.05f;
            var em = ps.emission; em.rateOverTime = 14;
            var sh = ps.shape; sh.shapeType = ParticleSystemShapeType.Sphere; sh.radius = 0.3f;
            var col = ps.colorOverLifetime; col.enabled = true;
            var gr = new Gradient(); gr.SetKeys(new[] { new GradientColorKey(Color.white, 0), new GradientColorKey(Color.white, 1) }, new[] { new GradientAlphaKey(0.8f, 0), new GradientAlphaKey(0, 1) }); col.color = gr;
            go.GetComponent<ParticleSystemRenderer>().sharedMaterial = m.Wisp;
        }

        // ---------------------------------------------------------------- manor helpers
        static Transform _root;
        static float _furnUnit = -1;

        /// <summary>The Furniture Kit's ASCII FBX files import at a different unit scale: measure a wall (1 Kenney unit long) once.</summary>
        static float FurnitureUnit()
        {
            if (_furnUnit > 0) return _furnUnit;
            var wall = (GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>($"{Furn}/wall.fbx"));
            wall.transform.position = Vector3.zero; wall.transform.rotation = Quaternion.identity; wall.transform.localScale = Vector3.one;
            var b = Bounds(wall); _furnUnit = Mathf.Max(b.size.x, b.size.z);
            Object.DestroyImmediate(wall);
            Debug.Log($"[GT] Furniture Kit unit = {_furnUnit:0.###} Unity units");
            return _furnUnit;
        }

        static GameObject Fit(string path, Vector3 at, float yaw, Vector3 scale, Transform parent, bool solid = true)
        {
            var src = AssetDatabase.LoadAssetAtPath<GameObject>(path);
            if (src == null) { Debug.LogWarning("[GT] missing " + path); return null; }
            if (path.StartsWith(Furn)) scale /= FurnitureUnit();
            var go = (GameObject)PrefabUtility.InstantiatePrefab(src, parent);
            go.transform.rotation = Quaternion.Euler(0, yaw, 0); go.transform.localScale = scale; go.transform.position = Vector3.zero;
            var b = Bounds(go);
            // place so the footprint is centred on 'at' and it stands on at.y
            go.transform.position += new Vector3(at.x - b.center.x, at.y - b.min.y, at.z - b.center.z);
            if (solid) foreach (var mf in go.GetComponentsInChildren<MeshFilter>()) { var mc = Add<MeshCollider>(mf.gameObject); mc.sharedMesh = mf.sharedMesh; }
            foreach (var t in go.GetComponentsInChildren<Transform>()) GameObjectUtility.SetStaticEditorFlags(t.gameObject, StaticEditorFlags.BatchingStatic | StaticEditorFlags.NavigationStatic);
            return go;
        }
        static Bounds Bounds(GameObject go)
        {
            var rs = go.GetComponentsInChildren<Renderer>(); var b = rs[0].bounds;
            foreach (var r in rs) b.Encapsulate(r.bounds); return b;
        }
        static GameObject F(string name, float cx, float cz, float yaw, Transform parent, float y = 0, float scale = C * 1.35f, bool solid = true)
            => Fit($"{Furn}/{name}.fbx", new Vector3(cx * C, y, cz * C), yaw, Vector3.one * scale, parent, solid);
        static GameObject G(string name, float cx, float cz, float yaw, Transform parent, float scale = C, bool solid = true)
            => Fit($"{Grave}/{name}.fbx", new Vector3(cx * C, 0, cz * C), yaw, Vector3.one * scale, parent, solid);

        static GameObject Box(string name, Vector3 min, Vector3 max, Material mat, Transform parent, bool collider = true)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Cube); go.name = name; go.transform.SetParent(parent, false);
            go.transform.position = (min + max) * 0.5f; go.transform.localScale = max - min;
            go.GetComponent<MeshRenderer>().sharedMaterial = mat;
            if (!collider) Object.DestroyImmediate(go.GetComponent<Collider>());
            GameObjectUtility.SetStaticEditorFlags(go, StaticEditorFlags.BatchingStatic | StaticEditorFlags.NavigationStatic);
            return go;
        }

        enum Edge { None, Wall, Door, Window, Ghost }

        /// <summary>Walls of a rectangular room (cell coords, x0..x1 / z0..z1) at floor height y. 'openings' maps edge cells to door/window/ghost passages.</summary>
        static void Room(string name, int x0, int z0, int x1, int z1, float y, Dictionary<(char side, int cell), Edge> openings, Material floor, Mats m, HashSet<string> built)
        {
            var parent = new GameObject(name).transform; parent.SetParent(_root, false);
            for (int x = x0; x < x1; x++) for (int z = z0; z < z1; z++)
            {
                if (y == 0 && x == 8 && z >= 7 && z < 13) continue;   // the tunnel ramp starts in the kitchen
                var tile = Box("Floor", new Vector3(x * C, y - 0.04f, z * C), new Vector3((x + 1) * C, y + 0.02f, (z + 1) * C), floor, parent, false);
                Object.DestroyImmediate(tile.GetComponent<Collider>());
            }
            void Side(char s, int a0, int a1)
            {
                for (int a = a0; a < a1; a++)
                {
                    openings.TryGetValue((s, a), out var e); if (e == Edge.None && !openings.ContainsKey((s, a))) e = Edge.Wall;
                    if (e == Edge.None) continue;
                    // edge key shared by neighbouring rooms so a wall is built once
                    float ex, ez; float yaw;
                    if (s == 'S') { ex = a + 0.5f; ez = z0; yaw = 0; } else if (s == 'N') { ex = a + 0.5f; ez = z1; yaw = 180; }
                    else if (s == 'W') { ex = x0; ez = a + 0.5f; yaw = 90; } else { ex = x1; ez = a + 0.5f; yaw = 270; }
                    string key = $"{ex:0.0},{ez:0.0},{y:0.0}";
                    if (!built.Add(key)) continue;
                    var at = new Vector3(ex * C, y, ez * C);
                    var scale = new Vector3(C, WallH, C);
                    switch (e)
                    {
                        case Edge.Wall: Fit($"{Furn}/wall.fbx", at, yaw, scale, parent); break;
                        case Edge.Window: Fit($"{Furn}/wallWindow.fbx", at, yaw, scale, parent); break;
                        case Edge.Door: Fit($"{Furn}/wallDoorwayWide.fbx", at, yaw, scale, parent); break;
                        case Edge.Ghost:
                            // ghost-only passage: a shimmering curtain that blocks humans (GhostWall layer) + a bookcase look
                            var w = Box("GhostPassage", at - new Vector3(yaw % 180 == 0 ? C / 2 : 0.08f, 0, yaw % 180 == 0 ? 0.08f : C / 2),
                                                        at + new Vector3(yaw % 180 == 0 ? C / 2 : 0.08f, 1.7f, yaw % 180 == 0 ? 0.08f : C / 2), m.GhostWall, parent);
                            w.layer = Fighter.GhostWallLayer;
                            GameObjectUtility.SetStaticEditorFlags(w, StaticEditorFlags.BatchingStatic);   // not NavigationStatic: ghosts path through
                            var vol = w.AddComponent<NavMeshModifierVolume>(); vol.size = new Vector3(1, 3, 4) ; vol.center = Vector3.zero; vol.area = BotBrain.GhostOnlyArea;
                            _ghostPassages.Add(w.transform);
                            break;
                    }
                }
            }
            Side('S', x0, x1); Side('N', x0, x1); Side('W', z0, z1); Side('E', z0, z1);
        }
        static readonly List<Transform> _ghostPassages = new();

        static Dictionary<(char, int), Edge> O(params (char side, int cell, Edge e)[] list) => list.ToDictionary(t => (t.side, t.cell), t => t.e);

        static GameObject Lamp(Vector3 at, Color c, float range, Transform parent, bool flicker)
        {
            var go = new GameObject("Lamp"); go.transform.SetParent(parent, false); go.transform.position = at;
            var l = go.AddComponent<Light>(); l.type = LightType.Point; l.color = c; l.range = range; l.intensity = 1.5f; l.shadows = LightShadows.None;
            if (flicker) go.AddComponent<LightFlicker>();
            return go;
        }

        static Material GlowMat(string name, Color baseCol, Color emission) => ShaderMat(name, Shader.Find("Universal Render Pipeline/Lit"), mat =>
        {
            mat.SetColor("_BaseColor", baseCol); mat.SetTexture("_BaseMap", null); mat.SetFloat("_Smoothness", 0.2f); mat.enableInstancing = true;
            mat.EnableKeyword("_EMISSION"); mat.SetColor("_EmissionColor", emission);
            mat.globalIlluminationFlags = MaterialGlobalIlluminationFlags.None;
        });

        /// <summary>Visual-only bar from 'from' to 'to' (no collider, not navigation static).</summary>
        static GameObject Strip(string name, Vector3 from, Vector3 to, float w, float h, Material mat, Transform parent)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Cube); go.name = name; go.transform.SetParent(parent, false);
            Object.DestroyImmediate(go.GetComponent<Collider>());
            Vector3 d = to - from;
            go.transform.position = (from + to) * 0.5f;
            go.transform.rotation = Quaternion.LookRotation(d.normalized, Vector3.up);
            go.transform.localScale = new Vector3(w, h, d.magnitude);
            var r = go.GetComponent<MeshRenderer>(); r.sharedMaterial = mat; r.shadowCastingMode = ShadowCastingMode.Off;
            GameObjectUtility.SetStaticEditorFlags(go, StaticEditorFlags.BatchingStatic);
            return go;
        }

        /// <summary>
        /// Makes the open tunnel trench read from the top-down camera: pale stone lining on its walls (split per cell so each
        /// piece gets the nearby tunnel lamps on mobile's 4-lights-per-object limit), glowing mint strips along the top lip,
        /// violet glow lines along the floor edges (following the ramps) and wall lanterns with warm/violet lights.
        /// Purely visual: nothing here has a collider or is navigation static, so walkability and collisions are unchanged.
        /// </summary>
        static void TunnelDressing(Transform tunnel, float tx0, float tx1, float tz0, float tz1, float depth)
        {
            const float floorY = -2.2f, ramp = 3.4f;
            float FloorAt(float z) =>
                z < tz0 + ramp ? Mathf.Lerp(0, floorY, (z - tz0) / ramp) :
                z > tz1 - ramp ? Mathf.Lerp(floorY, 0, (z - (tz1 - ramp)) / ramp) : floorY;

            var lining = GlowMat("GT_TunnelLining", Hex("8C80C4"), Hex("2B2152"));
            var mint = GlowMat("GT_TunnelGlowMint", Hex("8CFFE8"), Hex("5CF2D6") * 3f);
            var violet = GlowMat("GT_TunnelGlowViolet", Hex("E0A6FF"), Hex("C27BFF") * 2.8f);
            var glass = GlowMat("GT_TunnelLantern", Hex("FFD9A0"), Hex("FFB36B") * 3f);
            var iron = LitMat("GT_TunnelIron", Shader.Find("Universal Render Pipeline/Lit"), Hex("3B3552"), null, 0.3f);

            var deco = new GameObject("TunnelLighting").transform; deco.SetParent(tunnel, false);
            int cells = Mathf.RoundToInt((tz1 - tz0) / C);
            for (int side = 0; side < 2; side++)
            {
                float wx = side == 0 ? tx0 : tx1, inward = side == 0 ? 1 : -1;
                // stone lining (thin, just inside the trench wall)
                for (int k = 0; k < cells; k++)
                {
                    float z0 = tz0 + k * C, z1 = z0 + C;
                    float x0 = Mathf.Min(wx, wx + inward * 0.05f), x1 = Mathf.Max(wx, wx + inward * 0.05f);
                    var p = Box("TunnelLining", new Vector3(x0, -depth, z0), new Vector3(x1, 0, z1), lining, deco, false);
                    GameObjectUtility.SetStaticEditorFlags(p, StaticEditorFlags.BatchingStatic);
                    p.GetComponent<MeshRenderer>().shadowCastingMode = ShadowCastingMode.Off;
                }
                // glowing lip along the top edge
                Strip("TunnelLipGlow", new Vector3(wx - inward * 0.02f, 0.035f, tz0), new Vector3(wx - inward * 0.02f, 0.035f, tz1), 0.16f, 0.07f, mint, deco);
                // glow line along the bottom of the wall, following ramp - floor - ramp
                float bx = wx + inward * 0.1f;
                Vector3 A(float z) => new Vector3(bx, FloorAt(z) + 0.05f, z);
                Strip("TunnelFloorGlow", A(tz0 + 0.3f), A(tz0 + ramp), 0.1f, 0.06f, violet, deco);
                Strip("TunnelFloorGlow", A(tz0 + ramp), A(tz1 - ramp), 0.1f, 0.06f, violet, deco);
                Strip("TunnelFloorGlow", A(tz1 - ramp), A(tz1 - 0.3f), 0.1f, 0.06f, violet, deco);
            }

            // wall lanterns, alternating sides, with warm / violet lights hung toward the middle of the passage
            var lanterns = new (float zCell, int side, string col, bool flicker)[] { (8.2f, 0, "FFB36B", false), (9.4f, 1, "C58BFF", true), (10.6f, 0, "FFB36B", false), (11.8f, 1, "C58BFF", false) };
            foreach (var (zc, side, col, fl) in lanterns)
            {
                float z = zc * C, y = FloorAt(z) + 1.35f;
                float wx = side == 0 ? tx0 : tx1, inward = side == 0 ? 1 : -1;
                var lan = new GameObject("TunnelLantern").transform; lan.SetParent(deco, false);
                Strip("Bracket", new Vector3(wx, y + 0.22f, z), new Vector3(wx + inward * 0.2f, y + 0.22f, z), 0.06f, 0.06f, iron, lan);
                Strip("Cap", new Vector3(wx + inward * 0.2f, y + 0.17f, z - 0.05f), new Vector3(wx + inward * 0.2f, y + 0.17f, z + 0.05f), 0.1f, 0.06f, iron, lan);   // small, so the glass glows from above
                var g = Box("Glass", new Vector3(wx + inward * 0.2f - 0.14f, y - 0.14f, z - 0.14f), new Vector3(wx + inward * 0.2f + 0.14f, y + 0.14f, z + 0.14f), glass, lan, false);
                GameObjectUtility.SetStaticEditorFlags(g, StaticEditorFlags.BatchingStatic);
                g.GetComponent<MeshRenderer>().shadowCastingMode = ShadowCastingMode.Off;
                Lamp(new Vector3(wx + inward * 0.75f, y - 0.1f, z), Hex(col), 5.5f, lan, fl).GetComponent<Light>().intensity = 2.2f;
            }
        }

        static Transform Marker(string name, Vector3 at, Vector3 size, Transform parent)
        {
            var t = new GameObject(name).transform; t.SetParent(parent, false); t.position = at; t.localScale = size; return t;
        }

        // ---------------------------------------------------------------- the manor
        static void BuildManor(Mats m)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(ArenaScene));
            var scene = EditorSceneManager.NewScene(NewSceneSetup.DefaultGameObjects, NewSceneMode.Single);
            EditorSceneManager.SaveScene(scene, ArenaScene); // save first so Fusion can bake network objects later
            _ghostPassages.Clear(); _furnUnit = -1;

            // night lighting: cool moonlight, purple-blue ambient, soft fog; warm lamps inside
            var moon = Object.FindAnyObjectByType<Light>();
            moon.transform.rotation = Quaternion.Euler(55, -30, 0);
            moon.color = Hex("9FB4FF"); moon.intensity = 0.55f; moon.shadows = LightShadows.Soft; moon.shadowStrength = 0.6f;
            RenderSettings.ambientMode = AmbientMode.Trilight;
            RenderSettings.ambientSkyColor = Hex("5B5A92"); RenderSettings.ambientEquatorColor = Hex("3E4A6E"); RenderSettings.ambientGroundColor = Hex("2A2A40");
            RenderSettings.fog = true; RenderSettings.fogMode = FogMode.Linear; RenderSettings.fogColor = Hex("232742");
            RenderSettings.fogStartDistance = 22; RenderSettings.fogEndDistance = 60;
            var cam = Camera.main;
            cam.clearFlags = CameraClearFlags.SolidColor; cam.backgroundColor = Hex("1C1F36"); cam.fieldOfView = 50; cam.farClipPlane = 120;
            cam.GetUniversalAdditionalCameraData().renderPostProcessing = true;
            var follow = cam.gameObject.AddComponent<FollowCamera>();
            follow.ArenaCentre = new Vector3(3 * C, 0, 4 * C); follow.SnapTo(new Vector3(2.5f * C, 0, 2 * C));
            BuildBloom();

            _root = new GameObject("Manor").transform;
            var outside = new GameObject("Grounds").transform;

            // ---- ground: solid blocks with a trench cut out for the underground tunnel (x 8..9, z 7..13)
            float gx0 = -12 * C, gx1 = 19 * C, gz0 = -7 * C, gz1 = 20 * C, depth = 3f;
            float tx0 = 8 * C, tx1 = 9 * C, tz0 = 7 * C, tz1 = 13 * C;
            Box("Ground_W", new Vector3(gx0, -depth, gz0), new Vector3(tx0, 0, gz1), m.Grass, outside);
            Box("Ground_E", new Vector3(tx1, -depth, gz0), new Vector3(gx1, 0, gz1), m.Grass, outside);
            Box("Ground_S", new Vector3(tx0, -depth, gz0), new Vector3(tx1, 0, tz0), m.Grass, outside);
            Box("Ground_N", new Vector3(tx0, -depth, tz1), new Vector3(tx1, 0, gz1), m.Grass, outside);
            // tunnel: ramp down from the kitchen, stone passage, ramp up into the graveyard
            var tunnel = new GameObject("UndergroundPassage").transform; tunnel.SetParent(_root, false);
            Box("TunnelFloor", new Vector3(tx0, -depth, tz0), new Vector3(tx1, -2.2f, tz1), m.Path, tunnel);
            Ramp("RampDown", new Vector3((tx0 + tx1) / 2, 0, tz0), new Vector3((tx0 + tx1) / 2, -2.2f, tz0 + 3.4f), C, m.Stone, tunnel);
            Ramp("RampUp", new Vector3((tx0 + tx1) / 2, -2.2f, tz1 - 3.4f), new Vector3((tx0 + tx1) / 2, 0, tz1), C, m.Stone, tunnel);
            TunnelDressing(tunnel, tx0, tx1, tz0, tz1, depth);

            var built = new HashSet<string>();
            // ---- ground floor rooms (cells; doors as (side, cell))
            Room("Hall", 0, 0, 5, 4, 0, O(('S', 2, Edge.Door), ('S', 1, Edge.Window), ('S', 3, Edge.Window), ('W', 2, Edge.Door), ('E', 2, Edge.Door), ('N', 2, Edge.Door)), m.Wood, m, built);
            Room("LivingRoom", -6, 0, 0, 5, 0, O(('W', 1, Edge.Door), ('S', -4, Edge.Window), ('S', -2, Edge.Window), ('N', -3, Edge.Ghost), ('E', 2, Edge.Door)), m.Rug, m, built);
            Room("Dining", 5, 0, 10, 4, 0, O(('W', 2, Edge.Door), ('N', 6, Edge.Door), ('S', 6, Edge.Window), ('E', 0, Edge.None), ('E', 1, Edge.None), ('E', 2, Edge.None), ('E', 3, Edge.None)), m.Wood, m, built);
            Room("Kitchen", 5, 4, 10, 8, 0, O(('S', 6, Edge.Door), ('W', 5, Edge.Door), ('N', 6, Edge.Door), ('N', 8, Edge.None), ('E', 4, Edge.None), ('E', 5, Edge.None), ('E', 6, Edge.None), ('E', 7, Edge.None)), m.Path, m, built);
            Room("Corridor", 0, 4, 5, 6, 0, O(('S', 2, Edge.Door), ('W', 5, Edge.Door), ('E', 5, Edge.Door), ('N', 3, Edge.Door)), m.Rug, m, built);
            Room("Study", 0, 6, 5, 9, 0, O(('S', 3, Edge.Door), ('N', 1, Edge.Door), ('N', 3, Edge.Window)), m.Wood, m, built);
            Room("Library", -6, 5, 0, 9, 0, O(('S', -3, Edge.Ghost), ('E', 5, Edge.Door), ('W', 7, Edge.Ghost), ('N', -4, Edge.Window)), m.Rug, m, built);
            Room("SecretRoom", -9, 6, -6, 9, 0, O(('W', 7, Edge.Door), ('E', 7, Edge.Ghost)), m.Stone, m, built);

            // ---- upstairs wing on a stone block (x 10..16, z 0..8), reached by stairs along the dining room's south wall
            Box("WingBlock", new Vector3(10 * C, -0.5f, 0), new Vector3(16 * C, Up - 0.04f, 8 * C), m.Stone, _root);
            Stairs(new Vector3(6.6f * C, 0, 0.55f * C), new Vector3(10 * C, Up, 0.55f * C), C * 0.9f, m.Wood, _root);
            Room("Landing", 10, 0, 12, 8, Up, O(('W', 0, Edge.None), ('W', 7, Edge.Ghost), ('E', 1, Edge.Door), ('E', 5, Edge.Door)), m.Rug, m, built);
            Room("BedroomA", 12, 0, 16, 4, Up, O(('S', 14, Edge.Window), ('E', 2, Edge.Window)), m.Wood, m, built);
            Room("BedroomB", 12, 4, 16, 8, Up, O(('N', 14, Edge.Window), ('E', 6, Edge.Window)), m.Wood, m, built);

            // ---- furniture (Kenney Furniture Kit)
            var furn = new GameObject("Furniture").transform; furn.SetParent(_root, false);
            F("coatRackStanding", 0.5f, 3.4f, 0, furn); F("pottedPlant", 4.5f, 0.6f, 0, furn); F("sideTable", 4.4f, 3.4f, 0, furn);
            F("loungeSofa", -3, 0.6f, 0, furn); F("loungeChair", -5.3f, 2.5f, 90, furn); F("tableCoffee", -3, 2, 0, furn);
            F("televisionVintage", -3, 4.4f, 180, furn); F("lampRoundFloor", -0.6f, 0.6f, 0, furn); F("rugRound", -3, 2, 0, furn, 0.03f, C * 1.35f, false);
            F("table", 7.5f, 2, 0, furn); F("chair", 6.6f, 2, 90, furn); F("chair", 8.4f, 2, 270, furn); F("chair", 7.5f, 3.1f, 180, furn);
            F("kitchenCabinet", 5.4f, 7.5f, 180, furn); F("kitchenStove", 6.4f, 7.5f, 180, furn); F("kitchenSink", 7.4f, 7.5f, 180, furn);
            F("kitchenFridge", 9.5f, 4.5f, 270, furn); F("tableCloth", 6.5f, 5.5f, 0, furn);
            F("bookcaseClosedWide", -3, 5.25f, 0, furn, 0, C * 1.35f, false);  // in front of the ghost passage (no collider: ghosts glide through)
            F("bookcaseClosedWide", -5.6f, 8.5f, 90, furn); F("bookcaseOpen", -1, 8.6f, 180, furn); F("bookcaseOpen", -4, 8.6f, 180, furn);
            F("books", -3, 7, 0, furn); F("loungeChair", -1.5f, 6, 200, furn); F("lampSquareTable", -4.5f, 6.2f, 0, furn);
            F("desk", 1.5f, 8.4f, 180, furn); F("chairDesk", 1.5f, 7.7f, 0, furn); F("bookcaseOpenLow", 4.4f, 7, 270, furn);
            F("cardboardBoxClosed", -8.5f, 8.4f, 15, furn); F("cardboardBoxClosed", -8.4f, 6.5f, 70, furn); G("coffin", -7.5f, 7.5f, 0, furn, 2.2f);
            F("bedDouble", 14, 1.4f, 0, furn, Up); F("cabinetBedDrawerTable", 15.5f, 0.5f, 0, furn, Up); F("rugRectangle", 13.8f, 2.6f, 0, furn, Up + 0.03f, C * 1.35f, false);
            F("bedSingle", 13, 7, 180, furn, Up); F("bedSingle", 15, 7, 180, furn, Up); F("bathroomMirror", 15.9f, 5, 270, furn, Up + 0.4f); F("lampRoundFloor", 12.5f, 4.6f, 0, furn, Up);
            F("pottedPlant", 10.5f, 7.5f, 0, furn, Up);

            // ---- lamps (some flicker, more when a ghost is near)
            var lamps = new GameObject("Lamps").transform; lamps.SetParent(_root, false);
            Color warm = Hex("FFC07A");
            foreach (var (x, z, y, fl) in new[] { (2.5f, 2f, 0f, false), (-3f, 2.5f, 0f, true), (7.5f, 2f, 0f, false), (7.5f, 6f, 0f, true), (2.5f, 5f, 0f, true),
                                                   (2.5f, 7.5f, 0f, false), (-3f, 7f, 0f, true), (-7.5f, 7.5f, 0f, true), (14f, 2f, Up, false), (14f, 6f, Up, true), (11f, 4f, Up, false) })
                Lamp(new Vector3(x * C, y + 2.4f, z * C), warm, 8.5f, lamps, fl);
            Marker("AmbientDust", new Vector3(0, 1.2f, 4 * C), new Vector3(30, 2, 20), _root);

            // ---- graveyard (north) and garden (south), Kenney Graveyard Kit
            var yard = new GameObject("Graveyard").transform; yard.SetParent(outside, false);
            G("crypt-large", 3, 16.5f, 180, yard, 3f);
            var rnd = new System.Random(5);
            string[] stones = { "gravestone-round", "gravestone-cross", "gravestone-bevel", "gravestone-broken" };
            for (int gx = -9; gx <= 15; gx += 2)
                for (int gz = 11; gz <= 18; gz += 2)
                {
                    if (Mathf.Abs(gx - 3) <= 3 && gz >= 14) continue;      // crypt
                    if (gx >= 7 && gx <= 10 && gz <= 14) continue;         // tunnel exit and back-door path
                    if (rnd.NextDouble() < 0.3) continue;
                    G(stones[rnd.Next(stones.Length)], gx + (float)rnd.NextDouble() * 0.6f, gz + (float)rnd.NextDouble() * 0.4f, (float)rnd.NextDouble() * 20 - 10, yard, 2.4f);
                }
            foreach (var (x, z) in new[] { (-10f, 12f), (-6f, 17f), (13f, 12f), (16f, 18f), (-2f, 11f) }) G("pine-crooked", x, z, x * 37, yard, 2.2f);
            foreach (var (x, z) in new[] { (-4f, 12f), (10f, 16f), (0f, 18.5f) }) { G("lantern-candle", x, z, 0, yard, 2.2f, false); Lamp(new Vector3(x * C, 1.2f, z * C), Hex("FFB36B"), 5, yard, true); }
            foreach (var (x, z) in new[] { (6f, 13f), (14f, 15f) }) { G("fire-basket", x, z, 0, yard, 2.2f); Lamp(new Vector3(x * C, 1.6f, z * C), Hex("FF8A3D"), 7, yard, true); }
            G("coffin", 12, 11, 30, yard, 2.2f); G("pumpkin-carved", 4.8f, 12, 160, yard, 2.2f); G("urn-round", 1, 15, 0, yard, 2.2f);
            Marker("AmbientFog", new Vector3(3 * C, 0.4f, 15 * C), new Vector3(55, 1, 18), outside);

            var garden = new GameObject("Garden").transform; garden.SetParent(outside, false);
            Box("Path", new Vector3(1.7f * C, 0.01f, -7 * C), new Vector3(3.3f * C, 0.03f, 0), m.Path, garden, false);
            foreach (var (x, z, rot) in new[] { (-4f, -2f, 0f), (-4f, -4f, 0f), (-8f, -3f, 90f), (7f, -2f, 0f), (7f, -4f, 0f), (11f, -3f, 90f), (14f, -5f, 0f), (-10f, -5f, 90f) })
                Fit($"{KenneyDecor.Root}/PlatformerKit/hedge.fbx", new Vector3(x * C, 0, z * C), rot, Vector3.one * 2.4f, garden);
            foreach (var (x, z) in new[] { (0f, -1f), (5f, -1f), (-6f, -6f), (12f, -6f) }) { G("lightpost-single", x, z, 0, garden, 2.2f); Lamp(new Vector3(x * C, 2.6f, z * C), Hex("FFD49A"), 8, garden, false); }
            foreach (var (x, z) in new[] { (1f, -3f), (4.2f, -3.2f), (-2f, -6f), (9f, -6f), (16f, -1f) }) G("pumpkin-tall-carved", x, z, x * 50, garden, 2.2f);
            G("bench", -6, -1, 0, garden, 2.2f); G("rocks", 15, -4, 0, garden, 2.2f); G("trunk", -9, -1, 30, garden, 2.2f);
            Marker("AmbientFog", new Vector3(3 * C, 0.4f, -4 * C), new Vector3(60, 1, 12), outside);

            // ---- iron fence around the grounds (gate gap at the garden path)
            var fence = new GameObject("Fence").transform; fence.SetParent(outside, false);
            for (int x = -12; x < 19; x++) { if (x != 2) G("iron-fence", x + 0.5f, -7, 0, fence, C); G("iron-fence", x + 0.5f, 20, 0, fence, C); }
            for (int z = -7; z < 20; z++) { G("iron-fence", -12, z + 0.5f, 90, fence, C); G("iron-fence", 19, z + 0.5f, 90, fence, C); }
            G("iron-fence-border-gate", 2.5f, -7, 0, fence, C, false);
            // invisible boundary so nobody leaves through the open gate
            Box("Boundary", new Vector3(1.5f * C, 0, -7.6f * C), new Vector3(3.5f * C, 3, -7.2f * C), m.Stone, fence).GetComponent<MeshRenderer>().enabled = false;

            // ---- spawns: humans in the house, ghosts in the graveyard
            var spawnRoot = new GameObject("SpawnPoints").transform;
            Transform Sp(string n, float x, float z, float y = 0) { var t = new GameObject(n).transform; t.SetParent(spawnRoot, false); t.position = new Vector3(x * C, y + 0.1f, z * C); return t; }
            var humanSpawns = new[] { Sp("H0", 1.5f, 2), Sp("H1", 3.5f, 2), Sp("H2", -3, 3), Sp("H3", 7.5f, 1), Sp("H4", 2.5f, 7.5f), Sp("H5", -3, 7), Sp("H6", 14, 3, Up), Sp("H7", 6.5f, 6.5f) };
            var ghostSpawns = new[] { Sp("G0", 0, 13), Sp("G1", 6, 17), Sp("G2", -6, 14) };

            // ---- systems
            var sys = new GameObject("Systems");
            sys.AddComponent<Fusion.NetworkObject>();
            var match = sys.AddComponent<MatchManager>();
            match.SpawnPoints = humanSpawns; match.GhostSpawnPoints = ghostSpawns;
            match.PlayerPrefab = AssetDatabase.LoadAssetAtPath<NetworkFighter>($"{PChar}/PF_Fighter_Blue.prefab");
            match.BotPrefabs = FighterColours.Skip(1).Select(c => AssetDatabase.LoadAssetAtPath<NetworkFighter>($"{PChar}/PF_Fighter_{c.name}.prefab")).ToArray();
            match.ArenaCentre = new Vector3(3 * C, 0, 4 * C); match.RoundSeconds = 150;
            sys.AddComponent<ArenaSync>();
            var vfx = sys.AddComponent<VfxLibrary>(); vfx.StarMaterial = m.Star; vfx.SmokeMaterial = m.Smoke; vfx.SparkMaterial = m.Spark; vfx.FireMaterial = m.Wisp;
            sys.AddComponent<Hud>();

            BakeNavMesh();

            EditorSceneManager.SaveScene(scene, ArenaScene);
            BuildMenuScene();
            EditorBuildSettings.scenes = new[] { new EditorBuildSettingsScene(MenuScene, true), new EditorBuildSettingsScene(ArenaScene, true) };
            Fusion.Editor.NetworkProjectConfigUtilities.RebuildPrefabTable();
        }

        static void Ramp(string name, Vector3 from, Vector3 to, float width, Material mat, Transform parent)
        {
            Vector3 d = to - from; float len = d.magnitude;
            var go = GameObject.CreatePrimitive(PrimitiveType.Cube); go.name = name; go.transform.SetParent(parent, false);
            go.transform.position = (from + to) * 0.5f - Vector3.up * 0.15f;
            go.transform.rotation = Quaternion.LookRotation(d.normalized, Vector3.up);
            go.transform.localScale = new Vector3(width, 0.3f, len + 0.2f);
            go.GetComponent<MeshRenderer>().sharedMaterial = mat;
            GameObjectUtility.SetStaticEditorFlags(go, StaticEditorFlags.BatchingStatic | StaticEditorFlags.NavigationStatic);
        }

        /// <summary>Visible steps over a smooth invisible ramp (smooth for the character controller and the NavMesh).</summary>
        static void Stairs(Vector3 from, Vector3 to, float width, Material mat, Transform parent)
        {
            var go = new GameObject("Staircase").transform; go.SetParent(parent, false);
            Ramp("StairRamp", from, to, width, mat, go);
            go.Find("StairRamp").GetComponent<MeshRenderer>().enabled = false;
            int steps = 12; Vector3 d = to - from;
            for (int i = 0; i < steps; i++)
            {
                float a = i / (float)steps, b = (i + 1) / (float)steps;
                Vector3 p0 = from + new Vector3(d.x * a, 0, d.z * a), p1 = from + new Vector3(d.x * b, 0, d.z * b);
                float h = d.y * b;
                var s = Box("Step", new Vector3(Mathf.Min(p0.x, p1.x), -0.2f, p0.z - width / 2), new Vector3(Mathf.Max(p0.x, p1.x), h, p0.z + width / 2), mat, go, false);
            }
        }

        static void BakeNavMesh()
        {
            var navGo = new GameObject("NavMesh");
            var surface = navGo.AddComponent<NavMeshSurface>();
            surface.collectObjects = CollectObjects.All;
            surface.useGeometry = UnityEngine.AI.NavMeshCollectGeometry.PhysicsColliders;
            surface.layerMask = ~((1 << Fighter.HumanLayer) | (1 << Fighter.GhostLayer) | (1 << Fighter.GhostWallLayer));
            surface.BuildNavMesh();
            const string path = "Assets/Scenes/GameMaps/Manor_NavMesh.asset";
            AssetDatabase.DeleteAsset(path);
            AssetDatabase.CreateAsset(surface.navMeshData, path);
            var tri = UnityEngine.AI.NavMesh.CalculateTriangulation();
            Debug.Log($"[GT] NavMesh baked: {tri.vertices.Length} verts, {_ghostPassages.Count} ghost passages");
        }

        static void BuildBloom()
        {
            const string path = "Assets/Settings/GT_NightVolume.asset";
            var profile = AssetDatabase.LoadAssetAtPath<VolumeProfile>(path);
            if (profile == null) { profile = ScriptableObject.CreateInstance<VolumeProfile>(); AssetDatabase.CreateAsset(profile, path); }
            if (!profile.TryGet<Bloom>(out var bloom)) bloom = profile.Add<Bloom>(true);
            bloom.threshold.Override(0.9f); bloom.intensity.Override(0.8f); bloom.scatter.Override(0.6f); bloom.highQualityFiltering.Override(false);
            if (!profile.TryGet<Tonemapping>(out var tm)) tm = profile.Add<Tonemapping>(true);
            tm.mode.Override(TonemappingMode.Neutral);
            if (!profile.TryGet<Vignette>(out var vg)) vg = profile.Add<Vignette>(true);
            vg.intensity.Override(0.32f); vg.color.Override(Hex("1A1030"));
            EditorUtility.SetDirty(profile);
            var vol = new GameObject("Night (Bloom, Vignette)").AddComponent<Volume>(); vol.isGlobal = true; vol.sharedProfile = profile;
        }

        static void BuildMenuScene()
        {
            var scene = EditorSceneManager.NewScene(NewSceneSetup.DefaultGameObjects, NewSceneMode.Single);
            var cam = Camera.main; cam.clearFlags = CameraClearFlags.SolidColor; cam.backgroundColor = Hex("2B2550");
            new GameObject("Menu").AddComponent<MenuUI>();
            EditorSceneManager.SaveScene(scene, MenuScene);
        }

        // ---------------------------------------------------------------- audio
        static void BuildAudioBank()
        {
            const string path = "Assets/Resources/GT_AudioBank.asset";
            Directory.CreateDirectory("Assets/Resources");
            var bank = AssetDatabase.LoadAssetAtPath<GhostTag.Audio.AudioBank>(path);
            if (bank == null) { bank = ScriptableObject.CreateInstance<GhostTag.Audio.AudioBank>(); AssetDatabase.CreateAsset(bank, path); }
            AudioClip A(string n) => AssetDatabase.LoadAssetAtPath<AudioClip>($"Assets/Audio/{n}.wav");
            bank.Dash = A("SFX/GT_Dash"); bank.GhostDash = A("SFX/GT_GhostDash"); bank.Boo = A("SFX/GT_Boo"); bank.Capture = A("SFX/GT_Capture");
            bank.Scream = A("SFX/GT_Scream"); bank.LightOn = A("SFX/GT_LightOn"); bank.Stun = A("SFX/GT_Stun"); bank.Thunder = A("SFX/GT_Thunder");
            bank.Creak = A("SFX/GT_Creak"); bank.Flicker = A("SFX/GT_Flicker"); bank.Wind = A("SFX/GT_Wind");
            bank.Count = A("SFX/GT_Count"); bank.Go = A("SFX/GT_Go"); bank.Victory = A("SFX/GT_Victory"); bank.Defeat = A("SFX/GT_Defeat"); bank.Click = A("SFX/GT_Click");
            bank.MenuMusic = A("Music/GT_Menu"); bank.BattleMusic = A("Music/GT_Battle");
            int missing = new Object[] { bank.Dash, bank.GhostDash, bank.Boo, bank.Capture, bank.Scream, bank.LightOn, bank.Stun, bank.Thunder, bank.Creak,
                bank.Flicker, bank.Wind, bank.Count, bank.Go, bank.Victory, bank.Defeat, bank.Click, bank.MenuMusic, bank.BattleMusic }.Count(o => o == null);
            if (missing > 0) Debug.LogWarning($"[GT] Audio bank: {missing} clip(s) missing — run Audio/generate_audio.py");
            EditorUtility.SetDirty(bank);
        }

        public static Color Hex(string h) { ColorUtility.TryParseHtmlString("#" + h, out var c); return c; }
    }
}
