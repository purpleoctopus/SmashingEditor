using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using SmashingEditor.World;

namespace SmashingEditor.World.Runtime;

public sealed class WorldRenderer : IDisposable
{
    private static readonly Color MeshTint = Color.White;
    private static readonly Color SpriteTint = new(72, 168, 196);

    private readonly GraphicsDevice _device;
    private readonly PrimitiveMeshes _primitives;
    private readonly BasicEffect _lit;
    private readonly WorldAssets _assets;
    private readonly WorldShadows _shadows;
    private readonly Texture2D _additionalBuffer;
    private readonly Vector4[] _additionalScratch = new Vector4[WorldLighting.AdditionalTextureWidth];
    private PackedLight[] _shadowLights = [];

    public WorldRenderer(GraphicsDevice device, WorldAssets assets)
    {
        _device = device;
        _assets = assets;
        _primitives = new PrimitiveMeshes(device);
        _shadows = new WorldShadows(device, assets.Effect(WorldShadows.DepthEffectAsset));
        _additionalBuffer = WorldLighting.CreateAdditionalBuffer(device);
        _lit = new BasicEffect(device)
        {
            LightingEnabled = true,
            TextureEnabled = false,
            VertexColorEnabled = false,
            PreferPerPixelLighting = false
        };
        _lit.EnableDefaultLighting();
        _lit.AmbientLightColor = new Vector3(0.28f);
    }

    public void Draw(
        LoadedWorld world,
        WorldSpawn[] spawns,
        PackedLight[] lights,
        Matrix view,
        Matrix projection,
        Vector3 cameraPosition,
        Color? clearColor = null)
    {
        _shadowLights = WorldLighting.SelectShadowCasters(lights);
        DrawShadowMaps(spawns, lights, world.Objects, cameraPosition);
        // DesktopGL discards the backbuffer when the shadow RT is unbound.
        _device.Clear(clearColor ?? Color.CornflowerBlue);

        _lit.View = view;
        _lit.Projection = projection;

        _device.DepthStencilState = DepthStencilState.Default;
        _device.BlendState = BlendState.Opaque;
        _device.RasterizerState = RasterizerState.CullClockwise;
        _device.SamplerStates[0] = SamplerState.LinearClamp;
        _device.SamplerStates[1] = SamplerState.PointClamp;
        _device.SamplerStates[2] = SamplerState.PointClamp;
        _device.SamplerStates[3] = SamplerState.PointClamp;

        for (int i = 0; i < spawns.Length; i++)
        {
            WorldObject obj = spawns[i].Source;
            if (!obj.Visible || !obj.RendererEnabled || !WorldMath.DrawsMesh(obj))
            {
                continue;
            }

            DrawMesh(obj, spawns[i], lights, view, projection, cameraPosition);
        }

        List<(WorldSpawn Spawn, float Distance)> sprites = [];
        for (int i = 0; i < spawns.Length; i++)
        {
            WorldObject obj = spawns[i].Source;
            if (!obj.Visible || !obj.RendererEnabled || !WorldMath.DrawsSprite(obj))
            {
                continue;
            }

            float distance = Vector3.DistanceSquared(spawns[i].Origin, cameraPosition);
            sprites.Add((spawns[i], distance));
        }

        sprites.Sort(static (a, b) =>
        {
            int layer = a.Spawn.Source.Layer.CompareTo(b.Spawn.Source.Layer);
            return layer != 0 ? layer : b.Distance.CompareTo(a.Distance);
        });

        _device.RasterizerState = RasterizerState.CullNone;
        _device.DepthStencilState = DepthStencilState.DepthRead;
        _device.BlendState = BlendState.AlphaBlend;

        for (int i = 0; i < sprites.Count; i++)
        {
            DrawSprite(sprites[i].Spawn, world.Objects, view, projection, cameraPosition, lights);
        }
    }

    public void Dispose()
    {
        _primitives.Dispose();
        _lit.Dispose();
        _additionalBuffer.Dispose();
        _shadows.Dispose();
    }

    private void DrawShadowMaps(
        WorldSpawn[] spawns,
        PackedLight[] lights,
        IReadOnlyList<WorldObject> objects,
        Vector3 cameraPosition)
    {
        if (!_shadows.Available || _shadows.Depth is null)
        {
            return;
        }

        int count = _shadows.BuildCameras(_shadowLights, spawns, objects, _assets, cameraPosition);
        if (count > 0)
        {
            _shadowLights = _shadows.PackedLights;
        }

        if (count == 0)
        {
            return;
        }

        Effect depth = _shadows.Depth;
        EffectTechnique? technique = depth.Techniques["ShadowDepth"] ?? (depth.Techniques.Count > 0 ? depth.Techniques[0] : null);
        if (technique is null)
        {
            return;
        }

        depth.CurrentTechnique = technique;
        Viewport previous = _device.Viewport;
        RenderTargetBinding[] previousTargets = _device.GetRenderTargets();
        _device.DepthStencilState = DepthStencilState.Default;
        _device.BlendState = BlendState.Opaque;
        _shadows.BeginAtlas();
        for (int light = 0; light < count; light++)
        {
            if (!_shadows.IsLit(light))
            {
                continue;
            }

            Vector3 origin = _shadows.LightOrigin(light);
            float type = _shadows.IsPoint(light) ? 1f : _shadows.HasOrigin(light) ? 2f : 0f;
            depth.Parameters["LightPosition"]?.SetValue(origin);
            depth.Parameters["LightType"]?.SetValue(type);
            depth.Parameters["LightPosition0"]?.SetValue(origin);
            depth.Parameters["LightType0"]?.SetValue(type);
            if (_shadows.IsPoint(light))
            {
                for (int face = 0; face < WorldShadows.CubeFaceCount; face++)
                {
                    if (!_shadows.TryPointFaceViewProjection(light, face, out Matrix faceVp))
                    {
                        continue;
                    }

                    _shadows.BeginFace(light, face);
                    for (int i = 0; i < spawns.Length; i++)
                    {
                        DrawCaster(spawns[i], objects, cameraPosition, depth, faceVp);
                    }
                }

                continue;
            }

            _shadows.BeginTile(light);
            Matrix lightViewProjection = _shadows.LightViewProjection(light);
            for (int i = 0; i < spawns.Length; i++)
            {
                DrawCaster(spawns[i], objects, cameraPosition, depth, lightViewProjection);
            }
        }

        _shadows.EndMaps(previous, previousTargets);
    }

    private void DrawCaster(
        WorldSpawn spawn,
        IReadOnlyList<WorldObject> objects,
        Vector3 cameraPosition,
        Effect depth,
        Matrix lightViewProjection)
    {
        WorldObject obj = spawn.Source;
        if (!obj.Visible || !obj.RendererEnabled || (!WorldMath.DrawsMesh(obj) && !WorldMath.DrawsSprite(obj)))
        {
            return;
        }

        if (WorldMath.DrawsSprite(obj))
        {
            _device.RasterizerState = _shadows.DepthRaster;
            Texture2D? texture = string.IsNullOrWhiteSpace(obj.SpriteAsset) ? null : _assets.Texture(obj.SpriteAsset);
            Point? pixels = texture is null ? null : new Point(texture.Width, texture.Height);
            Vector3 visual = WorldMath.SpriteVisualScale(obj, pixels);
            Matrix world = WorldMath.SpriteWorld(obj, objects, visual, cameraPosition);
            DrawDepth(depth, world, lightViewProjection, _primitives.QuadVertices, _primitives.QuadIndices, _primitives.QuadPrimitives, inset: 0f);
            return;
        }

        Model? model = string.IsNullOrWhiteSpace(obj.MeshAsset) ? null : _assets.Model(obj.MeshAsset);
        _device.RasterizerState = _shadows.CasterRaster(false, spawn.World, model is not null);
        float inset = _shadows.CasterInset(false, spawn.World, model is not null);
        if (model is not null)
        {
            Matrix[] bones = new Matrix[model.Bones.Count];
            model.CopyAbsoluteBoneTransformsTo(bones);
            foreach (ModelMesh mesh in model.Meshes)
            {
                Matrix meshWorld = bones[mesh.ParentBone.Index] * spawn.World;
                foreach (ModelMeshPart part in mesh.MeshParts)
                {
                    _device.SetVertexBuffer(part.VertexBuffer);
                    _device.Indices = part.IndexBuffer;
                    depth.Parameters["World"]?.SetValue(meshWorld);
                    depth.Parameters["WorldInverseTranspose"]?.SetValue(WorldInverseTranspose(meshWorld));
                    depth.Parameters["LightWorldViewProjection"]?.SetValue(meshWorld * lightViewProjection);
                    depth.Parameters["CasterInset"]?.SetValue(inset);
                    DrawPart(depth, part);
                }
            }

            return;
        }

        bool sphere = obj.MeshShape == WorldMeshShape.Sphere;
        VertexBuffer vertices = sphere ? _primitives.SphereVertices : _primitives.CubeVertices;
        IndexBuffer indices = sphere ? _primitives.SphereIndices : _primitives.CubeIndices;
        int primitives = sphere ? _primitives.SpherePrimitives : _primitives.CubePrimitives;
        DrawDepth(depth, spawn.World, lightViewProjection, vertices, indices, primitives, inset);
    }

    private void DrawDepth(Effect depth, Matrix world, Matrix lightViewProjection, VertexBuffer vertices, IndexBuffer indices, int primitiveCount, float inset)
    {
        depth.Parameters["World"]?.SetValue(world);
        depth.Parameters["WorldInverseTranspose"]?.SetValue(WorldInverseTranspose(world));
        depth.Parameters["LightWorldViewProjection"]?.SetValue(world * lightViewProjection);
        depth.Parameters["CasterInset"]?.SetValue(inset);
        DrawIndexedEffect(depth, vertices, indices, primitiveCount);
    }

    private static Matrix WorldInverseTranspose(Matrix world) => Matrix.Transpose(Matrix.Invert(world));

    private void DrawMesh(WorldObject obj, WorldSpawn spawn, PackedLight[] lights, Matrix view, Matrix projection, Vector3 cameraPosition)
    {
        Model? model = string.IsNullOrWhiteSpace(obj.MeshAsset) ? null : _assets.Model(obj.MeshAsset);
        Effect? custom = string.IsNullOrWhiteSpace(obj.RendererEffect) ? null : _assets.Effect(obj.RendererEffect);
        Matrix world = spawn.World;

        if (model is not null)
        {
            DrawModel(model, obj, world, lights, view, projection, custom, cameraPosition);
            return;
        }

        bool sphere = obj.MeshShape == WorldMeshShape.Sphere;
        VertexBuffer vertices = sphere ? _primitives.SphereVertices : _primitives.CubeVertices;
        IndexBuffer indices = sphere ? _primitives.SphereIndices : _primitives.CubeIndices;
        int primitives = sphere ? _primitives.SpherePrimitives : _primitives.CubePrimitives;
        DrawIndexed(obj, world, lights, view, projection, custom, vertices, indices, primitives, MeshTint.ToVector3(), texture: null, cameraPosition);
    }

    private void DrawModel(
        Model model,
        WorldObject obj,
        Matrix world,
        PackedLight[] lights,
        Matrix view,
        Matrix projection,
        Effect? custom,
        Vector3 cameraPosition)
    {
        Matrix[] bones = new Matrix[model.Bones.Count];
        model.CopyAbsoluteBoneTransformsTo(bones);
        foreach (ModelMesh mesh in model.Meshes)
        {
            Matrix meshWorld = bones[mesh.ParentBone.Index] * world;
            foreach (ModelMeshPart part in mesh.MeshParts)
            {
                Texture2D? texture = null;
                if (part.Effect is BasicEffect baked)
                {
                    texture = baked.Texture;
                }

                _device.SetVertexBuffer(part.VertexBuffer);
                _device.Indices = part.IndexBuffer;
                if (custom is not null && TryCustom(custom, obj, meshWorld, view, projection, Vector3.One, texture, lights, cameraPosition))
                {
                    DrawPart(custom, part);
                    continue;
                }

                WorldLighting.Apply(_lit, lights, meshWorld.Translation);
                _lit.World = meshWorld;
                _lit.TextureEnabled = texture is not null;
                _lit.Texture = texture;
                _lit.DiffuseColor = Vector3.One;
                DrawPart(_lit, part);
                _lit.Texture = null;
                _lit.TextureEnabled = false;
            }
        }
    }

    private void DrawSprite(
        WorldSpawn spawn,
        IReadOnlyList<WorldObject> objects,
        Matrix view,
        Matrix projection,
        Vector3 cameraPosition,
        PackedLight[] lights)
    {
        WorldObject obj = spawn.Source;
        Texture2D? texture = string.IsNullOrWhiteSpace(obj.SpriteAsset) ? null : _assets.Texture(obj.SpriteAsset);
        Point? pixels = texture is null ? null : new Point(texture.Width, texture.Height);
        Vector3 visual = WorldMath.SpriteVisualScale(obj, pixels);
        Matrix world = WorldMath.SpriteWorld(obj, objects, visual, cameraPosition);

        _device.SamplerStates[0] = obj.SpriteFilter == WorldTextureFilter.Linear
            ? SamplerState.LinearClamp
            : SamplerState.PointClamp;

        Effect? custom = string.IsNullOrWhiteSpace(obj.RendererEffect) ? null : _assets.Effect(obj.RendererEffect);
        Vector3 diffuse = texture is null ? SpriteTint.ToVector3() : Vector3.One;
        DrawIndexed(
            obj,
            world,
            lights,
            view,
            projection,
            custom,
            _primitives.QuadVertices,
            _primitives.QuadIndices,
            _primitives.QuadPrimitives,
            diffuse,
            texture,
            cameraPosition,
            lit: false);
    }

    private void DrawIndexed(
        WorldObject obj,
        Matrix world,
        PackedLight[] lights,
        Matrix view,
        Matrix projection,
        Effect? custom,
        VertexBuffer vertices,
        IndexBuffer indices,
        int primitiveCount,
        Vector3 diffuse,
        Texture2D? texture,
        Vector3 cameraPosition,
        bool lit = true)
    {
        if (custom is not null && TryCustom(custom, obj, world, view, projection, diffuse, texture, lights, cameraPosition))
        {
            DrawIndexedEffect(custom, vertices, indices, primitiveCount);
            return;
        }

        if (lit)
        {
            WorldLighting.Apply(_lit, lights, world.Translation);
            _lit.LightingEnabled = true;
        }
        else
        {
            _lit.LightingEnabled = false;
        }

        _lit.World = world;
        _lit.TextureEnabled = texture is not null;
        _lit.Texture = texture;
        _lit.DiffuseColor = diffuse;
        DrawIndexedEffect(_lit, vertices, indices, primitiveCount);
        _lit.Texture = null;
        _lit.TextureEnabled = false;
        _lit.LightingEnabled = true;
    }

    private bool TryCustom(
        Effect effect,
        WorldObject obj,
        Matrix world,
        Matrix view,
        Matrix projection,
        Vector3 diffuse,
        Texture2D? texture,
        PackedLight[] lights,
        Vector3 cameraPosition)
    {
        try
        {
            WorldLighting.ApplyCustom(effect, world, view, projection, diffuse, texture, obj.RendererMaps, obj.RendererParams, _assets, _shadowLights.Length > 0 ? _shadowLights : lights, cameraPosition);
            WorldLighting.BindAdditional(
                effect,
                _additionalBuffer,
                _additionalScratch,
                lights,
                _shadowLights,
                world.Translation,
                WorldLighting.ObjectRadius(world),
                _shadows);
            _shadows.BindReceivers(effect);
            return effect.CurrentTechnique is not null;
        }
        catch (Exception exception)
        {
            Console.WriteLine($"World effect '{obj.RendererEffect}' skipped: {exception.Message}");
            return false;
        }
    }

    private void DrawIndexedEffect(Effect effect, VertexBuffer vertices, IndexBuffer indices, int primitiveCount)
    {
        _device.SetVertexBuffer(vertices);
        _device.Indices = indices;
        foreach (EffectPass pass in effect.CurrentTechnique.Passes)
        {
            pass.Apply();
            _device.DrawIndexedPrimitives(PrimitiveType.TriangleList, 0, 0, primitiveCount);
        }
    }

    private void DrawPart(Effect effect, ModelMeshPart part)
    {
        foreach (EffectPass pass in effect.CurrentTechnique.Passes)
        {
            pass.Apply();
            _device.DrawIndexedPrimitives(
                PrimitiveType.TriangleList,
                part.VertexOffset,
                part.StartIndex,
                part.PrimitiveCount);
        }
    }
}
