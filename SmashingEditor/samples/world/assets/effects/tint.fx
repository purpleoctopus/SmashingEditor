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
float3 DiffuseColor = float3(1, 1, 1);
float3 TintColor = float3(1.15, 0.95, 0.75);
float TextureEnabled = 0;
float MaskEnabled = 0;

texture Texture;
sampler TextureSampler = sampler_state { Texture = <Texture>; };

texture MaskTexture;
sampler MaskSampler = sampler_state { Texture = <MaskTexture>; };

struct VertexShaderInput
{
    float4 Position : POSITION0;
    float3 Normal : NORMAL0;
    float2 TexCoord : TEXCOORD0;
};

struct VertexShaderOutput
{
    float4 Position : SV_POSITION;
    float2 TexCoord : TEXCOORD0;
};

VertexShaderOutput MainVS(VertexShaderInput input)
{
    VertexShaderOutput output;
    output.Position = mul(mul(mul(input.Position, World), View), Projection);
    output.TexCoord = input.TexCoord;
    return output;
}

float4 MainPS(VertexShaderOutput input) : COLOR
{
    float4 albedo = float4(DiffuseColor, 1);
    if (TextureEnabled > 0.5)
    {
        albedo *= tex2D(TextureSampler, input.TexCoord);
    }

    float mask = 1;
    if (MaskEnabled > 0.5)
    {
        mask = tex2D(MaskSampler, input.TexCoord).r;
    }

    return float4(albedo.rgb * TintColor, albedo.a * mask);
}

technique Tint
{
    pass P0
    {
        VertexShader = compile VS_SHADERMODEL MainVS();
        PixelShader = compile PS_SHADERMODEL MainPS();
    }
}
