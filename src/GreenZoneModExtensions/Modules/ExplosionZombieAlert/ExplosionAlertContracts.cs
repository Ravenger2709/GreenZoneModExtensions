using System;

namespace GreenZone.ModExtensions.Modules.ExplosionZombieAlert
{
    /// <summary>Engine-independent 3D coordinate used by the pure-C# explosion alert coordinator.</summary>
    public readonly struct AlertVec3
    {
        public float X { get; }
        public float Y { get; }
        public float Z { get; }

        public AlertVec3(float x, float y, float z)
        {
            X = x;
            Y = y;
            Z = z;
        }

        public float SqrDistanceTo(AlertVec3 other)
        {
            var dx = X - other.X;
            var dy = Y - other.Y;
            var dz = Z - other.Z;
            return (dx * dx) + (dy * dy) + (dz * dz);
        }
    }

    /// <summary>Axis-aligned bounding box mirroring a <c>LevelNavigation.bounds</c> zombie zone.</summary>
    public readonly struct AlertNavBounds
    {
        public float MinX { get; }
        public float MinY { get; }
        public float MinZ { get; }
        public float MaxX { get; }
        public float MaxY { get; }
        public float MaxZ { get; }

        public AlertNavBounds(float minX, float minY, float minZ, float maxX, float maxY, float maxZ)
        {
            MinX = Math.Min(minX, maxX);
            MinY = Math.Min(minY, maxY);
            MinZ = Math.Min(minZ, maxZ);
            MaxX = Math.Max(minX, maxX);
            MaxY = Math.Max(minY, maxY);
            MaxZ = Math.Max(minZ, maxZ);
        }

        public bool Contains(AlertVec3 p)
        {
            return p.X >= MinX && p.X <= MaxX
                && p.Y >= MinY && p.Y <= MaxY
                && p.Z >= MinZ && p.Z <= MaxZ;
        }

        /// <summary>
        /// Clamps <paramref name="p"/> onto/inside this navmesh box (inset by <paramref name="insetMeters"/>
        /// when the box is wide enough) so zombies run to the closest reachable edge facing an outside blast.
        /// </summary>
        public AlertVec3 ClampTarget(AlertVec3 p, float insetMeters = 0.5f)
        {
            if (Contains(p))
            {
                return p;
            }

            var ix = (MaxX - MinX) > insetMeters * 2f ? insetMeters : 0f;
            var iz = (MaxZ - MinZ) > insetMeters * 2f ? insetMeters : 0f;
            var cx = Math.Max(MinX + ix, Math.Min(MaxX - ix, p.X));
            var cy = Math.Max(MinY, Math.Min(MaxY, p.Y));
            var cz = Math.Max(MinZ + iz, Math.Min(MaxZ - iz, p.Z));
            return new AlertVec3(cx, cy, cz);
        }
    }

    /// <summary>Category of explosive detonation used to select the zombie alert radius.</summary>
    public enum ExplosionAlertKind
    {
        ExplosiveBullet = 0,
        HeavyProjectile = 1,
        VehicleDestruction = 2,
        SplashDamage = 3,
    }

    /// <summary>Platform boundary for broadcasting explosion alerts to Unturned zombies and animals.</summary>
    public interface IExplosionZombieAlertAdapter
    {
        /// <summary>
        /// Alerts animals/zombies around <paramref name="center"/> within <paramref name="radiusMeters"/>,
        /// including zombies in adjacent navmesh regions even when <paramref name="center"/> falls outside
        /// a navmesh box. Returns the number of living zombies alerted.
        /// </summary>
        int BroadcastExplosionAlert(AlertVec3 center, float radiusMeters);
    }
}
