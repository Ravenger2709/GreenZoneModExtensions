using System.Collections.Generic;
using SDG.Unturned;
using UnityEngine;

namespace GreenZone.ModExtensions.Modules.ExplosionZombieAlert
{
    /// <summary>
    /// Strictly public U3-SDK adapter (zero Harmony, zero reflection) that alerts living zombies across
    /// all nearby <see cref="ZombieManager.regions"/> within <c>radiusMeters</c>, clamping outside blast
    /// points into each region's <see cref="LevelNavigation.bounds"/> so blasts just outside a POI's
    /// navmesh box still attract town zombies to the edge facing the explosion.
    /// </summary>
    internal sealed class UnturnedExplosionZombieAlertAdapter : IExplosionZombieAlertAdapter
    {
        public int BroadcastExplosionAlert(AlertVec3 center, float radiusMeters)
        {
            var pos = new Vector3(center.X, center.Y, center.Z);

            // Standard engine alert (handles animals + in-bound zombies)
            AlertTool.alert(pos, radiusMeters);

            var regions = ZombieManager.regions;
            if (regions == null || regions.Length == 0)
            {
                return 0;
            }

            var boundsList = LevelNavigation.bounds;
            var sqrRadius = radiusMeters * radiusMeters;
            var alertedCount = 0;

            for (var regionIndex = 0; regionIndex < regions.Length; regionIndex++)
            {
                var region = regions[regionIndex];
                if (region == null)
                {
                    continue;
                }

                var zombies = region.zombies;
                if (zombies == null || zombies.Count == 0)
                {
                    continue;
                }

                var targetPos = pos;
                if (boundsList != null && regionIndex < boundsList.Count)
                {
                    var navBounds = boundsList[regionIndex];
                    if (!navBounds.Contains(pos))
                    {
                        var clamped = new AlertNavBounds(
                            navBounds.min.x, navBounds.min.y, navBounds.min.z,
                            navBounds.max.x, navBounds.max.y, navBounds.max.z).ClampTarget(center);
                        targetPos = new Vector3(clamped.X, clamped.Y, clamped.Z);
                    }
                }

                for (var zIdx = 0; zIdx < zombies.Count; zIdx++)
                {
                    var zombie = zombies[zIdx];
                    if (zombie == null || zombie.isDead || zombie.transform == null)
                    {
                        continue;
                    }

                    if ((zombie.transform.position - pos).sqrMagnitude > sqrRadius)
                    {
                        continue;
                    }

                    zombie.alert(targetPos, true);
                    alertedCount++;
                }
            }

            return alertedCount;
        }
    }
}
