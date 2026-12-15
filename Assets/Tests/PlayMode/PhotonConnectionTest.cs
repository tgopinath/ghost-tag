using System.Collections;
using System.Threading.Tasks;
using Fusion;
using NUnit.Framework;
using Assert = NUnit.Framework.Assert;
using UnityEngine;
using UnityEngine.TestTools;

namespace GhostTag.Tests
{
    /// <summary>Checks the Fusion App ID works: starts a real host session on Photon Cloud, then shuts it down.</summary>
    public class PhotonConnectionTest
    {
        [UnityTest, Timeout(60000)]
        public IEnumerator HostSessionStartsOnPhotonCloud()
        {
            var settings = Fusion.Photon.Realtime.PhotonAppSettings.Global;
            if (settings == null || string.IsNullOrEmpty(settings.AppSettings.AppIdFusion)) { Assert.Ignore("No Fusion App ID set for this game yet"); yield break; }
            var go = new GameObject("TestRunner");
            var runner = go.AddComponent<NetworkRunner>();
            Task<StartGameResult> start = runner.StartGame(new StartGameArgs
            {
                GameMode = GameMode.Host,
                SessionName = "gt-smoke-" + System.Guid.NewGuid().ToString("N").Substring(0, 8),
                PlayerCount = 6,
            });
            yield return new WaitUntil(() => start.IsCompleted);
            var r = start.Result;
            Debug.Log($"[GT] Photon host start: ok={r.Ok} reason={r.ShutdownReason} region={runner.SessionInfo?.Region}");
            Assert.IsTrue(r.Ok, "Could not start a host on Photon Cloud: " + r.ShutdownReason + " " + r.ErrorMessage);
            var stop = runner.Shutdown();
            yield return new WaitUntil(() => stop.IsCompleted);
            Object.Destroy(go);
        }
    }
}
