// Compiled to Glass.ps with tools/compile-shader.py. All lengths are in device-independent pixels.
sampler2D Wall : register(s0);
float4 S : register(c0);  // width, height, margin of the wallpaper crop, softness of the join
float4 A : register(c1);  // centre and half size of the main shape
float4 B : register(c2);  // the same for the second one; a half width of 0 hides it
float4 R : register(c3);  // both radii, refraction, brightness of the rim
float4 L : register(c4);  // where the light is, amount of tint, how see-through the pane is
float4 LC : register(c5);
float4 TC : register(c6);
float4 M : register(c7);  // white veil, prism, shadow, how much the still can be trusted
float4 P : register(c8);  // the pointer and how much it lights the pane

float box(float2 p, float4 q, float r)
{
    r = min(r, min(q.z, q.w));
    float2 d = abs(p - q.xy) - q.zw + r;
    return length(max(d, 0)) + min(max(d.x, d.y), 0) - r;
}

float field(float2 p)
{
    float a = box(p, A, R.x);
    float b = B.z > 1 ? box(p, B, R.y) : 9999;
    float h = max(S.w - abs(a - b), 0) / S.w;
    return min(a, b) - h * h * S.w * 0.25;
}

float3 wall(float2 p) { return tex2D(Wall, (p + S.z) / (S.xy + 2 * S.z)).rgb; }

float4 main(float2 uv : TEXCOORD) : COLOR
{
    float2 p = uv * S.xy;
    float d = field(p);
    float shade = smoothstep(30, -8, field(p - float2(0, 10))) * M.z;
    float inside = smoothstep(0.7, -0.7, d);

    float2 n = float2(field(p + float2(0.75, 0)) - field(p - float2(0.75, 0)),
                      field(p + float2(0, 0.75)) - field(p - float2(0, 0.75)));
    n /= max(length(n), 0.0001);
    float depth = max(-d, 0);
    float w = clamp(min(A.z, A.w) * 0.8, 3, 38);
    float t = saturate(1 - depth / w);
    // The edge is a quarter of a circle: light bends little at first and very much at the border.
    float2 bend = n * (1 - sqrt(max(1 - t * t, 0))) * R.z * min(w / 16, 1.9);
    float split = 0.03 + 0.2 * M.y;
    float3 g = float3(wall(p - bend * (1 + split)).r, wall(p - bend).g, wall(p - bend * (1 - split)).b);

    // Where nothing bends, the pane lets the real desktop through, even if it moves.
    float cover = (1 - L.w * (1 - smoothstep(0, 0.35, t))) * M.w;
    g *= cover;
    g = lerp(g, TC.rgb, L.z);
    cover = lerp(cover, 1, L.z);
    float veil = M.x * (0.75 + 0.5 * t);
    g = lerp(g, LC.rgb, veil);
    cover = lerp(cover, 1, veil);

    float face = dot(n, normalize(L.xy - p + 0.01));
    float lit = max(face, 0), back = max(-face, 0);
    float rim = smoothstep(2.1, 0.4, depth) * smoothstep(-0.4, 0.5, depth);
    float2 q = p - P.xy;
    float near = P.z * exp(-dot(q, q) / 9000);
    float glow = t * t * t * back * 0.2 + t * t * lit * 0.13;
    glow += rim * (0.18 + 0.95 * pow(lit + 0.0001, 2.2) + 0.5 * back * back * back * back);
    glow += near * (0.07 + 0.5 * rim + 0.12 * t * t);
    g += LC.rgb * R.w * glow;
    g = saturate(g);
    cover = max(cover, max(g.r, max(g.g, g.b)));

    return float4(g * inside, cover * inside + (1 - inside) * shade);
}
