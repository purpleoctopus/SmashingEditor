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

texture Texture;
sampler TextureSampler = sampler_state { Texture = <Texture>; MinFilter = Linear; MagFilter = Linear; };

texture MaskTexture;
sampler MaskSampler = sampler_state { Texture = <MaskTexture>; MinFilter = Linear; MagFilter = Linear; };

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

float3 LightContribution(
    float3 worldPos,
    float3 normal,
    float3 viewDir,
    float4 packA,
    float4 packB,
    float4 packC,
    float outer)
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
    return packA.xyz * atten * (ndotl + SpecularColor * spec);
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
        lighting += LightContribution(input.WorldPos, n, viewDir, LightA0, LightB0, LightC0, LightOuter0);
    }

    if (LightCount > 1)
    {
        lighting += LightContribution(input.WorldPos, n, viewDir, LightA1, LightB1, LightC1, LightOuter1);
    }

    if (LightCount > 2)
    {
        lighting += LightContribution(input.WorldPos, n, viewDir, LightA2, LightB2, LightC2, LightOuter2);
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
