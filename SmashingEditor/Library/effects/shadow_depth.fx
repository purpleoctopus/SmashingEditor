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
};

DepthVSOutput DepthVS(DepthVSInput input)
{
    DepthVSOutput output;
    float4 pos = input.Position;
    pos.xyz -= input.Normal * CasterInset;
    float4 clip = mul(pos, LightWorldViewProjection);
    output.Position = clip;
    output.ClipZW = clip.zw;
    return output;
}

float4 DepthPS(DepthVSOutput input) : COLOR
{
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
