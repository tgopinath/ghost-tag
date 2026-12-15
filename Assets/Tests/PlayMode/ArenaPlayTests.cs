using System.Collections;
using System.Linq;
using Fusion;
using GhostTag.Characters;
using GhostTag.Gameplay;
using GhostTag.Net;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.TestTools;
using Assert = NUnit.Framework.Assert;

namespace GhostTag.Tests
{
    /// <summary>Boots the manor through Fusion (Single mode = offline, same code as online) and plays it.</summary>
    public class ArenaPlayTests
    {
        [UnitySetUp]
        public IEnumerator Load()
        {
            Time.timeScale = 1;
            NetSession.StayOnShutdown = true;
            MatchManager.ForceGhostSlot = 1;   // a bot starts as the ghost (the test player stands still)
            var start = NetSession.Begin(GameMode.Single);
            yield return new WaitUntil(() => start.IsCompleted);
            Assert.IsTrue(start.Result.Ok, "Offline session failed: " + start.Result.ShutdownReason);
            float limit = Time.realtimeSinceStartup + 20f;
            yield return new WaitUntil(() => (MatchManager.Instance != null && MatchManager.Instance.IsReady && MatchManager.Instance.Fighters.Count == 6) || Time.realtimeSinceStartup > limit);
            Assert.IsTrue(MatchManager.Instance != null && MatchManager.Instance.Fighters.Count == 6, "Manor didn't start with 6 players within 20 s");
        }

        [UnityTearDown]
        public IEnumerator Reset()
        {
            Time.timeScale = 1;
            PlayerInputSource.Clear();
            if (NetSession.Current != null) { var stop = NetSession.Current.Runner.Shutdown(); yield return new WaitUntil(() => stop.IsCompleted); }
            UnityEngine.SceneManagement.SceneManager.LoadScene(NetSession.MenuSceneName);
            yield return null; yield return null;
        }

        static IEnumerator WaitForPlaying(MatchManager m)
        {
            float limit = Time.realtimeSinceStartup + 15f;
            yield return new WaitUntil(() => m.State == MatchManager.Phase.Playing || Time.realtimeSinceStartup > limit);
            Assert.AreEqual(MatchManager.Phase.Playing, m.State, "Countdown never finished");
        }

        [UnityTest]
        public IEnumerator SpawnsTwoGhostsAndFourHumans()
        {
            var m = MatchManager.Instance;
            Assert.AreEqual(MatchManager.Phase.Countdown, m.State);
            Assert.NotNull(m.Player, "local player's character");
            Assert.AreEqual(2, m.GhostCount, "two starting ghosts in a full room");
            Assert.AreEqual(4, m.HumansLeft);
            Assert.IsTrue(m.Fighters.All(f => f.S.Battery > 0.99f), "full flashlight batteries");
            Assert.Greater(NavMesh.CalculateTriangulation().vertices.Length, 100, "NavMesh baked into the manor");
            yield return WaitForPlaying(m);
        }

        [UnityTest]
        public IEnumerator PlayerMovesWithTouchJoystick()
        {
            var m = MatchManager.Instance;
            yield return WaitForPlaying(m);
            var start = m.Player.transform.position;
            PlayerInputSource.TouchMove = new Vector2(1, 0);
            yield return new WaitForSeconds(0.6f);
            PlayerInputSource.TouchMove = Vector2.zero;
            if (Vector3.Distance(start, m.Player.transform.position) < 1.5f)
            {   // spawned against a wall? try the other way
                start = m.Player.transform.position; PlayerInputSource.TouchMove = new Vector2(-1, 0);
                yield return new WaitForSeconds(0.6f); PlayerInputSource.TouchMove = Vector2.zero;
            }
            Assert.Greater(Vector3.Distance(start, m.Player.transform.position), 1.5f);
            Assert.Greater(m.Player.transform.position.y, -1f, "stays on the floor");
        }

        /// <summary>A ghost touching a human turns them into a ghost; a flashlight held on a ghost stuns it.</summary>
        [UnityTest]
        public IEnumerator CaptureConvertsAndFlashlightStuns()
        {
            var m = MatchManager.Instance;
            yield return WaitForPlaying(m);
            var ghost = m.Fighters.First(f => f.IsGhost);
            var humans = m.Fighters.Where(f => f.IsHuman && f.Net.IsBot).Take(2).ToArray();
            // the test drives everyone: all bots stand still
            foreach (var f in m.Fighters) f.Net.ScriptedInput = new Scripted();

            // capture: put the ghost right next to a human in the hall
            Teleport(humans[0], new Vector3(2.5f * 2.2f, 0.1f, 2f * 2.2f), 0);
            Teleport(ghost, new Vector3(2.5f * 2.2f + 0.7f, 0.1f, 2f * 2.2f), 0);
            yield return new WaitForSeconds(0.4f);
            Assert.IsTrue(humans[0].IsGhost, "touched human became a ghost");
            Assert.GreaterOrEqual(ghost.S.Captures, 1);

            // stun: a human facing a ghost 3 m away, holding the light
            var shiner = humans[1];
            Teleport(shiner, new Vector3(-3f * 2.2f, 0.1f, 1f * 2.2f), 0);       // living room, facing +z
            Teleport(ghost, new Vector3(-3f * 2.2f, 0.1f, 1f * 2.2f + 3f), 180);
            shiner.Net.ScriptedInput = new Scripted { Light = true };
            float limit = Time.realtimeSinceStartup + 3f;
            yield return new WaitUntil(() => ghost.StunRemaining > 0 || Time.realtimeSinceStartup > limit);
            Assert.Greater(ghost.StunRemaining, 0f, "flashlight stunned the ghost");
            Assert.Less(shiner.S.Battery, 1f, "the light used battery");
        }

        class Scripted : IFighterInput
        {
            public bool Light;
            public FighterCommand Read(Fighter self, float dt) => new FighterCommand { Light = Light };
        }

        static void Teleport(Fighter f, Vector3 pos, float yaw)
        {
            var ncc = f.GetComponent<Fusion.NetworkCharacterController>();
            ncc.Teleport(pos, Quaternion.Euler(0, yaw, 0));
            var s = f.Net.State; s.MoveVel = Vector3.zero; s.KnockVel = Vector3.zero; s.DashTimer = 0; f.Net.State = s;
        }

        [UnityTest]
        public IEnumerator RoundEndsWithAResult()
        {
            var m = MatchManager.Instance;
            GhostTag.Audio.GameAudio.Played.Clear();
            float limit = Time.realtimeSinceStartup + 200f;
            yield return new WaitUntil(() => m.State == MatchManager.Phase.Results || Time.realtimeSinceStartup > limit);
            Assert.AreEqual(MatchManager.Phase.Results, m.State, "No result after 200 s");
            yield return null; yield return null;
            Debug.Log($"[GT] Result: {(m.GhostsWon ? "ghosts won" : m.Survivors + " humans survived")} after {m.Elapsed:0} s; ghosts {m.GhostCount}");
            var played = GhostTag.Audio.GameAudio.Played;
            Debug.Log("[GT] Sounds played: " + string.Join(", ", played.OrderBy(x => x)) + " | music: " + GhostTag.Audio.GameAudio.CurrentMusic?.name);
            foreach (var need in new[] { "GT_Count", "GT_Go" }) Assert.IsTrue(played.Contains(need), "missing sound " + need);
            Assert.IsTrue(played.Contains(m.LocalWon ? "GT_Victory" : "GT_Defeat"), "end-of-round jingle");
            Assert.AreEqual("GT_Battle", GhostTag.Audio.GameAudio.CurrentMusic?.name);
        }
    }

}
