// Is the aim on the target? A real ray from the eye against the real shape. The target's centre is one unit away.
using System;
using System.Collections.Generic;

namespace AimTrainer.Core
{
    /// <summary>Angles on the sphere. World axes: x right, y up, z forward; yaw 0 pitch 0 looks along z.</summary>
    internal static class Geo
    {
        public const double Rad = Math.PI / 180;

        /// <summary>True angle between two aim directions, in degrees. Exact for tiny angles too (haversine).</summary>
        public static double Dist(double yaw1, double pitch1, double yaw2, double pitch2)
        {
            double a = Math.Sin((pitch2 - pitch1) * Rad / 2), b = Math.Sin((yaw2 - yaw1) * Rad / 2);
            double h = a * a + Math.Cos(pitch1 * Rad) * Math.Cos(pitch2 * Rad) * b * b;
            return 2 * Math.Asin(Math.Min(1, Math.Sqrt(h))) / Rad;
        }

        public static double Cos(double deg) { return Math.Cos(deg * Rad); }
    }

    public static class Hit
    {
        /// <summary>
        /// Ball: an angle of radiusDeg around the centre. Square: turned to face the eye. Cube: aligned with the world, so
        /// off to the side you see it at an angle. The half edge of both is distance x tan(radius).
        /// </summary>
        public static bool Contains(TargetShape shape, double targetYaw, double targetPitch, double radiusDeg,
            double aimYaw, double aimPitch)
        {
            if (shape == TargetShape.Ball) return Geo.Dist(targetYaw, targetPitch, aimYaw, aimPitch) <= radiusDeg;
            double cp = Math.Cos(aimPitch * Geo.Rad);
            return Ray(shape, targetYaw, targetPitch, radiusDeg,
                cp * Math.Sin(aimYaw * Geo.Rad), Math.Sin(aimPitch * Geo.Rad), cp * Math.Cos(aimYaw * Geo.Rad));
        }

        /// <summary>
        /// The body below a head of the given radius: an upright board that faces the player, seen at the head's distance. All
        /// numbers are in half edges of a square head: half width of the shoulders, height of their top and of their outer
        /// corners, half width of the feet. Draw3D.Body draws exactly this.
        /// </summary>
        public const double BodyHalf = 1.9, BodyNeck = 1.1, BodyTop = -0.85, BodyShoulder = -1.65, BodyFootHalf = 1.15;
        /// <summary>The floor under the figure, as a share of its distance: it stands 8 m away, with the eye 1.7 m above the floor.</summary>
        const double Floor = 1.7 / 8;

        /// <summary>Height of the feet in half edges of the head, below 0. They are on the floor whatever size the head is.</summary>
        /// <param name="tall">LiveTarget.Tall</param>
        public static double BodyFoot(double headPitch, double radiusDeg, double tall = 0)
        {
            double p = headPitch * Geo.Rad;
            if (tall > 0) return Math.Min(BodyShoulder - 1, -tall - Math.Sin(p) / Math.Tan(radiusDeg * Geo.Rad));
            return Math.Min(BodyShoulder - 1, -(Floor * Math.Cos(p) + Math.Sin(p)) / Math.Tan(radiusDeg * Geo.Rad));
        }

        public static bool OnBody(double headYaw, double headPitch, double radiusDeg, double aimYaw, double aimPitch, double tall = 0)
        {
            double half = Math.Tan(radiusDeg * Geo.Rad), turn = (aimYaw - headYaw) * Geo.Rad, depth = Math.Cos(turn);
            if (depth <= 1e-9 || Math.Abs(aimPitch) > 89.9) return false;
            double far = Math.Cos(headPitch * Geo.Rad);     // to the board, along the floor
            double x = Math.Abs(far * Math.Tan(turn)) / half, y = (far * Math.Tan(aimPitch * Geo.Rad) / depth - Math.Sin(headPitch * Geo.Rad)) / half;
            double foot = BodyFoot(headPitch, radiusDeg, tall);
            if (y > BodyTop || y < foot) return false;
            return y > BodyShoulder ? x <= BodyNeck + (BodyHalf - BodyNeck) * (BodyTop - y) / (BodyTop - BodyShoulder)
                : x <= BodyHalf + (BodyFootHalf - BodyHalf) * (BodyShoulder - y) / (BodyShoulder - foot);
        }

        /// <summary>How far the shoulders reach to each side of the middle, in degrees of yaw. The board is upright, so this is exact.</summary>
        public static double BodyReach(double headPitch, double radiusDeg)
        {
            return Math.Atan(BodyHalf * Math.Tan(radiusDeg * Geo.Rad) / Math.Cos(headPitch * Geo.Rad)) / Geo.Rad;
        }

        /// <summary>True when a wall is in the way of this aim direction.</summary>
        public static bool Covered(List<Occluder> walls, double aimYaw, double aimPitch)
        {
            for (int i = 0; i < walls.Count; i++)
            {
                Occluder w = walls[i];
                if (aimPitch < w.PitchBottom || aimPitch > w.PitchTop) continue;
                if (w.Spherical)
                {
                    if (Geo.Dist(w.CentreYaw, w.CentrePitch, aimYaw, aimPitch) <= w.Radius) return true;
                    continue;
                }
                double middle = (w.YawLeft + (double)w.YawRight) / 2, off = aimYaw - middle;
                off -= 360 * Math.Round(off / 360);
                if (Math.Abs(off) <= (w.YawRight - (double)w.YawLeft) / 2) return true;
            }
            return false;
        }

        /// <summary>How far the target's outline reaches to one side (1 right, -1 left) of its centre, in degrees of yaw.</summary>
        internal static double Reach(TargetShape shape, double yaw, double pitch, double radiusDeg, int side)
        {
            double sp = Math.Sin(pitch * Geo.Rad), cp = Math.Cos(pitch * Geo.Rad), most = 0;
            for (int a = -60; a <= 60; a += 10)
            {
                double dir = side > 0 ? a : 180 - a;
                double e = Hit.EdgeDeg(shape, yaw, pitch, radiusDeg, dir) * Geo.Rad, d = dir * Geo.Rad;
                double x = Math.Sin(e) * Math.Cos(d), z = cp * Math.Cos(e) - sp * Math.Sin(e) * Math.Sin(d);
                most = Math.Max(most, side * Math.Atan2(x, z) / Geo.Rad);
            }
            return most;
        }

        static bool Ray(TargetShape shape, double yaw, double pitch, double radiusDeg, double dx, double dy, double dz)
        {
            double half = Math.Tan(radiusDeg * Geo.Rad);
            double sy = Math.Sin(yaw * Geo.Rad), cy = Math.Cos(yaw * Geo.Rad);
            double sp = Math.Sin(pitch * Geo.Rad), cp = Math.Cos(pitch * Geo.Rad);
            double cx = cp * sy, cyy = sp, cz = cp * cy;
            if (shape == TargetShape.Square)
            {
                double depth = dx * cx + dy * cyy + dz * cz;
                if (depth <= 1e-9) return false;
                double right = dx * cy - dz * sy;
                double up = -dx * sp * sy + dy * cp - dz * sp * cy;
                return Math.Abs(right) <= half * depth && Math.Abs(up) <= half * depth;
            }
            double near = 0, far = double.MaxValue;
            return Slab(cx, dx, half, ref near, ref far) && Slab(cyy, dy, half, ref near, ref far)
                && Slab(cz, dz, half, ref near, ref far);
        }

        static bool Slab(double c, double d, double half, ref double near, ref double far)
        {
            if (Math.Abs(d) < 1e-12) return Math.Abs(c) <= half;
            double a = (c - half) / d, b = (c + half) / d;
            if (a > b) { double t = a; a = b; b = t; }
            if (a > near) near = a;
            if (b < far) far = b;
            return near <= far;
        }

        /// <summary>
        /// Angle from the target's centre to its outline in one direction as the player sees it: 0 right, 90 up, 180 left.
        /// </summary>
        public static double EdgeDeg(TargetShape shape, double targetYaw, double targetPitch, double radiusDeg, double directionDeg)
        {
            if (shape == TargetShape.Ball) return radiusDeg;
            double a = directionDeg * Geo.Rad, ca = Math.Cos(a), sa = Math.Sin(a);
            double sy = Math.Sin(targetYaw * Geo.Rad), cy = Math.Cos(targetYaw * Geo.Rad);
            double sp = Math.Sin(targetPitch * Geo.Rad), cp = Math.Cos(targetPitch * Geo.Rad);
            // Direction to the centre, and the step away from it
            double cx = cp * sy, cyy = sp, cz = cp * cy;
            double tx = ca * cy - sa * sp * sy, ty = sa * cp, tz = -ca * sy - sa * sp * cy;
            double lo = 0, hi = Math.Min(89, 6 * radiusDeg);
            for (int i = 0; i < 40; i++)    // the shapes have no dents, so halving finds the one edge
            {
                double mid = (lo + hi) / 2, c = Math.Cos(mid * Geo.Rad), s = Math.Sin(mid * Geo.Rad);
                if (Ray(shape, targetYaw, targetPitch, radiusDeg, c * cx + s * tx, c * cyy + s * ty, c * cz + s * tz)) lo = mid;
                else hi = mid;
            }
            return lo;
        }
    }
}
