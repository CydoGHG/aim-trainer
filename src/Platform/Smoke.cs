using System;
using AimTrainer.Core;

namespace AimTrainer.Platform
{
    public sealed unsafe partial class Draw3D
    {
        readonly uint smokeProgram;
        readonly int smokeLens, smokeUp;

        // Only the quad enclosing the sphere is shaded. vRay and vCentre are in view space,
        // so the fog stays anchored when the player flicks or changes field of view.
        public void Smoke(Occluder cloud, double time)
        {
            double radius = cloud.Radius * Deg;
            if (!(radius > 0) || radius >= 1.4) return;
            Flush(targets, targetQuads);
            targetQuads = 0;
            V3 centre = Direction(cloud.CentreYaw, cloud.CentrePitch);
            V3 horizontal = RightOf(cloud.CentreYaw), vertical = horizontal.Cross(centre);
            V3 viewCentre = View(centre);
            Vertex* quad = stackalloc Vertex[4];
            double bound = 1.26 * Math.Tan(radius);
            for (int i = 0; i < 4; i++)
            {
                double x = i == 0 || i == 3 ? -bound : bound, y = i < 2 ? -bound : bound;
                Put(quad + i, View(centre + horizontal * x + vertical * y), 0);
                quad[i].Cx = (float)viewCentre.X;
                quad[i].Cy = (float)viewCentre.Y;
                quad[i].Cz = (float)viewCentre.Z;
                quad[i].Radius = (float)Math.Sin(radius);
                quad[i].OutlinePx = (float)time;
            }
            Gl.UseProgram(smokeProgram);
            Gl.Uniform2f(smokeLens, (float)(1 / tanX), (float)(1 / tanY));
            Uniform(smokeUp, View(new V3(0, 1, 0)));
            stream.Draw(quad, 1);
        }

        // Sphere intersection followed by layered, slowly advected 3D density.
        // The soft wisps outside the exact cone never change the shootable area.
        const string SmokeFragment = @"#version 330 core
in vec3 vRay;
flat in vec3 vCentre;
flat in vec2 vSize;
uniform vec3 uWorldUp;
out vec4 oColor;

vec4 hash4(vec4 n) {
    n = fract(n * 0.1031);
    n *= n + 33.33;
    return fract((n + n) * n);
}
float noise3(vec3 p) {
    vec3 i = floor(p);
    vec3 f = fract(p);
    f = f * f * (3.0 - 2.0 * f);
    vec4 n = dot(i, vec3(1.0, 57.0, 113.0)) + vec4(0.0, 1.0, 57.0, 58.0);
    vec4 t = mix(hash4(n), hash4(n + 113.0), f.z);
    vec2 l = mix(t.xz, t.yw, f.x);
    return mix(l.x, l.y, f.y);
}
const mat3 twist = mat3(0.0, 0.8, 0.6, -0.8, 0.36, -0.48, -0.6, -0.48, 0.64);
float cloud(vec3 p) {
    float a = 0.54 * noise3(p);
    p = twist * p * 2.07 + 8.11;
    a += 0.27 * noise3(p);
    p = twist * p * 2.09 + 2.83;
    a += 0.13 * noise3(p);
    return a + 0.06 * noise3(twist * p * 2.03);
}
void main() {
    vec3 ray = normalize(vRay);
    vec3 right = normalize(cross(uWorldUp, vCentre));
    vec3 up = cross(vCentre, right);
    float radius = vSize.x, t = vSize.y * 0.115;
    vec2 uv = vec2(dot(ray, right), dot(ray, up)) / radius;
    float r = length(uv), px = max(0.001, fwidth(r));
    float ao = 0.60 * exp(-dot(vec2(uv.x * 2.25, (uv.y + 0.96) * 11.0), vec2(uv.x * 2.25, (uv.y + 0.96) * 11.0)));
    if (r > 1.115) { oColor = vec4(vec3(0.0), ao); return; }

    // Surface coordinates of the near hit. Internal motion moves around the ball, never with the camera.
    float depth = sqrt(max(0.0, 1.0 - r*r));
    float z = sqrt(max(0.0, 1.0 - radius*radius*r*r));
    vec3 n = vec3(uv * (z - radius*depth), depth*z + radius*r*r);
    float angle = t * 0.76 + 0.36 * n.y;
    n.xz = mat2(cos(angle),sin(angle),-sin(angle),cos(angle)) * n.xz;
    vec3 p = 2.55 * n + vec3(6.7, -t, 2.8);
    float warp = cloud(p + vec3(t*0.52, 0, 0));
    vec3 curl = vec3(warp, noise3(p * 1.36 - t), noise3(p.yzx + vec3(0,0,t))) - 0.5;
    float mass = cloud(p * 1.96 + curl * 2.05);
    float small = cloud(p * 5.2 + curl * 3.2 + mass);
    float billow = 0.46*warp + 0.38*mass + 0.16*small;
    float folds = sin(n.y*13.0 + n.x*2.7 + 7.6*billow + 1.5*warp + 0.5*t);
    float light = clamp(0.42 + 0.31*uv.y - 0.105*uv.x + 0.10*depth + 0.99*(billow-0.5) + 0.048*folds,0.0,1.0);
    vec3 base = mix(vec3(0.088,0.103,0.17),vec3(0.29,0.33,0.49),smoothstep(0.01,0.65,light));
    base = mix(base,vec3(0.62,0.71,0.83),smoothstep(0.52,1.08,light));
    float wisp = 1.0 - smoothstep(0.0,0.145,abs(folds + 0.64));
    base += vec3(0.095,0.13,0.20) * wisp * smoothstep(0.38,0.81,mass);
    float rim = smoothstep(0.72,1.04,r) * (0.32 + 0.68 * mass);
    base += mix(vec3(0.145,0.112,0.25),vec3(0.16,0.26,0.33),uv.y*0.5+0.5) * rim;
    base *= 0.8 + 0.2 * smoothstep(-1.0,-0.5,uv.y);
    float edge = 1.0 - smoothstep(1.0-0.52*px,1.0+0.52*px,r);
    float mist = (1.0-smoothstep(0.97,1.11,r)) * smoothstep(0.33,0.76,mass) * 0.27;
    float alpha = max(edge,mist);
    oColor = vec4(base * alpha, alpha + ao*(1.0-alpha));
}";
    }
}
