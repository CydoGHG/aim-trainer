using System;

namespace AimTrainer.Core
{
    /// <summary>A sphere between the player and the opponent. Its silhouette is a cone of rays from the eye.</summary>
    public static class SmokeCover
    {
        public const int Rules = 1;

        internal static Occluder Create(double radius)
        {
            const double pitch = -6.3;
            double azimuth = Math.Asin(Math.Sin(radius * Geo.Rad) / Geo.Cos(pitch)) / Geo.Rad;
            return new Occluder { Spherical = true, YawLeft = (float)-azimuth, YawRight = (float)azimuth,
                PitchBottom = (float)(pitch - radius), PitchTop = (float)(pitch + radius) };
        }

        // All smoke in this drill is straight ahead. Work in a frame looking at its yaw, with +z forward.
        struct Cone
        {
            public double Up, Forward, Cos2;
            public bool Inside(double x, double y, double z)
            {
                double d = y * Up + z * Forward;
                return d > 0 && d * d >= (x * x + y * y + z * z) * Cos2;
            }
        }

        /// <summary>A convex silhouette is completely hidden if its corners lie inside the cone.
        /// Ball heads instead use their exact angular radius.</summary>
        public static bool Hides(Occluder cloud, double yaw, double pitch, double radius, TargetShape shape, bool body)
        {
            double a = (yaw - cloud.CentreYaw) * Geo.Rad, sa = Math.Sin(a), ca = Math.Cos(a);
            double p = pitch * Geo.Rad, sp = Math.Sin(p), cp = Math.Cos(p), h = Math.Tan(radius * Geo.Rad);
            double cosine = Geo.Cos(cloud.Radius);
            Cone c = new Cone { Up = Math.Sin(cloud.CentrePitch * Geo.Rad), Forward = Geo.Cos(cloud.CentrePitch), Cos2 = cosine * cosine };
            double x = cp * sa, z = cp * ca;
            if (shape == TargetShape.Ball)
            {
                if (radius > cloud.Radius || sp * c.Up + z * c.Forward < Geo.Cos(cloud.Radius - radius)) return false;
            }
            else
            {
                for (int i = -1; i <= 1; i += 2)
                    for (int j = -1; j <= 1; j += 2)
                    {
                        if (shape == TargetShape.Square)
                        {
                            double f = cp - j * h * sp;
                            if (!c.Inside(f * sa + i * h * ca, sp + j * h * cp, f * ca - i * h * sa)) return false;
                        }
                        else if (!c.Inside(x + i * h, sp + j * h, z + h) || !c.Inside(x + i * h, sp + j * h, z - h)) return false;
                    }
            }
            if (!body) return true;
            double foot = sp + h * Hit.BodyFoot(pitch, radius);
            for (int side = -1; side <= 1; side += 2)
            {
                double dx = ca * side * h, dz = -sa * side * h;
                if (!c.Inside(x + Hit.BodyNeck * dx, sp + Hit.BodyTop * h, z + Hit.BodyNeck * dz)
                    || !c.Inside(x + Hit.BodyHalf * dx, sp + Hit.BodyShoulder * h, z + Hit.BodyHalf * dz)
                    || !c.Inside(x + Hit.BodyFootHalf * dx, foot, z + Hit.BodyFootHalf * dz)) return false;
            }
            return true;
        }

        /// <summary>Head yaw when the first part of the figure leaves the cloud. Solved once at spawn.</summary>
        internal static double Opening(Occluder cloud, int side, double pitch, double radius, TargetShape shape)
        {
            double lo = 0, hi = cloud.YawRight - cloud.CentreYaw;
            for (int i = 0; i < 22; i++)
            {
                double mid = (lo + hi) / 2;
                if (Hides(cloud, cloud.CentreYaw + side * mid, pitch, radius, shape, true)) lo = mid;
                else hi = mid;
            }
            return cloud.CentreYaw + side * hi;
        }
    }
}
