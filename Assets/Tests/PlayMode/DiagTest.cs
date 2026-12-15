using System.Collections;
using System.Linq;
using Fusion;
using GhostTag.Gameplay;
using GhostTag.Net;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace GhostTag.Tests
{
    /// <summary>In-game screenshots of a real bot round (run by name).</summary>
    [Category("Diag"), Explicit("screenshots; run by name")]
    public class DiagTest
    {
        [UnityTest]
        public IEnumerator CaptureInGame()
        {
            NetSession.StayOnShutdown = true;
            var start = NetSession.Begin(GameMode.Single);
            yield return new WaitUntil(() => start.IsCompleted);
            yield return new WaitUntil(() => MatchManager.Instance != null && MatchManager.Instance.IsReady && MatchManager.Instance.Fighters.Count == 6);
            var m = MatchManager.Instance;
            yield return new WaitForSeconds(1.5f);
            yield return Shot("manor_ingame_countdown.png");
            yield return new WaitUntil(() => m.State == MatchManager.Phase.Playing);
            var cam = Object.FindAnyObjectByType<FollowCamera>();
            float[] times = { 12f, 30f, 55f, 80f };
            for (int i = 0; i < times.Length; i++)
            {
                yield return new WaitUntil(() => m.Elapsed >= times[i] || m.State != MatchManager.Phase.Playing);
                // frame the closest ghost-human pair (the action)
                var ghosts = m.Fighters.Where(f => f.IsGhost).ToList(); var humans = m.Fighters.Where(f => f.IsHuman).ToList();
                var pair = ghosts.SelectMany(g => humans.Select(h => (g, h))).OrderBy(p => Vector3.Distance(p.g.transform.position, p.h.transform.position)).FirstOrDefault();
                if (cam != null && pair.g != null) cam.OverrideTarget = pair.g.transform;
                yield return new WaitForSeconds(0.8f);
                yield return Shot($"manor_ingame_{i + 1}.png");
            }
            var stop = NetSession.Current.Runner.Shutdown();
            yield return new WaitUntil(() => stop.IsCompleted);
        }

        [UnityTest]
        public IEnumerator GhostDiag()
        {
            NetSession.StayOnShutdown = true;
            MatchManager.ForceGhostSlot = 1;   // a bot starts as the ghost
            var start = NetSession.Begin(GameMode.Single);
            yield return new WaitUntil(() => start.IsCompleted);
            yield return new WaitUntil(() => MatchManager.Instance != null && MatchManager.Instance.IsReady && MatchManager.Instance.Fighters.Count == 6);
            var m = MatchManager.Instance;
            yield return new WaitUntil(() => m.State == MatchManager.Phase.Playing);
            float next = 0;
            while (m.State == MatchManager.Phase.Playing && m.Elapsed < 150)
            {
                if (m.Elapsed >= next)
                {
                    next += 10;
                    var line = $"[GT] t={m.Elapsed:0} ";
                    foreach (var g in m.Fighters.Where(f => f.IsGhost))
                    {
                        var near = m.Fighters.Where(f => f.IsHuman).OrderBy(h => Vector3.Distance(h.transform.position, g.transform.position)).FirstOrDefault();
                        line += $"| ghost {g.Net.Name} at {g.transform.position} stuns={g.S.Stuns} stun={g.StunRemaining:0.0} speed={g.PlanarSpeed:0.0} nearest human {(near ? Vector3.Distance(near.transform.position, g.transform.position).ToString("0.0") : "-")} ";
                    }
                    Debug.Log(line);
                }
                yield return null;
            }
            var stop = NetSession.Current.Runner.Shutdown();
            yield return new WaitUntil(() => stop.IsCompleted);
        }

        static IEnumerator Shot(string file)
        {
            yield return null;
            var cam = Camera.main;
            var canvases = Object.FindObjectsByType<Canvas>(FindObjectsSortMode.None);
            foreach (var c in canvases) { c.renderMode = RenderMode.ScreenSpaceCamera; c.worldCamera = cam; c.planeDistance = 1f; }
            Canvas.ForceUpdateCanvases();
            var rt = new RenderTexture(1920, 1080, 24, RenderTextureFormat.ARGB32) { antiAliasing = 4 };
            cam.targetTexture = rt; cam.Render();
            RenderTexture.active = rt;
            var tex = new Texture2D(1920, 1080, TextureFormat.RGB24, false);
            tex.ReadPixels(new Rect(0, 0, 1920, 1080), 0, 0); tex.Apply();
            cam.targetTexture = null; RenderTexture.active = null;
            foreach (var c in canvases) c.renderMode = RenderMode.ScreenSpaceOverlay;
            System.IO.Directory.CreateDirectory("Documentation/Screenshots");
            System.IO.File.WriteAllBytes("Documentation/Screenshots/" + file, tex.EncodeToPNG());
            Debug.Log($"[GT] Captured {file}");
            Object.Destroy(tex); rt.Release();
        }
    }
}
