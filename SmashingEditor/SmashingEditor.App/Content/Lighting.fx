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
float4x4 LightWorldViewProjection;

float3 DiffuseColor = float3(1, 1, 1);
float3 AmbientColor = float3(0.16, 0.16, 0.18);
float TextureEnabled = 0;
float LightCount = 0;
float ShadowBias = 0.001;
float ShadowSlopeBias = 0.01;
float ShadowNormalBias = 0.04;
float ShadowTexelSize = 0.00048828125;
float ShadowStrength = 1;
float CasterInset = 0;
float AdditionalLightCount = 0;
float4 ShadowRect0 = float4(0, 0, 1, 1);
float4 ShadowRect1 = float4(0, 0, 1, 1);
float4 ShadowRect2 = float4(0, 0, 1, 1);
texture AdditionalLights;
sampler AdditionalLightsSampler = sampler_state { Texture = <AdditionalLights>; MinFilter = Point; MagFilter = Point; AddressU = Clamp; AddressV = Clamp; };
texture ShadowLightParams;
sampler ShadowLightParamsSampler = sampler_state { Texture = <ShadowLightParams>; MinFilter = Point; MagFilter = Point; AddressU = Clamp; AddressV = Clamp; };

float3 LightColor0;
float3 LightColor1;
float3 LightColor2;
float3 LightPosition0;
float3 LightPosition1;
float3 LightPosition2;
float3 LightDirection0;
float3 LightDirection1;
float3 LightDirection2;
float LightType0;
float LightType1;
float LightType2;
float LightRange0;
float LightRange1;
float LightRange2;
float LightInner0;
float LightInner1;
float LightInner2;
float LightOuter0;
float LightOuter1;
float LightOuter2;
float4x4 LightViewProjection0;
float4x4 LightViewProjection1;
float4x4 LightViewProjection2;

texture Texture;
sampler TextureSampler = sampler_state { Texture = <Texture>; MinFilter = Linear; MagFilter = Linear; };

texture ShadowMap0;
sampler ShadowMapSampler0 = sampler_state { Texture = <ShadowMap0>; MinFilter = Point; MagFilter = Point; AddressU = Clamp; AddressV = Clamp; };
texture ShadowMap1;
sampler ShadowMapSampler1 = sampler_state { Texture = <ShadowMap1>; MinFilter = Point; MagFilter = Point; AddressU = Clamp; AddressV = Clamp; };
texture ShadowMap2;
sampler ShadowMapSampler2 = sampler_state { Texture = <ShadowMap2>; MinFilter = Point; MagFilter = Point; AddressU = Clamp; AddressV = Clamp; };

struct DepthVSInput
{
    float4 Position : POSITION0;
    float3 Normal : NORMAL0;
};

struct DepthVSOutput
{
    float4 Position : SV_POSITION;
    float2 ClipZW : TEXCOORD0;
    float Facing : TEXCOORD1;
};

struct LitVSInput
{
    float4 Position : POSITION0;
    float3 Normal : NORMAL0;
    float2 TexCoord : TEXCOORD0;
};

struct LitVSOutput
{
    float4 Position : SV_POSITION;
    float3 Normal : TEXCOORD0;
    float2 TexCoord : TEXCOORD1;
    float3 WorldPos : TEXCOORD2;
};

DepthVSOutput DepthVS(DepthVSInput input)
{
    DepthVSOutput output;
    float4 pos = input.Position;
    // Spot/directional keep the inset. Point cubemap faces skip it: each face
    // translating along its own normal makes the −Y square larger than the
    // side trapezoid (Unity does not pull cubemap casters that way). CasterInset
    // still flags closed meshes for the facing clip below.
    if (LightType0 < 0.5 || LightType0 > 1.5)
    {
        pos.xyz -= input.Normal * CasterInset;
    }
    float4 clip = mul(pos, LightWorldViewProjection);
    output.Position = clip;
    output.ClipZW = clip.zw;
    // clip.w is look-axis depth, so a cube side under an overhead lamp has
    // Δw ≈ 0 and still rasterizes. N·(light − pos) is negative on those
    // back faces; they overlap the top at each 90° corner. LightType0 is 0
    // for directional (no origin). Thin casters skip this (Facing stays 1).
    output.Facing = 1;
    if (CasterInset > 0 && LightType0 > 0.5)
    {
        float3 worldP = mul(pos, World).xyz;
        float3 worldN = mul(float4(input.Normal, 0), WorldInverseTranspose).xyz;
        output.Facing = dot(worldN, LightPosition0 - worldP);
    }
    return output;
}

float4 DepthPS(DepthVSOutput input) : COLOR
{
    clip(input.Facing);
    return float4(input.ClipZW.x / input.ClipZW.y, 0, 0, 1);
}

LitVSOutput LitVS(LitVSInput input)
{
    LitVSOutput output;
    float4 world = mul(input.Position, World);
    output.WorldPos = world.xyz;
    output.Position = mul(mul(world, View), Projection);
    output.Normal = mul(float4(input.Normal, 0), WorldInverseTranspose).xyz;
    output.TexCoord = input.TexCoord;
    return output;
}

float4 ShadowParamsOf(float slot)
{
    float u = (slot * 2.0 + 0.5) / 16.0;
    return tex2Dlod(ShadowLightParamsSampler, float4(u, 0.5, 0, 0));
}

float4 ShadowTintNearOf(float slot)
{
    float u = (slot * 2.0 + 1.5) / 16.0;
    return tex2Dlod(ShadowLightParamsSampler, float4(u, 0.5, 0, 0));
}

float3 ApplyShadowFactor(float lit, float strength, float3 tint)
{
    float s = lerp(1.0, lit, saturate(strength * ShadowStrength));
    return lerp(tint, float3(1, 1, 1), s);
}

float3 SampleShadow(
    sampler2D shadowSampler,
    float4x4 lightViewProjection,
    float4 rect,
    float3 worldPos,
    float ndotl,
    float3 toLight,
    float slot)
{
    float4 p = ShadowParamsOf(slot);
    float normalBias = p.y > 0 ? p.y : ShadowNormalBias;
    float shadowBias = p.x > 0 ? p.x : ShadowBias;
    // Push the receiver away from the light (same ray, deeper). Outward normal
    // offset lifted the floor into the 0.02 air gap under a sitting cube.
    float3 samplePos = worldPos - toLight * normalBias;
    float4 clip = mul(float4(samplePos, 1), lightViewProjection);
    if (clip.w <= 0)
    {
        return ApplyShadowFactor(1, p.z, ShadowTintNearOf(slot).xyz);
    }

    float3 proj = clip.xyz / clip.w;
    float2 uv = proj.xy * 0.5 + 0.5;
    uv.y = 1.0 - uv.y;
    float current = proj.z;
    if (uv.x < 0 || uv.x > 1 || uv.y < 0 || uv.y > 1 || current > 1)
    {
        return ApplyShadowFactor(1, p.z, ShadowTintNearOf(slot).xyz);
    }

    float bias = max(ShadowSlopeBias * (1.0 - ndotl), shadowBias);
    bias += ShadowTexelSize * 10.0 * (1.0 - ndotl);
    bias *= saturate(1.1 - current);

    float2 atlasUv = rect.xy + uv * rect.zw;
    float2 lo = rect.xy;
    float2 hi = rect.xy + rect.zw;
    float lit = 0;
    if (p.w > 0.5)
    {
        float2 o = 0.5 * ShadowTexelSize / max(rect.zw, 0.0001);
        lit += current - bias > tex2Dlod(shadowSampler, float4(clamp(atlasUv + float2(-o.x, -o.y), lo, hi), 0, 0)).r ? 0.0 : 1.0;
        lit += current - bias > tex2Dlod(shadowSampler, float4(clamp(atlasUv + float2(o.x, -o.y), lo, hi), 0, 0)).r ? 0.0 : 1.0;
        lit += current - bias > tex2Dlod(shadowSampler, float4(clamp(atlasUv + float2(-o.x, o.y), lo, hi), 0, 0)).r ? 0.0 : 1.0;
        lit += current - bias > tex2Dlod(shadowSampler, float4(clamp(atlasUv + float2(o.x, o.y), lo, hi), 0, 0)).r ? 0.0 : 1.0;
        lit *= 0.25;
    }
    else
    {
        lit = current - bias > tex2Dlod(shadowSampler, float4(clamp(atlasUv, lo, hi), 0, 0)).r ? 0.0 : 1.0;
    }

    return ApplyShadowFactor(lit, p.z, ShadowTintNearOf(slot).xyz);
}

// One atlas tap for direction d (light → sample). 0 = umbra, 1 = lit.
// Outside the face frustum counts as lit. Axes match PointFaceLook.
// UV uses tan(47°): 90° + 4° Unity-style guard. Face pick stays largest-axis.
float PointFaceLit(
    sampler2D shadowSampler,
    float4 rect,
    float3 d,
    float range,
    float ndotl,
    float nearPlane,
    float shadowBias)
{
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

    float n = max(nearPlane, 0.05);
    if (dist <= n)
    {
        return 1;
    }

    float f = max(range, n + 1.0);
    float tanHalf = 1.0723687;
    float2 local = float2(
        vx / dist / tanHalf * 0.5 + 0.5,
        1.0 - (vy / dist / tanHalf * 0.5 + 0.5));
    if (local.x < 0 || local.x > 1 || local.y < 0 || local.y > 1 || dist >= f)
    {
        return 1;
    }

    // Packed point blocks are 4×2 (two cells unused on a square map used to
    // look like 0.25×0.25 of the RT). Face size is 1/4 of the block width and
    // 1/2 of its height. Using 0.25 on both axes sampled the wrong cells and
    // every umbra in a multi-lamp atlas was garbage.
    float2 faceSize = float2(0.25, 0.5) * rect.zw;
    float2 faceMin = rect.xy + float2(col, row) * faceSize;
    float2 uv = faceMin + local * faceSize;
    // Store stays clip z/w. Compare look-axis distance: with far=range, z/w is
    // already ~0.98 at 8 units, so NDC texel bias ate contact (peter-panning)
    // and dropped the umbra at High while Very High still showed it.
    float worldBias = max(shadowBias, 0.001) * 20.0 + 0.03 * (1.0 - ndotl);
    worldBias += 8.0 * dist * ShadowTexelSize / max(faceSize.x, 0.0001);
    float texel = ShadowTexelSize;
    float2 uvMax = faceMin + faceSize - texel;
    float stored = tex2Dlod(shadowSampler, float4(clamp(uv, faceMin, uvMax), 0, 0)).r;
    float lookDist = (n * f) / max(f - stored * (f - n), n);
    return dist - worldBias > lookDist ? 0.0 : 1.0;
}

float3 SamplePointShadow(
    sampler2D shadowSampler,
    float4 rect,
    float3 lightPos,
    float range,
    float3 worldPos,
    float ndotl,
    float3 toLight,
    float slot)
{
    // Do not reconstruct CreateLookAt as a float4x4 here. Uniform matrices are
    // transposed on upload; a PS-built matrix is not. -Y's 3x3 equals its
    // transpose so overhead umbrae still lined up; +X/+Z did not, and a side
    // lamp only showed the -Y stamp under the cube.
    // 1 tap. Receiver PCF cannot move a quantized caster silhouette: the umbra
    // edge still jumps by 1 face texel × length when the lamp moves. Atlas UV
    // 2×2 grew crosses; a large direction kernel only softened Low. Point Soft
    // stays 1 tap (ISS-E11-01).
    float4 p = ShadowParamsOf(slot);
    float4 tn = ShadowTintNearOf(slot);
    float toLightDist = length(worldPos - lightPos);
    float push = (p.y > 0 ? p.y : ShadowNormalBias) * saturate(toLightDist / 25.0);
    float3 samplePos = worldPos - toLight * push;
    float lit = PointFaceLit(
        shadowSampler,
        rect,
        samplePos - lightPos,
        range,
        ndotl,
        tn.w > 0 ? tn.w : 0.2,
        p.x > 0 ? p.x : ShadowBias);
    return ApplyShadowFactor(lit, p.z, tn.xyz);
}

float3 LightContribution(
    float3 worldPos,
    float3 normal,
    float3 color,
    float3 position,
    float3 travel,
    float type,
    float range,
    float inner,
    float outer,
    sampler2D shadowSampler,
    float4x4 lightViewProjection,
    float4 shadowRect,
    float slot)
{
    if (type < 0)
    {
        return float3(0, 0, 0);
    }

    float3 toLight;
    float atten = 1;
    if (type < 0.5)
    {
        toLight = -travel;
    }
    else
    {
        float3 delta = position - worldPos;
        float dist = length(delta);
        if (dist < 0.0001 || dist > range)
        {
            return float3(0, 0, 0);
        }

        toLight = delta / dist;
        atten = 1 - saturate(dist / range);
        atten *= atten;
        if (type > 1.5)
        {
            float cone = dot(-toLight, travel);
            atten *= saturate((cone - outer) / max(inner - outer, 0.0001));
        }
    }

    float ndotl = saturate(dot(normal, toLight));
    float3 shadow = type > 0.5 && type < 1.5
        ? SamplePointShadow(shadowSampler, shadowRect, position, range, worldPos, ndotl, toLight, slot)
        : SampleShadow(shadowSampler, lightViewProjection, shadowRect, worldPos, ndotl, toLight, slot);
    return color * ndotl * atten * shadow;
}

float3 AdditionalContribution(float3 worldPos, float3 normal, float slot)
{
    float baseU = slot * 9.0 + 0.5;
    float4 a = tex2Dlod(AdditionalLightsSampler, float4(baseU / 72.0, 0.5, 0, 0));
    if (a.w < 0)
    {
        return float3(0, 0, 0);
    }

    float4 b = tex2Dlod(AdditionalLightsSampler, float4((baseU + 1.0) / 72.0, 0.5, 0, 0));
    float4 c = tex2Dlod(AdditionalLightsSampler, float4((baseU + 2.0) / 72.0, 0.5, 0, 0));
    float4 d = tex2Dlod(AdditionalLightsSampler, float4((baseU + 3.0) / 72.0, 0.5, 0, 0));
    float3 toLight;
    float atten = 1;
    if (a.w < 0.5)
    {
        toLight = -c.xyz;
    }
    else
    {
        float3 delta = b.xyz - worldPos;
        float dist = length(delta);
        if (dist < 0.0001 || dist > b.w)
        {
            return float3(0, 0, 0);
        }

        toLight = delta / dist;
        atten = 1 - saturate(dist / b.w);
        atten *= atten;
        if (a.w > 1.5)
        {
            float cone = dot(-toLight, c.xyz);
            atten *= saturate((cone - d.x) / max(c.w - d.x, 0.0001));
        }
    }

    float ndotl = saturate(dot(normal, toLight));
    float3 shadow = float3(1, 1, 1);
    if (d.y > 0.5)
    {
        float4 rect = tex2Dlod(AdditionalLightsSampler, float4((baseU + 4.0) / 72.0, 0.5, 0, 0));
        float slot = d.z;
        if (a.w > 0.5 && a.w < 1.5)
        {
            shadow = SamplePointShadow(ShadowMapSampler0, rect, b.xyz, b.w, worldPos, ndotl, toLight, slot);
        }
        else
        {
            float4 r0 = tex2Dlod(AdditionalLightsSampler, float4((baseU + 5.0) / 72.0, 0.5, 0, 0));
            float4 r1 = tex2Dlod(AdditionalLightsSampler, float4((baseU + 6.0) / 72.0, 0.5, 0, 0));
            float4 r2 = tex2Dlod(AdditionalLightsSampler, float4((baseU + 7.0) / 72.0, 0.5, 0, 0));
            float4 r3 = tex2Dlod(AdditionalLightsSampler, float4((baseU + 8.0) / 72.0, 0.5, 0, 0));
            float4x4 vp = float4x4(r0, r1, r2, r3);
            shadow = SampleShadow(ShadowMapSampler0, vp, rect, worldPos, ndotl, toLight, slot);
        }
    }

    return a.xyz * ndotl * atten * shadow;
}

float4 LitPS(LitVSOutput input) : COLOR
{
    float3 albedo = DiffuseColor;
    if (TextureEnabled > 0.5)
    {
        albedo *= tex2D(TextureSampler, input.TexCoord).rgb;
    }

    float3 n = normalize(input.Normal);
    float3 lighting = AmbientColor;
    if (LightCount > 0.5)
    {
        lighting += LightContribution(
            input.WorldPos, n, LightColor0, LightPosition0, LightDirection0,
            LightType0, LightRange0, LightInner0, LightOuter0,
            ShadowMapSampler0, LightViewProjection0, ShadowRect0, 0);
    }

    if (LightCount > 1.5)
    {
        lighting += LightContribution(
            input.WorldPos, n, LightColor1, LightPosition1, LightDirection1,
            LightType1, LightRange1, LightInner1, LightOuter1,
            ShadowMapSampler0, LightViewProjection1, ShadowRect1, 1);
    }

    if (LightCount > 2.5)
    {
        lighting += LightContribution(
            input.WorldPos, n, LightColor2, LightPosition2, LightDirection2,
            LightType2, LightRange2, LightInner2, LightOuter2,
            ShadowMapSampler0, LightViewProjection2, ShadowRect2, 2);
    }

    if (AdditionalLightCount > 0.5) lighting += AdditionalContribution(input.WorldPos, n, 0);
    if (AdditionalLightCount > 1.5) lighting += AdditionalContribution(input.WorldPos, n, 1);
    if (AdditionalLightCount > 2.5) lighting += AdditionalContribution(input.WorldPos, n, 2);
    if (AdditionalLightCount > 3.5) lighting += AdditionalContribution(input.WorldPos, n, 3);
    if (AdditionalLightCount > 4.5) lighting += AdditionalContribution(input.WorldPos, n, 4);
    if (AdditionalLightCount > 5.5) lighting += AdditionalContribution(input.WorldPos, n, 5);
    if (AdditionalLightCount > 6.5) lighting += AdditionalContribution(input.WorldPos, n, 6);
    if (AdditionalLightCount > 7.5) lighting += AdditionalContribution(input.WorldPos, n, 7);

    return float4(albedo * lighting, 1);
}

technique ShadowDepth
{
    pass P0
    {
        VertexShader = compile VS_SHADERMODEL DepthVS();
        PixelShader = compile PS_SHADERMODEL DepthPS();
    }
}

technique MeshLit
{
    pass P0
    {
        VertexShader = compile VS_SHADERMODEL LitVS();
        PixelShader = compile PS_SHADERMODEL LitPS();
    }
}
