using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Fusion;
using Fusion.Sockets;
using GhostTag.Characters;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace GhostTag.Net
{
    /// <summary>
    /// Owns the Fusion NetworkRunner for one match.
    /// Quick Play = AutoHostOrClient: join any open Ghost Tag room, or host one (that phone is the authority).
    /// Offline = Single mode: the same game code with no connection.
    /// Leaving or losing the host returns to the menu.
    /// </summary>
    public class NetSession : MonoBehaviour, INetworkRunnerCallbacks
    {
        public const string ArenaScenePath = "Assets/Scenes/GameMaps/Manor.unity";
        public const string MenuSceneName = "Menu";
        public const int MaxPlayers = 6;

        public static NetSession Current { get; private set; }
        public static string LastError { get; private set; }
        /// <summary>Humans the host waits for before the first round (test hosts use -kkWaitFor N).</summary>
        public static int RequiredHumans = 1;
        /// <summary>Set by tests: don't load the menu after shutdown.</summary>
        public static bool StayOnShutdown;

        public NetworkRunner Runner { get; private set; }
        public GameMode Mode { get; private set; }

        public static async Task<StartGameResult> Begin(GameMode mode, string sessionName = null)
        {
            if (Current != null) await Current.Runner.Shutdown();
            LastError = null;
            PlayerInputSource.Clear();

            var go = new GameObject("NetSession");
            DontDestroyOnLoad(go);
            var s = go.AddComponent<NetSession>();
            s.Mode = mode;
            s.Runner = go.AddComponent<NetworkRunner>();
            s.Runner.ProvideInput = true;
            s.Runner.AddCallbacks(s);
            var sceneManager = go.AddComponent<NetworkSceneManagerDefault>();
            Current = s;

            var scene = new NetworkSceneInfo();
            int index = SceneUtility.GetBuildIndexByScenePath(ArenaScenePath);
            if (index >= 0) scene.AddSceneRef(SceneRef.FromIndex(index), LoadSceneMode.Single);

            var result = await s.Runner.StartGame(new StartGameArgs
            {
                GameMode = mode,
                SessionName = sessionName,
                PlayerCount = MaxPlayers,
                Scene = scene,
                SceneManager = sceneManager,
            });
            Debug.Log($"[GT] StartGame {mode} session='{s.Runner.SessionInfo?.Name}' ok={result.Ok} {result.ShutdownReason} {result.ErrorMessage}");
            if (!result.Ok)
            {
                LastError = Friendly(result.ShutdownReason);
                if (Current == s) Current = null;
                if (go != null) Destroy(go);
            }
            return result;
        }

        public static void Leave()
        {
            if (Current != null && Current.Runner != null) _ = Current.Runner.Shutdown();
            else if (!StayOnShutdown) SceneManager.LoadScene(MenuSceneName);
        }

        static string Friendly(ShutdownReason r) => r switch
        {
            ShutdownReason.GameIsFull => "That room is full. Try again.",
            ShutdownReason.GameNotFound => "Room not found.",
            ShutdownReason.DisconnectedByPluginLogic or ShutdownReason.ConnectionRefused or ShutdownReason.GameClosed => "The host closed the room.",
            ShutdownReason.MaxCcuReached => "Too many players online right now. Try again soon.",
            ShutdownReason.PhotonCloudTimeout or ShutdownReason.ConnectionTimeout => "No connection. Check your internet.",
            ShutdownReason.InvalidAuthentication or ShutdownReason.CustomAuthenticationFailed => "Online play isn't set up correctly.",
            _ => "Couldn't connect (" + r + ")."
        };

        void Update() => PlayerInputSource.Poll();

        // ---------------------------------------------------------------- callbacks
        public void OnInput(NetworkRunner runner, NetworkInput input) => input.Set(PlayerInputSource.Consume());

        public void OnShutdown(NetworkRunner runner, ShutdownReason reason)
        {
            Debug.Log($"[GT] Session ended: {reason}");
            if (reason != ShutdownReason.Ok) LastError = Friendly(reason);
            if (Current == this) Current = null;
            Destroy(gameObject);
            if (!StayOnShutdown && Application.CanStreamedLevelBeLoaded(MenuSceneName)) SceneManager.LoadScene(MenuSceneName);
        }

        public void OnDisconnectedFromServer(NetworkRunner runner, NetDisconnectReason reason)
        {
            LastError = "Lost connection to the host.";
            _ = runner.Shutdown();
        }

        public void OnPlayerJoined(NetworkRunner runner, PlayerRef player) { }
        public void OnPlayerLeft(NetworkRunner runner, PlayerRef player) { }
        public void OnObjectExitAOI(NetworkRunner runner, NetworkObject obj, PlayerRef player) { }
        public void OnObjectEnterAOI(NetworkRunner runner, NetworkObject obj, PlayerRef player) { }
        public void OnInputMissing(NetworkRunner runner, PlayerRef player, NetworkInput input) { }
        public void OnConnectedToServer(NetworkRunner runner) { }
        public void OnConnectRequest(NetworkRunner runner, NetworkRunnerCallbackArgs.ConnectRequest request, byte[] token) { }
        public void OnConnectFailed(NetworkRunner runner, NetAddress remoteAddress, NetConnectFailedReason reason) => LastError = "Couldn't reach the host.";
        public void OnUserSimulationMessage(NetworkRunner runner, SimulationMessagePtr message) { }
        public void OnSessionListUpdated(NetworkRunner runner, List<SessionInfo> sessionList) { }
        public void OnCustomAuthenticationResponse(NetworkRunner runner, Dictionary<string, object> data) { }
        public void OnHostMigration(NetworkRunner runner, HostMigrationToken hostMigrationToken) { }
        public void OnReliableDataReceived(NetworkRunner runner, PlayerRef player, ReliableKey key, ReadOnlySpan<byte> data) { }
        public void OnReliableDataProgress(NetworkRunner runner, PlayerRef player, ReliableKey key, float progress) { }
        public void OnSceneLoadDone(NetworkRunner runner) { }
        public void OnSceneLoadStart(NetworkRunner runner) { }

        // ---------------------------------------------------------------- headless host for automated two-device tests
        // Standalone build started with:  -kkHost <sessionName>
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void AutoHostFromCommandLine()
        {
            var args = Environment.GetCommandLineArgs();
            int i = Array.IndexOf(args, "-kkHost");
            if (i < 0 || i + 1 >= args.Length) return;
            Application.targetFrameRate = 60;
            int w = Array.IndexOf(args, "-kkWaitFor");
            if (w >= 0 && w + 1 < args.Length && int.TryParse(args[w + 1], out var n)) RequiredHumans = n;
            Debug.Log($"[GT] Auto-hosting session {args[i + 1]} (waiting for {RequiredHumans} player(s))");
            _ = Begin(GameMode.Host, args[i + 1]);
        }
    }
}
