using UnityEngine;

namespace GhostTag.Gameplay
{
    /// <summary>A surface that carries fighters standing on it (rotating discs, shuttling platforms).</summary>
    public interface IMovingSurface
    {
        /// <summary>World velocity (m/s) of the surface at a world point.</summary>
        Vector3 VelocityAt(Vector3 worldPoint);
        /// <summary>Yaw rate (deg/s) applied to riders.</summary>
        float YawRate { get; }
    }

    /// <summary>Gives the angular velocity (deg/s, world axis) of a rotating part, for sweep knock direction.</summary>
    public interface IRotatingPart
    {
        Vector3 WorldAngularVelocityDeg { get; }
        Vector3 Pivot { get; }
    }

    /// <summary>Anything whose pose is a pure function of network time, so every phone agrees without extra traffic.</summary>
    public interface ITimePosed
    {
        void Pose(float time);
    }

    public enum KnockMode { Radial, Sweep, Up }
}
