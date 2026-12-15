using System.Linq;
using Fusion;
using UnityEngine;

namespace GhostTag.Gameplay
{
    /// <summary>Poses everything that moves with network time (ceiling fans, swinging signs…) identically on every phone.</summary>
    public class ArenaSync : NetworkBehaviour
    {
        public static ArenaSync Instance { get; private set; }
        public static bool HasAuthority => Instance == null || Instance.Runner == null || Instance.Runner.IsServer;

        ITimePosed[] _posed;
        static int _posedTick = -1;
        static NetworkRunner _posedRunner;

        void Awake()
        {
            Instance = this;
            _posed = FindObjectsByType<MonoBehaviour>(FindObjectsSortMode.None).OfType<ITimePosed>().ToArray();
            // ghosts glide through secret passages: their layer ignores the passage walls
            Physics.IgnoreLayerCollision(Characters.Fighter.GhostLayer, Characters.Fighter.GhostWallLayer, true);
        }

        void OnDestroy() { if (Instance == this) Instance = null; _posedTick = -1; }

        public static void PoseForTick(NetworkRunner runner)
        {
            var a = Instance;
            if (a == null || a.Object == null || !a.Object.IsValid) return;
            int tick = runner.Tick;
            if (tick == _posedTick && runner == _posedRunner) return;
            _posedTick = tick; _posedRunner = runner;
            foreach (var p in a._posed) p.Pose(tick * runner.DeltaTime);
            if (a._posed.Length > 0) Physics.SyncTransforms();
        }

        public override void FixedUpdateNetwork() => PoseForTick(Runner);
        public override void Render() { foreach (var p in _posed) p.Pose(Runner.LocalRenderTime); }
    }
}
