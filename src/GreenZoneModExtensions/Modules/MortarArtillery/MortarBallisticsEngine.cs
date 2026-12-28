using System;
using System.Collections.Generic;

namespace GreenZone.ModExtensions.Modules.MortarArtillery
{
    /// <summary>
    /// Pure deterministic Arma 2 OA-style mortar ballistics, map-scale range adaptation,
    /// grid-click projection, CEP dispersion, and dotted trajectory sampler.
    /// </summary>
    public static class MortarBallisticsEngine
    {
        private const float ReferenceMapSizeMeters = 2048f;

        /// <summary>
        /// Computes map-scale-adapted minimum and maximum firing ranges so mortars feel balanced on
        /// Small (512m), Medium (1024m), Large (2048m), and Insane (4096m) Unturned levels.
        /// </summary>
        public static void ComputeEffectiveRangeBounds(
            MortarVehicleProfile profile,
            float mapSizeMeters,
            out float minRangeMeters,
            out float maxRangeMeters)
        {
            var baseMin = Math.Max(25f, profile.MinRangeMeters);
            var baseMax = Math.Max(baseMin + 50f, profile.MaxRangeMeters);

            if (!profile.AutoScaleToMapSize || mapSizeMeters <= 0f)
            {
                minRangeMeters = baseMin;
                maxRangeMeters = baseMax;
                return;
            }

            // Smooth square-root-blended scaling so 512m maps get ~550m max range, 2048m gets 1200m, 4096m gets ~1950m.
            var ratio = mapSizeMeters / ReferenceMapSizeMeters;
            var scale = (float)Math.Pow(Math.Max(0.25f, Math.Min(3.0f, ratio)), 0.72);
            minRangeMeters = Math.Max(40f, baseMin * scale);
            maxRangeMeters = Math.Min(mapSizeMeters * 0.85f, Math.Max(minRangeMeters + 80f, baseMax * scale));
        }

        /// <summary>Creates a square viewport centered on the mortar showing 100% of the outer firing ring plus margin.</summary>
        public static MortarMapViewport CreateViewport(MortarVehicleProfile profile, Vec2 mortarWorldPos, float mapSizeMeters)
        {
            ComputeEffectiveRangeBounds(profile, mapSizeMeters, out var minR, out var maxR);
            return new MortarMapViewport
            {
                CenterWorld = mortarWorldPos,
                HalfExtentMeters = maxR * 1.12f,
                MapSizeMeters = mapSizeMeters > 0f ? mapSizeMeters : ReferenceMapSizeMeters,
                EffectiveMinRangeMeters = minR,
                EffectiveMaxRangeMeters = maxR
            };
        }

        /// <summary>Converts a clicked cell <c>(row, col)</c> in the <c>24x24</c> button grid to Unturned world <c>(X, Z)</c>.</summary>
        public static Vec2 GridCellToWorld(MortarMapViewport viewport, int row, int col, int gridRows, int gridCols)
        {
            var cols = Math.Max(1, gridCols);
            var rows = Math.Max(1, gridRows);
            var clampedCol = Math.Max(0, Math.Min(cols - 1, col));
            var clampedRow = Math.Max(0, Math.Min(rows - 1, row));

            var u = (clampedCol + 0.5f) / cols; // 0 = west (-X), 1 = east (+X)
            var v = (clampedRow + 0.5f) / rows; // 0 = north (+Z), 1 = south (-Z)

            var worldX = viewport.CenterWorld.X + ((u * 2f) - 1f) * viewport.HalfExtentMeters;
            var worldZ = viewport.CenterWorld.Z + (1f - (v * 2f)) * viewport.HalfExtentMeters;
            return new Vec2(worldX, worldZ);
        }

        /// <summary>Converts a world <c>(X, Z)</c> coordinate to normalized image coordinates <c>(u, v)</c> in <c>[0..1]</c>.</summary>
        public static void WorldToViewportUv(MortarMapViewport viewport, Vec2 worldPos, out float u, out float v)
        {
            var half = Math.Max(1f, viewport.HalfExtentMeters);
            u = (((worldPos.X - viewport.CenterWorld.X) / half) + 1f) * 0.5f;
            v = (1f - ((worldPos.Z - viewport.CenterWorld.Z) / half)) * 0.5f;
        }

        /// <summary>
        /// Projects a world <c>(X, Z)</c> coordinate onto the discrete <c>(row, col)</c> grid cell.
        /// Returns <see langword="false"/> if the point lies outside the viewport bounds.
        /// </summary>
        public static bool TryWorldToGridCell(
            MortarMapViewport viewport,
            Vec2 worldPos,
            int gridRows,
            int gridCols,
            out int row,
            out int col)
        {
            row = 0;
            col = 0;
            if (viewport == null || gridRows <= 0 || gridCols <= 0)
            {
                return false;
            }

            WorldToViewportUv(viewport, worldPos, out var u, out var v);
            if (u < 0f || u >= 1f || v < 0f || v >= 1f)
            {
                return false;
            }

            col = Math.Max(0, Math.Min(gridCols - 1, (int)Math.Floor(u * gridCols)));
            row = Math.Max(0, Math.Min(gridRows - 1, (int)Math.Floor(v * gridRows)));
            return true;
        }

        /// <summary>
        /// Computes integer Bresenham line cells from <c>(r0, c0)</c> to <c>(r1, c1)</c>
        /// for rendering native dotted trajectories on the 24×24 tactical uGUI radar.
        /// </summary>
        public static List<(int Row, int Col)> ComputeBresenhamLine(int r0, int c0, int r1, int c1)
        {
            var result = new List<(int Row, int Col)>(24);
            var x0 = c0;
            var y0 = r0;
            var dx = Math.Abs(c1 - x0);
            var sx = x0 < c1 ? 1 : -1;
            var dy = -Math.Abs(r1 - y0);
            var sy = y0 < r1 ? 1 : -1;
            var err = dx + dy;

            for (var guard = 0; guard < 128; guard++)
            {
                result.Add((y0, x0));
                if (x0 == c1 && y0 == r1)
                {
                    break;
                }

                var e2 = 2 * err;
                if (e2 >= dy)
                {
                    err += dy;
                    x0 += sx;
                }

                if (e2 <= dx)
                {
                    err += dx;
                    y0 += sy;
                }
            }

            return result;
        }

        /// <summary>Validates target range and calculates high-angle mortar ETA, azimuth, and dotted trajectory waypoints.</summary>
        public static MortarFiringSolution ComputeFiringSolution(
            MortarVehicleProfile profile,
            MortarMapViewport viewport,
            Vec2 targetWorld)
        {
            var origin = viewport.CenterWorld;
            var delta = targetWorld - origin;
            var dist = delta.Magnitude;

            // Compass azimuth: 0° = North (+Z), 90° = East (+X), 180° = South (-Z), 270° = West (-X).
            var azDeg = dist > 1e-3f
                ? (float)((Math.Atan2(delta.X, delta.Z) * (180.0 / Math.PI) + 360.0) % 360.0)
                : 0f;

            if (dist < viewport.EffectiveMinRangeMeters)
            {
                return new MortarFiringSolution
                {
                    IsValid = false,
                    ValidationError = $"Target too close ({dist:F0}m < min {viewport.EffectiveMinRangeMeters:F0}m).",
                    OriginWorld = origin,
                    TargetWorld = targetWorld,
                    DistanceMeters = dist,
                    AzimuthDegrees = azDeg
                };
            }

            if (dist > viewport.EffectiveMaxRangeMeters)
            {
                return new MortarFiringSolution
                {
                    IsValid = false,
                    ValidationError = $"Target out of range ({dist:F0}m > max {viewport.EffectiveMaxRangeMeters:F0}m).",
                    OriginWorld = origin,
                    TargetWorld = targetWorld,
                    DistanceMeters = dist,
                    AzimuthDegrees = azDeg
                };
            }

            var span = Math.Max(1f, viewport.EffectiveMaxRangeMeters - viewport.EffectiveMinRangeMeters);
            var normRange = Math.Max(0f, Math.Min(1f, (dist - viewport.EffectiveMinRangeMeters) / span));
            var eta = profile.MinFlightTimeSeconds + (normRange * Math.Max(1f, profile.MaxFlightTimeSeconds - profile.MinFlightTimeSeconds));

            // Sample 24 evenly spaced dotted-line waypoints between mortar and target.
            const int dotCount = 24;
            var points = new List<Vec2>(dotCount + 1);
            for (var i = 0; i <= dotCount; i++)
            {
                var t = i / (float)dotCount;
                points.Add(origin + (delta * t));
            }

            return new MortarFiringSolution
            {
                IsValid = true,
                OriginWorld = origin,
                TargetWorld = targetWorld,
                DistanceMeters = dist,
                AzimuthDegrees = azDeg,
                FlightTimeSeconds = eta,
                DottedTrajectoryWorldPoints = points
            };
        }

        /// <summary>Applies realistic circular error probable (CEP) scatter to the aimed mortar impact point.</summary>
        public static Vec2 ApplyCepScatter(Vec2 aimedTarget, float cepRadiusMeters, float randomAngle01, float randomRadius01)
        {
            if (cepRadiusMeters <= 0f)
            {
                return aimedTarget;
            }

            var angle = randomAngle01 * (float)(Math.PI * 2.0);
            var radius = (float)Math.Sqrt(Math.Max(0f, Math.Min(1f, randomRadius01))) * cepRadiusMeters;
            return new Vec2(
                aimedTarget.X + (float)Math.Cos(angle) * radius,
                aimedTarget.Z + (float)Math.Sin(angle) * radius);
        }
    }
}
