namespace AimTrainer.Platform
{
    public sealed unsafe partial class Draw3D
    {
        const string FlashVertex = @"#version 330 core
layout(location=0) in vec3 aPos;
layout(location=1) in vec3 aLocal;
uniform vec2 uLens;
out vec2 p;
flat out float fuse;
void main() {
    gl_Position = vec4(aPos.xy * uLens, 0.0, aPos.z);
    p = aLocal.xy;
    fuse = aLocal.z;
}";

        // Premultiplied colours allow shafts and sparks to add light without
        // painting a dark rectangle around them. All animation uses drill time.
        const string FlashFragment = @"#version 330 core
in vec2 p;
flat in float fuse;
uniform int uModel;
uniform vec4 uTrail; // end and midpoint of the wake
out vec4 light;
const float tau = 6.2831853;
float pixel, r, angle, charge;

mat2 turn(float a) {
    float c = cos(a), s = sin(a);
    return mat2(c, s, -s, c);
}
float sq(float a) { return a * a; }
float fill(float distance) { return 1.0 - smoothstep(-0.65 * pixel, 0.65 * pixel, distance); }
float glow(float distance, float width) {
    float w = max(width, 0.54 * pixel);
    return exp(-sq(distance / w)) * width / w;
}
void paint(vec3 colour, float opacity) {
    light = mix(light, vec4(colour, 1.0), clamp(opacity, 0.0, 1.0));
}
void shine(vec3 colour, float amount) {
    light.rgb += colour * max(0.0, amount);
}
float noise(float x) { return fract(sin(x * 163.7 + 7.3) * 4375.5); }

// Splay a few narrow rays from the core, with lengths staggered around it.
float rays(float a, float count, float reach, float width) {
    float sector = a / tau * count;
    float random = noise(mod(floor(sector + 0.5), count));
    float offset = fract(sector + 0.5) - 0.5 + 0.33 * (random - 0.5);
    float along = r / (reach * (0.44 + 0.56 * random));
    float taper = max(0.0, 1.0 - along);
    float d = abs(offset) * tau / count * r;
    return taper * glow(d, width * taper);
}

// The midpoint gives the bend of a parabola through the three flight samples.
void wake(vec3 colour, float width) {
    vec2 end = uTrail.xy;
    vec2 bend = 4.0 * (uTrail.zw - 0.5 * end);
    float t = clamp(dot(p, end) / max(dot(end, end), 0.0001), 0.0, 1.0);
    // Refine the closest point on the curved path, even near its apex.
    for (int i = 0; i < 3; i++) {
        vec2 delta = p - (end + bend * (1.0 - t)) * t;
        vec2 tangent = end + bend * (1.0 - 2.0 * t);
        t = clamp(t + dot(delta, tangent) / max(dot(tangent, tangent), 0.0001), 0.0, 1.0);
    }
    float d = length(p - (end + bend * (1.0 - t)) * t);
    float fade = 1.0 - t * t;
    shine(colour, glow(d, width * 3.6) * 0.68 * fade);
    shine(colour + 0.38, glow(d, width * (0.47 + 0.53 * fade)) * 1.9 * fade);
}

void leaves() {
    shine(vec3(0.06, 0.75, 0.24), 0.62 * glow(r, 1.24));
    for (int i = 0; i < 12; i++) {
        float seed = float(i);
        float t = fract(seed * 0.618 + fuse * 2.4);
        float side = i % 2 == 0 ? 1.0 : -1.0;
        vec2 drift = vec2(side * (0.5 + noise(seed) * 1.54), sin(seed * 5.3 + t * 3.2) - t * 0.7);
        vec2 q = p - drift - t * uTrail.xy * 0.45;
        q = turn(seed * 13.0 + 5.0 * t) * q;
        float size = (0.07 + 0.12 * noise(seed + 5.0)) * sin(t * 3.14159);
        float leaf = abs(q.y + 0.04 * sin(q.x * 11.0)) * 2.3 + abs(q.x) - size;
        paint(vec3(0.56, 1.0, 0.32), fill(leaf) * sin(t * 3.14159));
        shine(vec3(0.18, 0.9, 0.27), glow(length(q), 0.16) * sin(t * 3.14159) * 0.7);
    }
}

void shadow() {
    float spiral = angle - 3.3 * fuse + r * 1.02;
    float cloud = 1.0 + 0.15 * sin(3.0 * spiral) + 0.08 * sin(5.0 * angle - r * 6.0);
    paint(vec3(0.053, 0.032, 0.16), 0.92 * (1.0 - smoothstep(0.3, 1.87 * cloud, r)));
    shine(vec3(0.16, 0.07, 0.42), glow(r - 1.18, 0.82));
    for (int i = 0; i < 3; i++) {
        float phase = spiral + float(i) * tau / 3.0;
        float arc = atan(sin(phase), cos(phase));
        float lengthFade = smoothstep(0.08, 0.6, r) * (1.0 - smoothstep(1.35, 2.9 + 0.4 * sin(phase + r), r));
        float band = 0.63 * lengthFade;
        float d = (arc + 0.12 * sin(r * 5.0 + phase)) * r;
        vec3 edge = mix(vec3(0.12, 0.64, 1.0), vec3(0.28, 0.037, 0.55), smoothstep(0.45, 2.0, r));
        paint(mix(edge, vec3(0.018, 0.02, 0.11), smoothstep(-band, band + 0.01, d)), fill(abs(d) - band) * lengthFade);
        shine(vec3(0.13, 0.8, 1.0), lengthFade * glow(d + band, 0.054) * (1.4 - 0.48 * r));
        shine(vec3(0.3, 0.12, 0.66), lengthFade * glow(d - band * 1.35, 0.038));
    }
    shine(vec3(0.04, 0.6, 1.0), glow(r, 0.62) * 1.5);
    shine(vec3(0.68, 1.0, 1.0), glow(r, 0.245 + 0.11 * charge) * 1.9);
}

void iris() {
    float phase = angle + r * 2.4 - fuse * 3.0;
    float ripple = sin(4.0 * phase) * 0.13 + sin(9.0 * phase + 12.0 * r) * 0.05;
    float shroud = length(p * vec2(0.8, 1.08)) - 1.1 + ripple * (1.0 - smoothstep(1.05, 1.7, r));
    shine(vec3(0.57, 0.01, 0.43), 0.76 * glow(shroud, 0.57));
    paint(vec3(0.067, 0.0, 0.11), 1.0 - smoothstep(-0.14, 0.18, shroud));
    shine(vec3(0.54, 0.0, 0.34), glow(shroud, 0.029) * (0.5 + 0.5 * sin(3.0 * phase)));
    vec2 q = turn(0.14 * sin(4.0 * fuse)) * p;
    float open = 0.17 + 0.83 * smoothstep(0.12, 0.51, fuse);
    float lid = abs(q.y / open + 0.05) + 0.52 * sq(q.x) - 0.56;
    float iris = length(q * vec2(1.14, 1.0));
    float fibres = 0.5 + 0.25 * sin(angle * 27.0 + r * 9.0) + 0.25 * sin(angle * 41.0);
    float pupil = length(q * vec2(2.45, 1.0)) - 0.39;
    vec3 pink = vec3(1.0, 0.015, 0.51);
    shine(pink, 0.6 * glow(r, 0.89));
    paint(vec3(0.45, 0.002, 0.28), fill(lid));
    shine(pink, fill(lid) * (0.4 + 0.6 * fibres));
    shine(vec3(1.0, 0.64, 0.96), glow(iris - 0.38, 0.21) * fill(lid) * (0.7 + 0.42 * fibres));
    shine(pink, glow(lid, 0.13) * 0.74);
    shine(vec3(1.0, 0.53, 0.9), glow(lid, 0.035) * (0.9 - q.y));
    paint(vec3(0.095, 0.0, 0.115), fill(pupil) * fill(lid));
    shine(vec3(1.0, 0.85, 1.0), glow(length(q - vec2(-0.19, 0.23)), 0.09) * fill(lid));
}

// A buoyant, translucent ray with a gold lens and curling fins.
void jelly() {
    float side = uTrail.x < 0.0 ? 1.0 : -1.0;
    vec2 q = turn(0.29 * sin(7.0 * fuse)) * p;
    q.x *= side;
    vec3 aqua = vec3(0.0, 0.78, 1.0);
    shine(aqua, 0.51 * glow(r, 1.36));
    for (int i = 0; i < 5; i++) {
        float t = fract(float(i) * 0.36 + fuse * 1.53);
        vec2 pos = vec2(0.67 * sin(4.2 * t + float(i)), -0.41 - 1.61 * t);
        float rim = length(q - pos) - 0.24 * (1.0 - t);
        shine(aqua, (glow(rim, 0.042) + 0.35 * glow(rim, 0.17)) * (1.0 - t));
    }
    float x = abs(q.x + 0.19);
    float lift = 0.37 * sin(12.0 * fuse + x * 1.46);
    float flap = abs(q.y - 0.22 - lift * x - 0.25 * sq(x - 0.55)) + 0.45 * x - 0.68;
    paint(vec3(0.08, 0.23, 0.69), fill(flap));
    shine(aqua, glow(flap, 0.049));
    vec2 body = q * vec2(1.02 - 0.17 * q.y, 1.14);
    float d = length(body);
    float z = sqrt(max(0.0, 1.0 - d * d));
    vec3 glass = mix(vec3(0.02, 0.025, 0.35), vec3(0.05, 0.62, 1.0), 0.31 + q.y * 0.47 - q.x * 0.22);
    paint(glass, fill(d - 1.0) * 0.96);
    shine(aqua, glow(d - 0.95, 0.054) + 0.38 * glow(d - 1.0, 0.28));
    shine(vec3(0.14, 0.38, 0.92), glow(q.y + 0.42 - 0.19 * cos(q.x * 3.4), 0.06) * fill(d - 0.93));
    shine(vec3(0.72, 1.0, 1.0), pow(max(0.0, dot(vec3(body, z), vec3(-0.4, 0.69, 0.6))), 34.0) * fill(d - 1.0));
    vec2 lens = (q - vec2(0.31, 0.02)) * vec2(1.44, 1.23);
    float radius = length(lens);
    paint(vec3(0.02, 0.065, 0.21), fill(radius - 0.52));
    shine(aqua, 0.95 * glow(radius - 0.49, 0.06));
    shine(vec3(1.0, 0.63, 0.085), 1.41 * glow(radius - 0.29, 0.114));
    shine(vec3(0.88, 1.0, 1.0), 1.4 * glow(length(lens + vec2(0.12, -0.17)), 0.087));
}

void electric() {
    vec3 blue = vec3(0.065, 0.22, 1.0), ice = vec3(0.25, 0.84, 1.0);
    wake(ice, 0.063);
    shine(blue, 0.84 * glow(r, 1.26));
    shine(ice, rays(angle + 0.58 * fuse, 9.0, 2.2 + charge, 0.22) * 1.56);
    float wave = 0.029 * sin(7.0 * angle + 15.0 * fuse) + 0.021 * sin(13.0 * angle - 10.0 * fuse);
    float edge = r + wave - 0.71;
    paint(vec3(0.019, 0.027, 0.24), fill(edge));
    shine(blue, glow(edge, 0.085) + 1.7 * glow(r, 0.48));
    float arc = r + wave * 1.4 + 0.07 * sin(angle * 3.0 + r * 4.0 + fuse * 8.0);
    shine(ice, glow(arc - 0.79, 0.03) + glow(arc - 0.38, 0.044) * smoothstep(-0.4, 0.6, sin(3.0 * angle + 6.0 * fuse)));
    shine(ice, rays(angle - fuse * 1.3, 6.0, 0.95, 0.096));
    shine(vec3(1.0), 2.3 * glow(r, 0.14 + 0.11 * charge));
}

void ember() {
    vec3 fire = vec3(1.0, 0.135, 0.016), gold = vec3(1.0, 0.53, 0.12);
    wake(vec3(1.0, 0.34, 0.055), 0.069);
    float ring = r - mix(1.57, 0.59, charge);
    float spin = angle - 5.0 * fuse;
    shine(fire, 0.74 * glow(r, 1.17) + 0.92 * glow(ring, 0.23));
    shine(vec3(1.0, 0.82, 0.44), 1.35 * glow(ring, 0.046));
    shine(gold, glow(ring - 0.14, 0.024) * max(0.0, sin(3.0 * spin)));
    shine(gold, rays(spin, 7.0, 1.55, 0.13) * 1.95);
    float rim = r - 0.27 - 0.012 * sin(spin * 5.0);
    paint(vec3(0.24, 0.016, 0.005), fill(rim));
    shine(gold, glow(rim, 0.15) * 1.15);
    shine(vec3(1.0, 0.93, 0.66), glow(rim, 0.063) * 1.43);
}

void capsule() {
    wake(vec3(0.14, 0.83, 0.78), 0.046);
    shine(vec3(0.03, 0.9, 0.9), 0.87 * glow(r, 1.07));
    float radius = 1.28 + 0.26 * charge;
    shine(vec3(0.25, 0.84, 1.0), glow(r - radius, 0.065) * charge);
    shine(vec3(1.0, 0.82, 0.25), 1.25 * glow(r, 1.24) * charge);
}

void flare() {
    vec3 amber = vec3(1.0, 0.31, 0.016), hot = vec3(1.0, 0.78, 0.22);
    float reach = 1.6 + 1.55 * fuse;
    shine(amber, glow(r, 1.07 + 0.47 * charge));
    shine(amber, rays(angle + 0.14, 13.0, reach, 0.25) * 1.74);
    shine(hot, rays(angle, 9.0, reach, 0.087) * 1.5);
    vec2 q = turn(0.09) * p;
    float crossBeam = glow(q.y, 0.065 + 0.25 * glow(q.x, 0.56)) * glow(q.x, 1.56)
                    + glow(q.x, 0.051 + 0.22 * glow(q.y, 0.43)) * glow(q.y, 1.13);
    shine(hot, 1.25 * crossBeam);
    shine(vec3(1.0, 0.96, 0.67), 2.3 * glow(r, 0.32 + charge * 0.24) + 0.45 * crossBeam);
}

void main() {
    light = vec4(0.0);
    r = length(p);
    angle = atan(p.y, p.x + 0.00001);
    pixel = max(length(dFdx(p)), length(dFdy(p)));
    charge = smoothstep(0.63, 1.0, fuse);
    // FlashModel order
    switch (uModel) {
        case 0: leaves(); break;
        case 1: shadow(); break;
        case 2: iris(); break;
        case 3: jelly(); break;
        case 4: electric(); break;
        case 5: ember(); break;
        case 6: capsule(); break;
        case 7: flare(); break;
    }
}";
    }
}
