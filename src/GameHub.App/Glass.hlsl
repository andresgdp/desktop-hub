// Compiled to Glass.ps with tools/compile-shader.py. All lengths are in device-independent pixels.
sampler2D Wall : register(s0);
float4 S : register(c0);  // width, height, margin of the wallpaper crop, softness of the join
float4 A : register(c1);  // centre and half size of the main shape
float4 B : register(c2);  // the same for the second one; a half width of 0 hides it
float4 R : register(c3);  // both radii, refraction, brightness of the rim
float4 L : register(c4);  // where the light is, amount of tint
float4 LC : register(c5);
float4 TC : register(c6);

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
    float shade = smoothstep(34, -10, field(p - float2(0, 12))) * 0.34;
    float inside = smoothstep(0.7, -0.7, d);

    float2 n = float2(field(p + float2(0.75, 0)) - field(p - float2(0.75, 0)),
                      field(p + float2(0, 0.75)) - field(p - float2(0, 0.75)));
    n /= max(length(n), 0.0001);
    float depth = max(-d, 0);
    float w = clamp(min(A.z, A.w) * 0.75, 3, 30);
    float t = saturate(1 - depth / w);
    float2 bend = n * (1 - sqrt(max(1 - t * t, 0))) * R.z * min(w / 16, 1.6);

    float3 g = float3(wall(p - bend * 1.07).r, wall(p - bend).g, wall(p - bend * 0.93).b);
    float face = dot(n, normalize(L.xy - p + 0.01));
    g = g * 1.08 + LC.rgb * 0.018;
    g = lerp(g, TC.rgb, L.z);
    g += LC.rgb * R.w * (t * t * t * max(-face, 0) * 0.17 + t * t * max(face, 0) * 0.1);
    float rim = smoothstep(2.1, 0.4, depth) * smoothstep(-0.4, 0.5, depth);
    float lit = max(face, 0), back = max(-face, 0);
    g += LC.rgb * R.w * rim * (0.16 + 0.95 * pow(lit + 0.0001, 2.2) + 0.42 * back * back * back * back);

    return float4(saturate(g) * inside, inside + (1 - inside) * shade);
}
