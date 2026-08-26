#if OPENGL
#define SV_POSITION POSITION
#define VS_SHADERMODEL vs_3_0
#define PS_SHADERMODEL ps_3_0
#else
#define VS_SHADERMODEL vs_4_0_level_9_3
#define PS_SHADERMODEL ps_4_0_level_9_3
#endif

float4x4 World;
float4x4 View;
float4x4 Projection;
float4x4 WorldInverseTranspose;

float3 DiffuseColor = float3(1, 1, 1);
float3 TintColor = float3(1, 1, 1);
float3 EmissiveColor = float3(0, 0, 0);
float3 SpecularColor = float3(0.2, 0.2, 0.2);
float SpecularPower = 16;
float Alpha = 1;
float TextureEnabled = 0;
float MaskEnabled = 0;

float3 AmbientColor = float3(0.28, 0.28, 0.28);
float3 EyePosition = float3(0, 0, 0);
float LightCount = 0;
float ShadowBias = 0.001;
float ShadowSlopeBias = 0.01;
float ShadowNormalBias = 0.04;
float ShadowTexelSize = 0.00048828125;
float ShadowStrength = 1;

// Packed so DesktopGL/MojoShader keeps pixel constants inside ps_uniforms_vec4[32].
// A = rgb + type (-1 unused, 0 directional, 1 point, 2 spot)
// B = position + range
// C = travel direction + inner cone cosine
float4 LightA0;
float4 LightB0;
float4 LightC0;
float LightOuter0;
float4 LightA1;
float4 LightB1;
float4 LightC1;
float LightOuter1;
float4 LightA2;
float4 LightB2;
float4 LightC2;
float LightOuter2;
float4x4 LightViewProjection0;
float4x4 LightViewProjection1;
float4x4 LightViewProjection2;

texture Texture;
sampler TextureSampler = sampler_state { Texture = <Texture>; MinFilter = Linear; MagFilter = Linear; };

texture MaskTexture;
sampler MaskSampler = sampler_state { Texture = <MaskTexture>; MinFilter = Linear; MagFilter = Linear; };

texture ShadowMap0;
sampler ShadowMapSampler0 = sampler_state { Texture = <ShadowMap0>; MinFilter = Point; MagFilter = Point; AddressU = Clamp; AddressV = Clamp; };
texture ShadowMap1;
sampler ShadowMapSampler1 = sampler_state { Texture = <ShadowMap1>; MinFilter = Point; MagFilter = Point; AddressU = Clamp; AddressV = Clamp; };
texture ShadowMap2;
sampler ShadowMapSampler2 = sampler_state { Texture = <ShadowMap2>; MinFilter = Point; MagFilter = Point; AddressU = Clamp; AddressV = Clamp; };

struct VSInput
{
    float4 Position : POSITION0;
    float3 Normal : NORMAL0;
    float2 TexCoord : TEXCOORD0;
};

struct VSOutput
{
    float4 Position : SV_POSITION;
    float3 Normal : TEXCOORD0;
    float2 TexCoord : TEXCOORD1;
    float3 WorldPos : TEXCOORD2;
};

VSOutput MainVS(VSInput input)
{
    VSOutput output;
    float4 world = mul(input.Position, World);
    output.WorldPos = world.xyz;
    output.Position = mul(mul(world, View), Projection);
    output.Normal = mul(float4(input.Normal, 0), WorldInverseTranspose).xyz;
    output.TexCoord = input.TexCoord;
    return output;
}

// Same compare as Lighting.fx — do not add interpolators, ddx, or extra depth math.
float SampleShadow(
    sampler2D shadowSampler,
    float4x4 lightViewProjection,
    float3 worldPos,
    float ndotl,
    float3 toLight)
{
    // Push the receiver away from the light (same ray, deeper). Outward normal
    // offset lifted the floor into the 0.02 air gap under a sitting cube.
    float3 samplePos = worldPos - toLight * ShadowNormalBias;
    float4 clip = mul(float4(samplePos, 1), lightViewProjection);
    if (clip.w <= 0)
    {
        return 1;
    }

    float3 proj = clip.xyz / clip.w;
    float2 uv = proj.xy * 0.5 + 0.5;
    uv.y = 1.0 - uv.y;
    float current = proj.z;
    if (uv.x < 0 || uv.x > 1 || uv.y < 0 || uv.y > 1 || current > 1)
    {
        return 1;
    }

    float bias = max(ShadowSlopeBias * (1.0 - ndotl), ShadowBias);
    bias += ShadowTexelSize * 10.0 * (1.0 - ndotl);
    bias *= saturate(1.1 - current);

    float texel = ShadowTexelSize;
    float2 o = float2(texel, texel) * 0.5;
    float lit = 0;
    lit += current - bias > tex2Dlod(shadowSampler, float4(uv + float2(-o.x, -o.y), 0, 0)).r ? 0.0 : 1.0;
    lit += current - bias > tex2Dlod(shadowSampler, float4(uv + float2(o.x, -o.y), 0, 0)).r ? 0.0 : 1.0;
    lit += current - bias > tex2Dlod(shadowSampler, float4(uv + float2(-o.x, o.y), 0, 0)).r ? 0.0 : 1.0;
    lit += current - bias > tex2Dlod(shadowSampler, float4(uv + float2(o.x, o.y), 0, 0)).r ? 0.0 : 1.0;
    return lerp(1.0, lit * 0.25, saturate(ShadowStrength));
}

float SamplePointShadow(
    sampler2D shadowSampler,
    float3 lightPos,
    float range,
    float3 worldPos,
    float ndotl,
    float3 toLight)
{
    // Do not reconstruct CreateLookAt as a float4x4 here. Uniform matrices are
    // transposed on upload; a PS-built matrix is not. -Y's 3x3 equals its
    // transpose so overhead umbrae still lined up; +X/+Z did not, and a side
    // lamp only showed the -Y stamp under the cube. Axes match PointFaceLook.
    float toLightDist = length(worldPos - lightPos);
    float push = ShadowNormalBias * saturate(toLightDist / 25.0);
    float3 samplePos = worldPos - toLight * push;
    float3 d = samplePos - lightPos;
    float ax = abs(d.x);
    float ay = abs(d.y);
    float az = abs(d.z);
    float col = 0;
    float row = 0;
    float dist;
    float vx;
    float vy;
    if (ax >= ay && ax >= az)
    {
        if (d.x < 0)
        {
            col = 1;
            dist = -d.x;
            vx = -d.z;
            vy = d.y;
        }
        else
        {
            dist = d.x;
            vx = d.z;
            vy = d.y;
        }
    }
    else if (ay >= az)
    {
        if (d.y >= 0)
        {
            col = 2;
            dist = d.y;
            vx = d.x;
            vy = d.z;
        }
        else
        {
            col = 3;
            dist = -d.y;
            vx = -d.x;
            vy = d.z;
        }
    }
    else
    {
        row = 1;
        if (d.z >= 0)
        {
            dist = d.z;
            vx = -d.x;
            vy = d.y;
        }
        else
        {
            col = 1;
            dist = -d.z;
            vx = d.x;
            vy = d.y;
        }
    }

    float n = 0.2;
    if (dist <= n)
    {
        return 1;
    }

    float f = max(range, n + 1.0);
    float2 local = float2(vx / dist * 0.5 + 0.5, 1.0 - (vy / dist * 0.5 + 0.5));
    if (local.x < 0 || local.x > 1 || local.y < 0 || local.y > 1 || dist >= f)
    {
        return 1;
    }

    float2 faceMin = float2(col, row) * 0.25;
    float2 uv = faceMin + local * 0.25;
    // Store stays clip z/w. Compare look-axis distance: with far=range, z/w is
    // already ~0.98 at 8 units, so NDC texel bias ate contact (peter-panning)
    // and dropped the umbra at High while Very High still showed it.
    float worldBias = 0.02 + 0.03 * (1.0 - ndotl);
    worldBias += 8.0 * dist * ShadowTexelSize;

    float texel = ShadowTexelSize;
    float2 uvMax = faceMin + 0.25 - texel;
    float nf = n * f;
    float span = f - n;
    // 2x2 PCF on a square umbra grows both edges past each 90° corner (crosses
    // at Low/Medium). Point maps stay 1 tap; stair-steps are accepted.
    float stored = tex2Dlod(shadowSampler, float4(clamp(uv, faceMin, uvMax), 0, 0)).r;
    float lit = dist - worldBias > nf / max(f - stored * span, n) ? 0.0 : 1.0;
    return lerp(1.0, lit, saturate(ShadowStrength));
}

float3 LightContribution(
    float3 worldPos,
    float3 normal,
    float3 viewDir,
    float4 packA,
    float4 packB,
    float4 packC,
    float outer,
    sampler2D shadowSampler,
    float4x4 lightViewProjection)
{
    if (packA.w < 0)
    {
        return float3(0, 0, 0);
    }

    float3 toLight;
    float atten = 1;
    if (packA.w < 0.5)
    {
        toLight = -packC.xyz;
    }
    else
    {
        float3 delta = packB.xyz - worldPos;
        float dist = length(delta);
        if (dist > packB.w || dist == 0)
        {
            return float3(0, 0, 0);
        }

        toLight = delta / dist;
        atten = 1 - saturate(dist / packB.w);
        atten *= atten;
        if (packA.w > 1.5)
        {
            float cone = dot(-toLight, packC.xyz);
            atten *= saturate((cone - outer) / max(packC.w - outer, 0.001));
        }
    }

    float ndotl = saturate(dot(normal, toLight));
    float spec = saturate(dot(normal, toLight + viewDir));
    spec *= spec * saturate(SpecularPower);
    float shadow = packA.w > 0.5 && packA.w < 1.5
        ? SamplePointShadow(shadowSampler, packB.xyz, packB.w, worldPos, ndotl, toLight)
        : SampleShadow(shadowSampler, lightViewProjection, worldPos, ndotl, toLight);
    return packA.xyz * atten * (ndotl + SpecularColor * spec) * shadow;
}

float4 MainPS(VSOutput input) : COLOR
{
    float4 albedo = float4(DiffuseColor * TintColor, Alpha);
    if (TextureEnabled > 0.5)
    {
        albedo *= tex2D(TextureSampler, input.TexCoord);
    }

    if (MaskEnabled > 0.5)
    {
        albedo.a *= tex2D(MaskSampler, input.TexCoord).r;
    }

    float3 n = normalize(input.Normal);
    float3 viewDir = EyePosition - input.WorldPos;
    float3 lighting = AmbientColor;
    if (LightCount > 0)
    {
        lighting += LightContribution(
            input.WorldPos, n, viewDir, LightA0, LightB0, LightC0, LightOuter0,
            ShadowMapSampler0, LightViewProjection0);
    }

    if (LightCount > 1)
    {
        lighting += LightContribution(
            input.WorldPos, n, viewDir, LightA1, LightB1, LightC1, LightOuter1,
            ShadowMapSampler1, LightViewProjection1);
    }

    if (LightCount > 2)
    {
        lighting += LightContribution(
            input.WorldPos, n, viewDir, LightA2, LightB2, LightC2, LightOuter2,
            ShadowMapSampler2, LightViewProjection2);
    }

    return float4(albedo.rgb * lighting + EmissiveColor, albedo.a);
}

technique Diffuse
{
    pass P0
    {
        VertexShader = compile VS_SHADERMODEL MainVS();
        PixelShader = compile PS_SHADERMODEL MainPS();
    }
}
