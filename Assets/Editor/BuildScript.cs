using System;
using System.IO;
using System.Linq;
using GhostTag.Characters;
using GhostTag.Gameplay;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEditor.SceneManagement;
using UnityEngine;
using Object = UnityEngine.Object;

namespace GhostTag.EditorTools
{
    /// <summary>Batch builds and art screenshots. See Tools/unity.sh.</summary>
    public static class BuildScript
    {
        [MenuItem("Ghost Tag/Build Android APK")]
        public static void BuildAndroidApk()
        {
            ProjectSetup.Apply();
            string output = $"Builds/Android/GhostTag-{PlayerSettings.bundleVersion}.apk";
            Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(output)));
            EditorUserBuildSettings.buildAppBundle = false;
            PlayerSettings.Android.useCustomKeystore = false; // debug key: sideload/testing only
            var report = BuildPipeline.BuildPlayer(new BuildPlayerOptions
            {
                scenes = EditorBuildSettings.scenes.Where(s => s.enabled).Select(s => s.path).ToArray(),
                locationPathName = output,
                target = BuildTarget.Android,
                targetGroup = BuildTargetGroup.Android,
                options = BuildOptions.None
            });
            var s = report.summary;
            Debug.Log($"[GT] Build {s.result}: {s.outputPath} ({s.totalSize / (1024f * 1024f):0.0} MB, {s.totalErrors} errors, {s.totalTime})");
            if (Application.isBatchMode) EditorApplication.Exit(s.result == BuildResult.Succeeded ? 0 : 1);
        }

        /// <summary>macOS build used as a headless host for two-player tests: run with -batchmode -nographics -kkHost &lt;session&gt;.</summary>
        public static void BuildMacHost()
        {
            var report = BuildPipeline.BuildPlayer(new BuildPlayerOptions
            {
                scenes = EditorBuildSettings.scenes.Where(s => s.enabled).Select(s => s.path).ToArray(),
                locationPathName = "Builds/MacHost/GhostTagHost.app",
                target = BuildTarget.StandaloneOSX,
                targetGroup = BuildTargetGroup.Standalone,
                options = BuildOptions.None
            });
            Debug.Log($"[GT] Mac host build {report.summary.result}");
            if (Application.isBatchMode) EditorApplication.Exit(report.summary.result == BuildResult.Succeeded ? 0 : 1);
        }

        /// <summary>Renders the arena with placeholder fighters from three angles into Documentation/Screenshots.</summary>
        [MenuItem("Ghost Tag/Capture Screenshots")]
        public static void CaptureScreenshots()
        {
            try
            {
                EditorSceneManager.OpenScene(ProjectSetup.ArenaScene);
                var match = Object.FindAnyObjectByType<MatchManager>();
                var prefabs = new[] { match.PlayerPrefab }.Concat(match.BotPrefabs).ToArray();
                for (int i = 0; i < 6; i++)
                {
                    var sp = i < 5 ? match.SpawnPoints[i] : match.GhostSpawnPoints[0];
                    Vector3 face = -sp.position; face.y = 0;
                    var f = (Component)PrefabUtility.InstantiatePrefab(prefabs[i]);
                    f.transform.SetPositionAndRotation(sp.position, Quaternion.LookRotation(face));
                }
                var cam = Camera.main;
                Directory.CreateDirectory("Documentation/Screenshots");
                Vector3 hall = new Vector3(2.5f * 2.2f, 0, 2f * 2.2f);
                Shot(cam, hall + new Vector3(0, 15, -9.5f), hall + Vector3.up * 0.8f, "manor_gameplay_view.png"); // warm-up
                Shot(cam, hall + new Vector3(0, 15, -9.5f), hall + Vector3.up * 0.8f, "manor_gameplay_view.png");
                RenderSettings.fog = false; Shot(cam, new Vector3(6, 42, -18), new Vector3(6, 0, 14), "manor_overview.png"); RenderSettings.fog = true;
                Shot(cam, new Vector3(8, 14, 16), new Vector3(8, 0, 32), "manor_graveyard.png");
                Shot(cam, new Vector3(-6.6f, 14, 4), new Vector3(-6.6f, 0, 15), "manor_library.png");
                // underground tunnel (kitchen -> graveyard) from the gameplay camera, with two fighters down in it
                Vector3 tunnel = new Vector3(8.5f * 2.2f, -2.2f, 10f * 2.2f);
                foreach (var (prefab, dz) in new[] { (prefabs[1], -1.6f), (prefabs[3], 1.4f) })
                {
                    var f = (Component)PrefabUtility.InstantiatePrefab(prefab);
                    f.transform.SetPositionAndRotation(tunnel + new Vector3(0, 0.1f, dz), Quaternion.Euler(0, dz < 0 ? 0 : 180, 0));
                }
                Shot(cam, tunnel + new Vector3(0, 15, -9.5f), tunnel + Vector3.up * 0.8f, "manor_tunnel.png");
                Debug.Log("[GT] Screenshots written.");
                if (Application.isBatchMode) EditorApplication.Exit(0);
            }
            catch (Exception e) { Debug.LogException(e); if (Application.isBatchMode) EditorApplication.Exit(1); }
        }

        static void Shot(Camera cam, Vector3 pos, Vector3 look, string file)
        {
            cam.transform.position = pos;
            cam.transform.rotation = Quaternion.LookRotation(look - pos);
            var rt = new RenderTexture(1920, 1080, 24, RenderTextureFormat.ARGB32) { antiAliasing = 4 };
            cam.targetTexture = rt;
            cam.Render();
            RenderTexture.active = rt;
            var tex = new Texture2D(1920, 1080, TextureFormat.RGB24, false);
            tex.ReadPixels(new Rect(0, 0, 1920, 1080), 0, 0); tex.Apply();
            File.WriteAllBytes(Path.Combine("Documentation/Screenshots", file), tex.EncodeToPNG());
            cam.targetTexture = null; RenderTexture.active = null;
            Object.DestroyImmediate(rt); Object.DestroyImmediate(tex);
        }
    }
}
