#if OPENGL
#define SV_POSITION POSITION
#define VS_SHADERMODEL vs_3_0
#define PS_SHADERMODEL ps_3_0
#else
#define VS_SHADERMODEL vs_4_0_level_9_3
#define PS_SHADERMODEL ps_4_0_level_9_3
#endif

// Depth-only pass. Same LightWorldViewProjection as Lighting.fx.
// Divide clip.zw in the pixel shader (TEXCOORD copy of the mul, not POSITION.zw).
// CasterInset pulls closed meshes inward so CullNone fronts do not self-shadow at low res.
float4x4 LightWorldViewProjection;
float4x4 World;
float4x4 WorldInverseTranspose;
float3 LightPosition = float3(0, 0, 0);
float LightType = 0;
float CasterInset = 0;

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

DepthVSOutput DepthVS(DepthVSInput input)
{
    DepthVSOutput output;
    float4 pos = input.Position;
    // Spot/directional keep the inset. Point cubemap faces skip it: each face
    // translating along its own normal makes the −Y square larger than the
    // side trapezoid. CasterInset still flags closed meshes for the facing clip.
    if (LightType < 0.5 || LightType > 1.5)
    {
        pos.xyz -= input.Normal * CasterInset;
    }
    float4 clip = mul(pos, LightWorldViewProjection);
    output.Position = clip;
    output.ClipZW = clip.zw;
    // clip.w is look-axis depth, so a cube side under an overhead lamp has
    // Δw ≈ 0 and still rasterizes. N·(light − pos) is negative on those
    // back faces; they overlap the top at each 90° corner. LightType is 0
    // for directional (no origin). Thin casters skip this (Facing stays 1).
    output.Facing = 1;
    if (CasterInset > 0 && LightType > 0.5)
    {
        float3 worldP = mul(pos, World).xyz;
        float3 worldN = mul(float4(input.Normal, 0), WorldInverseTranspose).xyz;
        output.Facing = dot(worldN, LightPosition - worldP);
    }
    return output;
}

float4 DepthPS(DepthVSOutput input) : COLOR
{
    clip(input.Facing);
    return float4(input.ClipZW.x / input.ClipZW.y, 0, 0, 1);
}

technique ShadowDepth
{
    pass P0
    {
        VertexShader = compile VS_SHADERMODEL DepthVS();
        PixelShader = compile PS_SHADERMODEL DepthPS();
    }
}
