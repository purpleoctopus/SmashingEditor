using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using SmashingEditor.Core.Scenes;

namespace SmashingEditor.App;

/// <summary>
/// Draws mesh cubes and sprite quads from shared buffers. Geometry is unit-sized and centered
/// on the origin; each object supplies its world matrix.
/// </summary>
internal sealed class PlaceholderRenderer : IDisposable
{
    private static readonly Color MeshColor = Color.White;
    private static readonly Color SpriteColor = new(72, 168, 196);
    private static readonly Color SelectionColor = new(250, 220, 80);
    private static readonly Color MissingColor = new(220, 64, 96);
    private static readonly Color PendingColor = new(160, 160, 168);

    private static readonly int[] BoxEdges =
    [
        0, 1, 1, 2, 2, 3, 3, 0,
        4, 5, 5, 6, 6, 7, 7, 4,
        0, 4, 1, 5, 2, 6, 3, 7
    ];

    private readonly VertexBuffer _cubeVertices;
    private readonly IndexBuffer _cubeIndices;
    private readonly VertexBuffer _sphereVertices;
    private readonly IndexBuffer _sphereIndices;
    private readonly int _spherePrimitives;
    private readonly VertexBuffer _quadVertices;
    private readonly IndexBuffer _quadIndices;
    private readonly BasicEffect _litEffect;
    private readonly BasicEffect _lineEffect;
    private readonly SceneShadows _shadows;
    private readonly Texture2D _whiteAlbedo;
    private readonly VertexPositionColor[] _selectionLines = new VertexPositionColor[24];
    private readonly List<VertexPositionColor> _colliderLines = [];
    private readonly List<SceneObject> _sprites = [];
    private readonly SceneObject[] _visibleLights = new SceneObject[SceneLighting.MaxVisibleLights];
    private readonly SceneObject[] _previewLights = new SceneObject[SceneLighting.MaxAtlasLights];
    private readonly SceneObject[] _shadowObjects = new SceneObject[SceneLighting.MaxAtlasLights];
    private readonly SceneObject[] _additionalLights = new SceneObject[SceneLighting.MaxAdditionalLights];
    private readonly ShadowCamera[] _shadowCameras = new ShadowCamera[SceneLighting.MaxAtlasLights];
    private readonly Rectangle[] _packedPixels = new Rectangle[SceneLighting.MaxAtlasLights];
    private readonly Vector4[] _packedRects = new Vector4[SceneLighting.MaxAtlasLights];
    private readonly bool[] _packedIsPoint = new bool[SceneLighting.MaxAtlasLights];
    private readonly int[] _packedRequested = new int[SceneLighting.MaxAtlasLights];
    private readonly Texture2D _additionalBuffer;
    private readonly Vector4[] _additionalScratch = new Vector4[SceneLighting.AdditionalTextureWidth];
    private readonly Texture2D _shadowParamBuffer;
    private readonly Vector4[] _shadowParamScratch = new Vector4[SceneLighting.ShadowParamTextureWidth];
    private IReadOnlyList<SceneObject> _drawObjects = [];
    private int _visibleLightCount;
    private int _shadowCasterCount;
    private int _shadowLightCount;
    private float _shadowStrength = 1f;

    public PlaceholderRenderer(GraphicsDevice graphicsDevice, Effect? lighting = null)
    {
        BuildCube(out VertexPositionNormalTexture[] cubeVerts, out short[] cubeInds);
        _cubeVertices = CreateVertexBuffer(graphicsDevice, cubeVerts);
        _cubeIndices = CreateIndexBuffer(graphicsDevice, cubeInds);

        BuildSphere(out VertexPositionNormalTexture[] sphereVerts, out short[] sphereInds);
        _sphereVertices = CreateVertexBuffer(graphicsDevice, sphereVerts);
        _sphereIndices = CreateIndexBuffer(graphicsDevice, sphereInds);
        _spherePrimitives = sphereInds.Length / 3;

        BuildQuad(out VertexPositionNormalTexture[] quadVerts, out short[] quadInds);
        _quadVertices = CreateVertexBuffer(graphicsDevice, quadVerts);
        _quadIndices = CreateIndexBuffer(graphicsDevice, quadInds);

        _litEffect = new BasicEffect(graphicsDevice)
        {
            LightingEnabled = true,
            TextureEnabled = false,
            VertexColorEnabled = false,
            PreferPerPixelLighting = false
        };
        _litEffect.EnableDefaultLighting();
        _litEffect.AmbientLightColor = new Vector3(0.28f);

        _shadows = new SceneShadows(graphicsDevice, lighting);
        _whiteAlbedo = new Texture2D(graphicsDevice, 1, 1);
        _whiteAlbedo.SetData([Color.White]);
        _additionalBuffer = SceneLighting.CreateAdditionalBuffer(graphicsDevice);
        _shadowParamBuffer = SceneLighting.CreateShadowParamBuffer(graphicsDevice);

        _lineEffect = new BasicEffect(graphicsDevice)
        {
            LightingEnabled = false,
            TextureEnabled = false,
            VertexColorEnabled = true
        };
    }

    public void Draw(
        GraphicsDevice graphicsDevice,
        IReadOnlyList<SceneObject> objects,
        IReadOnlyList<string> selectedIds,
        Vector3 cameraPosition,
        Matrix view,
        Matrix projection,
        Func<SceneObject, PreviewSlot>? preview = null,
        Func<SceneObject, CustomPreview>? customPreview = null,
        float pixelsPerUnit = 100f,
        bool renderLights = true,
        Action? afterShadowMaps = null,
        int shadowResolution = SceneShadows.DefaultMapSize,
        float shadowStrength = 1f,
        ColliderEditTarget colliderEdit = ColliderEditTarget.None)
    {
        graphicsDevice.DepthStencilState = DepthStencilState.Default;
        graphicsDevice.BlendState = BlendState.Opaque;
        graphicsDevice.SamplerStates[0] = SamplerState.LinearClamp;

        _litEffect.View = view;
        _litEffect.Projection = projection;
        _lineEffect.View = view;
        _lineEffect.Projection = projection;
        _lineEffect.World = Matrix.Identity;
        _drawObjects = objects;
        _visibleLightCount = SceneLighting.CollectVisibleLights(objects, _visibleLights);
        _shadowCasterCount = SceneLighting.SelectShadowCasters(
            _visibleLights.AsSpan(0, _visibleLightCount),
            _previewLights);
        _shadowLightCount = 0;
        _shadowStrength = shadowStrength;

        if (renderLights && _shadows.Effect is not null)
        {
            int shadowLights = BuildShadowCameras(objects, cameraPosition, preview, pixelsPerUnit);
            _shadowLightCount = shadowLights;
            _shadows.EnsureSize(shadowResolution, shadowLights);
            if (_shadows.Available && shadowLights > 0)
            {
                for (int i = 0; i < shadowLights; i++)
                {
                    _packedIsPoint[i] = _shadowCameras[i].IsPoint;
                    _packedRequested[i] = _shadowCameras[i].Sample.Resolution;
                }

                int packed = ShadowAtlas.Pack(
                    _packedIsPoint.AsSpan(0, shadowLights),
                    _shadows.MapSize,
                    _packedPixels,
                    out _,
                    _packedRequested.AsSpan(0, shadowLights));
                _shadowLightCount = packed;
                for (int i = 0; i < packed; i++)
                {
                    _packedRects[i] = ShadowAtlas.ToUv(_packedPixels[i], _shadows.MapSize);
                }

                if (packed > 0)
                {
                    DrawShadowMaps(graphicsDevice, objects, cameraPosition, preview, pixelsPerUnit, packed);
                }
            }

            if (_shadows.Available)
            {
                _shadows.BindLights(
                    _shadows.Effect,
                    _shadowCameras,
                    _packedRects,
                    _shadowLightCount,
                    shadowStrength);
                BindShadowParams(_shadows.Effect);
            }
            graphicsDevice.SamplerStates[0] = SamplerState.LinearClamp;
            graphicsDevice.BlendState = BlendState.Opaque;
            graphicsDevice.DepthStencilState = DepthStencilState.Default;
            graphicsDevice.RasterizerState = RasterizerState.CullClockwise;
        }

        // Shadow maps switch the render target and can discard prior backbuffer draws on DesktopGL.
        afterShadowMaps?.Invoke();

        List<SceneObject> selected = [];
        _sprites.Clear();

        for (int i = 0; i < objects.Count; i++)
        {
            SceneObject obj = objects[i];
            if (!obj.Render.Visible)
            {
                continue;
            }

            if (ContainsId(selectedIds, obj.Id))
            {
                selected.Add(obj);
            }

            if (!SceneComponents.IsDrawable(obj))
            {
                continue;
            }

            if (obj.Sprite is not null)
            {
                _sprites.Add(obj);
                continue;
            }

            PreviewSlot slot = preview?.Invoke(obj) ?? PreviewSlot.Unassigned;
            CustomPreview custom = customPreview?.Invoke(obj) ?? CustomPreview.None;
            DrawMesh(graphicsDevice, obj, slot, custom, cameraPosition, view, projection, objects, renderLights);
        }

        Vector3Data camera = ObjectTransform.FromXna(cameraPosition);
        _sprites.Sort((left, right) => SpriteDrawOrder.Compare(
            left,
            right,
            camera,
            ObjectTransform.FromXna(ObjectTransform.WorldTranslation(left, _drawObjects)),
            ObjectTransform.FromXna(ObjectTransform.WorldTranslation(right, _drawObjects))));
        graphicsDevice.RasterizerState = RasterizerState.CullNone;
        graphicsDevice.DepthStencilState = DepthStencilState.DepthRead;
        graphicsDevice.BlendState = BlendState.AlphaBlend;
        for (int i = 0; i < _sprites.Count; i++)
        {
            graphicsDevice.SamplerStates[0] = SamplerFor(_sprites[i].Render.Filter);
            PreviewSlot slot = preview?.Invoke(_sprites[i]) ?? PreviewSlot.Unassigned;
            CustomPreview custom = customPreview?.Invoke(_sprites[i]) ?? CustomPreview.None;
            DrawSprite(graphicsDevice, _sprites[i], slot, custom, cameraPosition, view, projection, pixelsPerUnit, objects, renderLights);
        }

        graphicsDevice.BlendState = BlendState.Opaque;
        graphicsDevice.DepthStencilState = DepthStencilState.Default;
        for (int i = 0; i < selected.Count; i++)
        {
            PreviewSlot selectedSlot = preview?.Invoke(selected[i]) ?? PreviewSlot.Unassigned;
            DrawSelection(graphicsDevice, selected[i], selectedSlot, cameraPosition, pixelsPerUnit);
        }

        DrawLightMarkers(graphicsDevice, objects);
        DrawCameraMarkers(graphicsDevice, objects);
        DrawColliderWires(graphicsDevice, objects, selectedIds, colliderEdit);
    }

    private void BindAdditional(Effect effect, Matrix world)
    {
        int extra = SceneLighting.FillAdditionalLights(
            _visibleLights.AsSpan(0, _visibleLightCount),
            _shadowObjects.AsSpan(0, _shadowLightCount),
            _drawObjects,
            world.Translation,
            _additionalLights,
            SceneLighting.ObjectRadius(world));
        SceneLighting.BindAdditionalLights(
            effect,
            _additionalBuffer,
            _additionalScratch,
            _additionalLights.AsSpan(0, extra),
            _drawObjects,
            _shadowObjects.AsSpan(0, _shadowLightCount),
            _packedRects.AsSpan(0, _shadowLightCount),
            _shadowCameras.AsSpan(0, _shadowLightCount));
        BindShadowParams(effect);
    }

    private void BindShadowParams(Effect effect)
    {
        SceneLighting.BindShadowParams(
            effect,
            _shadowParamBuffer,
            _shadowParamScratch,
            _shadowCameras.AsSpan(0, _shadowLightCount),
            _shadowLightCount,
            _shadowStrength);
    }

    public void Dispose()
    {
        _cubeVertices.Dispose();
        _cubeIndices.Dispose();
        _sphereVertices.Dispose();
        _sphereIndices.Dispose();
        _quadVertices.Dispose();
        _quadIndices.Dispose();
        _litEffect.Dispose();
        _lineEffect.Dispose();
        _whiteAlbedo.Dispose();
        _additionalBuffer.Dispose();
        _shadowParamBuffer.Dispose();
        _shadows.Dispose();
    }

    private int BuildShadowCameras(
        IReadOnlyList<SceneObject> objects,
        Vector3 cameraPosition,
        Func<SceneObject, PreviewSlot>? preview,
        float pixelsPerUnit)
    {
        if (!ShadowProjection.TrySceneBounds(objects, cameraPosition, preview, pixelsPerUnit, out BoundingSphere scene, out BoundingBox sceneBox, out BoundingBox casters))
        {
            return 0;
        }

        if (SceneLighting.HasAuthoredLights(objects))
        {
            int collected = _shadowCasterCount;
            int used = 0;
            for (int i = 0; i < collected; i++)
            {
                if (ShadowProjection.TryFromLight(_previewLights[i], scene, out ShadowCamera camera, objects, sceneBox, casters))
                {
                    _shadowCameras[used] = camera;
                    _shadowObjects[used] = _previewLights[i];
                    used++;
                }
            }

            return used;
        }

        if (!ShadowProjection.TryDirectional(SceneLighting.DefaultKeyLightDirection, scene, out Matrix view, out Matrix projection))
        {
            return 0;
        }

        _shadowCameras[0] = new ShadowCamera(
            view,
            projection,
            new Vector3(1f, 0.96f, 0.81f),
            Vector3.Zero,
            SceneLighting.DefaultKeyLightDirection,
            ShadowProjection.Dir,
            0f,
            1f,
            1f);
        return 1;
    }

    private void DrawShadowMaps(
        GraphicsDevice graphicsDevice,
        IReadOnlyList<SceneObject> objects,
        Vector3 cameraPosition,
        Func<SceneObject, PreviewSlot>? preview,
        float pixelsPerUnit,
        int lightCount)
    {
        Effect effect = _shadows.Effect!;
        effect.CurrentTechnique = effect.Techniques["ShadowDepth"];
        Viewport previous = graphicsDevice.Viewport;
        RenderTargetBinding[] previousTargets = graphicsDevice.GetRenderTargets();

        graphicsDevice.DepthStencilState = DepthStencilState.Default;
        graphicsDevice.BlendState = BlendState.Opaque;

        graphicsDevice.SetRenderTarget(_shadows.Map);
        graphicsDevice.Viewport = new Viewport(0, 0, _shadows.MapSize, _shadows.MapSize);
        graphicsDevice.Clear(ClearOptions.Target | ClearOptions.DepthBuffer, Color.White, 1f, 0);

        for (int light = 0; light < lightCount; light++)
        {
            ShadowCamera camera = _shadowCameras[light];
            Rectangle tile = _packedPixels[light];
            if (camera.IsPoint)
            {
                int faceSize = Math.Max(tile.Width / ShadowAtlas.PointColumns, 1);
                float closedInset = SceneShadows.ClosedCasterInset(faceSize);
                for (int face = 0; face < ShadowProjection.CubeFaceCount; face++)
                {
                    if (!ShadowProjection.TryPointFace(
                            camera.Position,
                            camera.Range,
                            face,
                            out Matrix faceView,
                            out Matrix faceProj,
                            camera.Sample.Near))
                    {
                        continue;
                    }

                    graphicsDevice.Viewport = _shadows.FaceViewport(tile, face);
                    DrawShadowCasters(
                        graphicsDevice,
                        effect,
                        objects,
                        cameraPosition,
                        preview,
                        pixelsPerUnit,
                        faceView * faceProj,
                        closedInset,
                        camera.Position,
                        camera.Type);
                }

                continue;
            }

            graphicsDevice.Viewport = _shadows.TileViewport(tile);
            DrawShadowCasters(
                graphicsDevice,
                effect,
                objects,
                cameraPosition,
                preview,
                pixelsPerUnit,
                camera.ViewProjection,
                SceneShadows.ClosedCasterInset(Math.Max(tile.Width, 1)),
                camera.Position,
                camera.Type);
        }

        if (previousTargets.Length == 0)
        {
            graphicsDevice.SetRenderTarget(null);
        }
        else
        {
            graphicsDevice.SetRenderTargets(previousTargets);
        }
        graphicsDevice.Viewport = previous;
        effect.CurrentTechnique = effect.Techniques["MeshLit"];
        graphicsDevice.RasterizerState = RasterizerState.CullClockwise;
        graphicsDevice.SamplerStates[1] = SamplerState.PointClamp;
        graphicsDevice.SamplerStates[2] = SamplerState.PointClamp;
        graphicsDevice.SamplerStates[3] = SamplerState.PointClamp;
    }

    private void DrawShadowCasters(
        GraphicsDevice graphicsDevice,
        Effect effect,
        IReadOnlyList<SceneObject> objects,
        Vector3 cameraPosition,
        Func<SceneObject, PreviewSlot>? preview,
        float pixelsPerUnit,
        Matrix lightViewProjection,
        float closedInset,
        Vector3 lightPosition,
        float lightType)
    {
        effect.Parameters["LightPosition0"]?.SetValue(lightPosition);
        effect.Parameters["LightType0"]?.SetValue(lightType);
        for (int i = 0; i < objects.Count; i++)
        {
            SceneObject obj = objects[i];
            if (!SceneComponents.IsDrawable(obj))
            {
                continue;
            }

            PreviewSlot slot = preview?.Invoke(obj) ?? PreviewSlot.Unassigned;
            Vector3 scale = obj.Sprite is not null
                ? ObjectTransform.VisualScale(
                    obj,
                    slot.Status == PreviewStatus.Ready ? slot.PixelSize : null,
                    pixelsPerUnit)
                : ObjectTransform.VisualScale(obj, null, 1f, slot.PipelineScale);
            BoundingBox worldBounds = ObjectTransform.WorldBounds(
                obj,
                cameraPosition,
                scale,
                slot.LocalBounds,
                objects);
            // Thin floors front-cull so the receiving face is not in its own map.
            // Closed cubes write both faces: a top-down map otherwise stores the farther
            // bottom, which shrinks in perspective and leaves a lit ring at contact.
            graphicsDevice.RasterizerState = _shadows.CasterRaster(obj.Sprite is not null, worldBounds);
            bool closed = obj.Sprite is null && !ShadowProjection.IsThinCaster(worldBounds);
            effect.Parameters["CasterInset"]?.SetValue(closed ? closedInset : 0f);
            ResolveCaster(
                obj,
                slot,
                cameraPosition,
                pixelsPerUnit,
                out Matrix world,
                out VertexBuffer vertices,
                out IndexBuffer indices,
                out int primitives);
            effect.Parameters["World"]?.SetValue(world);
            effect.Parameters["WorldInverseTranspose"]?.SetValue(WorldInverseTranspose(world));
            effect.Parameters["LightWorldViewProjection"]?.SetValue(world * lightViewProjection);
            DrawIndexed(graphicsDevice, effect, vertices, indices, primitives);
        }
    }

    private static Matrix WorldInverseTranspose(Matrix world) => Matrix.Transpose(Matrix.Invert(world));

    private void ResolveCaster(
        SceneObject obj,
        PreviewSlot slot,
        Vector3 cameraPosition,
        float pixelsPerUnit,
        out Matrix world,
        out VertexBuffer vertices,
        out IndexBuffer indices,
        out int primitives)
    {
        if (obj.Sprite is not null)
        {
            Vector3 scale = ObjectTransform.VisualScale(
                obj,
                slot.Status == PreviewStatus.Ready ? slot.PixelSize : null,
                pixelsPerUnit);
            world = ObjectTransform.WorldMatrix(obj, cameraPosition, scale, _drawObjects);
            vertices = _quadVertices;
            indices = _quadIndices;
            primitives = 2;
            return;
        }

        GpuMesh? mesh = slot.Status == PreviewStatus.Ready ? slot.Mesh : null;
        world = ObjectTransform.WorldMatrix(
            obj,
            cameraPosition,
            ObjectTransform.VisualScale(obj, null, 1f, slot.PipelineScale),
            _drawObjects);
        vertices = mesh?.Vertices ?? (obj.Shape == MeshShape.Sphere ? _sphereVertices : _cubeVertices);
        indices = mesh?.Indices ?? (obj.Shape == MeshShape.Sphere ? _sphereIndices : _cubeIndices);
        primitives = mesh?.PrimitiveCount ?? (obj.Shape == MeshShape.Sphere ? _spherePrimitives : 12);
    }

    private void DrawMesh(
        GraphicsDevice graphicsDevice,
        SceneObject obj,
        PreviewSlot slot,
        CustomPreview custom,
        Vector3 cameraPosition,
        Matrix view,
        Matrix projection,
        IReadOnlyList<SceneObject> objects,
        bool renderLights)
    {
        // Placeholders and glTF are CCW-wound. MonoGame's default cull keeps CW faces, which hid
        // the outside walls and showed the interior.
        graphicsDevice.RasterizerState = RasterizerState.CullClockwise;
        graphicsDevice.BlendState = BlendState.Opaque;
        graphicsDevice.DepthStencilState = DepthStencilState.Default;
        Matrix world = ObjectTransform.WorldMatrix(
            obj,
            cameraPosition,
            ObjectTransform.VisualScale(obj, null, 1f, slot.PipelineScale),
            _drawObjects);
        GpuMesh? mesh = slot.Status == PreviewStatus.Ready ? slot.Mesh : null;
        Vector3 diffuse = mesh is not null ? Vector3.One : PlaceholderTint(slot, MeshColor).ToVector3();
        Texture2D? texture = mesh?.Diffuse;
        VertexBuffer vertices = mesh?.Vertices ?? (obj.Shape == MeshShape.Sphere ? _sphereVertices : _cubeVertices);
        IndexBuffer indices = mesh?.Indices ?? (obj.Shape == MeshShape.Sphere ? _sphereIndices : _cubeIndices);
        int primitives = mesh?.PrimitiveCount ?? (obj.Shape == MeshShape.Sphere ? _spherePrimitives : 12);

        if (TryDrawCustom(graphicsDevice, custom, world, view, projection, diffuse, texture, vertices, indices, primitives, objects, cameraPosition, renderLights))
        {
            return;
        }

        if (renderLights && _shadows.Available && _shadows.Effect is Effect lighting)
        {
            lighting.Parameters["World"]?.SetValue(world);
            lighting.Parameters["View"]?.SetValue(view);
            lighting.Parameters["Projection"]?.SetValue(projection);
            Matrix inverse = Matrix.Invert(world);
            if (float.IsNaN(inverse.M11) || float.IsInfinity(inverse.M11))
            {
                inverse = Matrix.Identity;
            }

            lighting.Parameters["WorldInverseTranspose"]?.SetValue(Matrix.Transpose(inverse));
            lighting.Parameters["DiffuseColor"]?.SetValue(diffuse);
            lighting.Parameters["TextureEnabled"]?.SetValue(texture is not null ? 1f : 0f);
            lighting.Parameters["Texture"]?.SetValue(texture ?? _whiteAlbedo);
            BindAdditional(lighting, world);

            lighting.CurrentTechnique = lighting.Techniques["MeshLit"];
            DrawIndexed(graphicsDevice, lighting, vertices, indices, primitives, forceOpaque: true);
            return;
        }

        if (renderLights)
        {
            SceneLighting.Apply(_litEffect, objects, world.Translation, out _);
            _litEffect.LightingEnabled = true;
        }
        else
        {
            _litEffect.LightingEnabled = false;
        }

        _litEffect.World = world;
        _litEffect.View = view;
        _litEffect.Projection = projection;
        _litEffect.TextureEnabled = texture is not null;
        _litEffect.Texture = texture;
        _litEffect.DiffuseColor = diffuse;
        DrawIndexed(graphicsDevice, _litEffect, vertices, indices, primitives);
        _litEffect.Texture = null;
        _litEffect.TextureEnabled = false;
        _litEffect.LightingEnabled = true;
    }

    private void DrawSprite(
        GraphicsDevice graphicsDevice,
        SceneObject obj,
        PreviewSlot slot,
        CustomPreview custom,
        Vector3 cameraPosition,
        Matrix view,
        Matrix projection,
        float pixelsPerUnit,
        IReadOnlyList<SceneObject> objects,
        bool renderLights)
    {
        Vector3 scale = ObjectTransform.VisualScale(
            obj,
            slot.Status == PreviewStatus.Ready ? slot.PixelSize : null,
            pixelsPerUnit);
        Matrix world = ObjectTransform.WorldMatrix(obj, cameraPosition, scale, _drawObjects);
        _litEffect.World = world;
        _litEffect.LightingEnabled = false;

        Texture2D? texture = slot.Status == PreviewStatus.Ready ? slot.Texture : null;
        Vector3 diffuse = texture is not null ? Vector3.One : PlaceholderTint(slot, SpriteColor).ToVector3();
        if (TryDrawCustom(graphicsDevice, custom, world, view, projection, diffuse, texture, _quadVertices, _quadIndices, 2, objects, cameraPosition, renderLights))
        {
            _litEffect.LightingEnabled = true;
            return;
        }

        if (texture is not null)
        {
            _litEffect.TextureEnabled = true;
            _litEffect.Texture = texture;
            _litEffect.DiffuseColor = Vector3.One;
            DrawIndexed(graphicsDevice, _litEffect, _quadVertices, _quadIndices, 2);
            _litEffect.Texture = null;
            _litEffect.TextureEnabled = false;
            _litEffect.LightingEnabled = true;
            return;
        }

        _litEffect.TextureEnabled = false;
        _litEffect.DiffuseColor = diffuse;
        DrawIndexed(graphicsDevice, _litEffect, _quadVertices, _quadIndices, 2);
        _litEffect.LightingEnabled = true;
    }

    private static Color PlaceholderTint(PreviewSlot slot, Color assignedEmpty) => slot.Status switch
    {
        PreviewStatus.Failed => MissingColor,
        PreviewStatus.Pending => PendingColor,
        _ => assignedEmpty
    };

    private static SamplerState SamplerFor(SpriteFilter filter) =>
        filter == SpriteFilter.Linear ? SamplerState.LinearClamp : SamplerState.PointClamp;

    private void DrawSelection(
        GraphicsDevice graphicsDevice,
        SceneObject selected,
        PreviewSlot slot,
        Vector3 cameraPosition,
        float pixelsPerUnit)
    {
        Vector3 scale = ObjectTransform.VisualScale(
            selected,
            slot.Status == PreviewStatus.Ready ? slot.PixelSize : null,
            pixelsPerUnit,
            slot.PipelineScale);
        Vector3[] corners = ObjectTransform.WorldCorners(selected, cameraPosition, scale, slot.LocalBounds, _drawObjects);
        for (int i = 0; i < BoxEdges.Length; i++)
        {
            _selectionLines[i] = new VertexPositionColor(corners[BoxEdges[i]], SelectionColor);
        }

        graphicsDevice.RasterizerState = RasterizerState.CullNone;
        graphicsDevice.DepthStencilState = DepthStencilState.Default;

        foreach (EffectPass pass in _lineEffect.CurrentTechnique.Passes)
        {
            pass.Apply();
            graphicsDevice.DrawUserPrimitives(PrimitiveType.LineList, _selectionLines, 0, 12);
        }
    }

    private void DrawColliderWires(
        GraphicsDevice graphicsDevice,
        IReadOnlyList<SceneObject> objects,
        IReadOnlyList<string> selectedIds,
        ColliderEditTarget colliderEdit)
    {
        _colliderLines.Clear();
        for (int i = 0; i < objects.Count; i++)
        {
            SceneObject obj = objects[i];
            bool selected = ContainsId(selectedIds, obj.Id);
            Color color3 = ColliderTint(selected, colliderEdit == ColliderEditTarget.Collider);
            Color color2 = ColliderTint(selected, colliderEdit == ColliderEditTarget.Collider2D);
            ColliderGizmos.Append(_colliderLines, obj, objects, color3, color2);
        }

        if (_colliderLines.Count == 0)
        {
            return;
        }

        graphicsDevice.RasterizerState = RasterizerState.CullNone;
        graphicsDevice.DepthStencilState = DepthStencilState.Default;
        graphicsDevice.BlendState = BlendState.Opaque;
        foreach (EffectPass pass in _lineEffect.CurrentTechnique.Passes)
        {
            pass.Apply();
            graphicsDevice.DrawUserPrimitives(PrimitiveType.LineList, _colliderLines.ToArray(), 0, _colliderLines.Count / 2);
        }
    }

    private static Color ColliderTint(bool selected, bool editing) =>
        editing ? ColliderGizmos.EditColor : selected ? ColliderGizmos.SelectedColor : ColliderGizmos.WireColor;

    private static void DrawIndexed(
        GraphicsDevice graphicsDevice,
        Effect effect,
        VertexBuffer vertices,
        IndexBuffer indices,
        int primitiveCount,
        bool forceOpaque = false)
    {
        graphicsDevice.SetVertexBuffer(vertices);
        graphicsDevice.Indices = indices;

        foreach (EffectPass pass in effect.CurrentTechnique.Passes)
        {
            pass.Apply();
            if (forceOpaque)
            {
                graphicsDevice.BlendState = BlendState.Opaque;
                graphicsDevice.DepthStencilState = DepthStencilState.Default;
            }

            graphicsDevice.DrawIndexedPrimitives(PrimitiveType.TriangleList, 0, 0, primitiveCount);
        }
    }

    private static VertexBuffer CreateVertexBuffer(GraphicsDevice graphicsDevice, VertexPositionNormalTexture[] vertices)
    {
        VertexBuffer buffer = new(
            graphicsDevice,
            VertexPositionNormalTexture.VertexDeclaration,
            vertices.Length,
            BufferUsage.WriteOnly);
        buffer.SetData(vertices);
        return buffer;
    }

    private static IndexBuffer CreateIndexBuffer(GraphicsDevice graphicsDevice, short[] indices)
    {
        IndexBuffer buffer = new(graphicsDevice, IndexElementSize.SixteenBits, indices.Length, BufferUsage.WriteOnly);
        buffer.SetData(indices);
        return buffer;
    }

    private static void BuildCube(out VertexPositionNormalTexture[] vertices, out short[] indices)
    {
        // Unit cube centered on the origin (gizmo / collider share this pivot).
        Vector3 lbf = new(-0.5f, -0.5f, 0.5f);
        Vector3 rbf = new(0.5f, -0.5f, 0.5f);
        Vector3 rtf = new(0.5f, 0.5f, 0.5f);
        Vector3 ltf = new(-0.5f, 0.5f, 0.5f);
        Vector3 lbb = new(-0.5f, -0.5f, -0.5f);
        Vector3 rbb = new(0.5f, -0.5f, -0.5f);
        Vector3 rtb = new(0.5f, 0.5f, -0.5f);
        Vector3 ltb = new(-0.5f, 0.5f, -0.5f);

        List<VertexPositionNormalTexture> verts = new(24);
        List<short> inds = new(36);

        // Vertex names use +Z as "front". MonoGame Forward is −Z, so the ±Z faces take Backward/Forward.
        AddFace(verts, inds, lbf, rbf, rtf, ltf, Vector3.Backward);
        AddFace(verts, inds, rbb, lbb, ltb, rtb, Vector3.Forward);
        AddFace(verts, inds, lbb, lbf, ltf, ltb, Vector3.Left);
        AddFace(verts, inds, rbf, rbb, rtb, rtf, Vector3.Right);
        AddFace(verts, inds, ltf, rtf, rtb, ltb, Vector3.Up);
        AddFace(verts, inds, lbb, rbb, rbf, lbf, Vector3.Down);

        vertices = [.. verts];
        indices = [.. inds];
    }

    private static void BuildSphere(out VertexPositionNormalTexture[] vertices, out short[] indices)
    {
        const int slices = 16;
        const int stacks = 12;
        const float radius = 0.5f;
        Vector3 center = Vector3.Zero;

        List<VertexPositionNormalTexture> verts = new((stacks + 1) * (slices + 1));
        List<short> inds = new(stacks * slices * 6);

        for (int stack = 0; stack <= stacks; stack++)
        {
            float v = stack / (float)stacks;
            float phi = MathF.PI * v;
            float y = MathF.Cos(phi);
            float ring = MathF.Sin(phi);
            for (int slice = 0; slice <= slices; slice++)
            {
                float u = slice / (float)slices;
                float theta = MathF.Tau * u;
                Vector3 normal = new(ring * MathF.Sin(theta), y, ring * MathF.Cos(theta));
                verts.Add(new VertexPositionNormalTexture(center + normal * radius, normal, new Vector2(u, v)));
            }
        }

        int stride = slices + 1;
        for (int stack = 0; stack < stacks; stack++)
        {
            for (int slice = 0; slice < slices; slice++)
            {
                short a = (short)(stack * stride + slice);
                short b = (short)(a + 1);
                short c = (short)(a + stride);
                short d = (short)(c + 1);
                inds.Add(a);
                inds.Add(c);
                inds.Add(b);
                inds.Add(b);
                inds.Add(c);
                inds.Add(d);
            }
        }

        vertices = [.. verts];
        indices = [.. inds];
    }

    private static void BuildQuad(out VertexPositionNormalTexture[] vertices, out short[] indices)
    {
        // Quad in XY, facing local −Z (MonoGame Forward). V = 0 is the top of the texture.
        Vector3 n = Vector3.Forward;
        vertices =
        [
            new VertexPositionNormalTexture(new Vector3(-0.5f, -0.5f, 0f), n, new Vector2(0f, 1f)),
            new VertexPositionNormalTexture(new Vector3(0.5f, -0.5f, 0f), n, new Vector2(1f, 1f)),
            new VertexPositionNormalTexture(new Vector3(0.5f, 0.5f, 0f), n, new Vector2(1f, 0f)),
            new VertexPositionNormalTexture(new Vector3(-0.5f, 0.5f, 0f), n, new Vector2(0f, 0f))
        ];
        indices = [0, 1, 2, 0, 2, 3];
    }

    private bool TryDrawCustom(
        GraphicsDevice graphicsDevice,
        CustomPreview custom,
        Matrix world,
        Matrix view,
        Matrix projection,
        Vector3 diffuse,
        Texture2D? texture,
        VertexBuffer vertices,
        IndexBuffer indices,
        int primitiveCount,
        IReadOnlyList<SceneObject> objects,
        Vector3 eyePosition,
        bool lightingEnabled)
    {
        if (custom.Effect is null)
        {
            return false;
        }

        try
        {
            SceneLighting.ApplyCustom(
                custom.Effect,
                world,
                view,
                projection,
                diffuse,
                texture,
                custom.Maps,
                custom.Params,
                objects,
                eyePosition,
                lightingEnabled,
                _shadowObjects.AsSpan(0, _shadowLightCount));
            if (lightingEnabled)
            {
                _shadows.BindReceivers(
                    custom.Effect,
                    _shadowCameras,
                    _packedRects,
                    _shadowLightCount,
                    _shadowStrength);
                BindAdditional(custom.Effect, world);
            }
            else
            {
                _shadows.BindReceivers(custom.Effect, _shadowCameras, _packedRects, 0, 0f);
            }

            DrawIndexed(graphicsDevice, custom.Effect, vertices, indices, primitiveCount);
            return true;
        }
        catch (Exception exception)
        {
            custom.OnGpuError?.Invoke(exception.Message);
            return false;
        }
    }

    private void DrawLightMarkers(GraphicsDevice graphicsDevice, IReadOnlyList<SceneObject> objects)
    {
        graphicsDevice.DepthStencilState = DepthStencilState.Default;
        graphicsDevice.BlendState = BlendState.Opaque;
        graphicsDevice.RasterizerState = RasterizerState.CullNone;
        List<VertexPositionColor> lines = [];
        for (int i = 0; i < objects.Count; i++)
        {
            SceneObject obj = objects[i];
            if (!obj.Render.Visible || !SceneLights.IsLight(obj))
            {
                continue;
            }

            LightData data = obj.Light ?? new LightData();
            Color color = new(
                MathHelper.Clamp(data.Color.X * data.Intensity, 0f, 1f),
                MathHelper.Clamp(data.Color.Y * data.Intensity, 0f, 1f),
                MathHelper.Clamp(data.Color.Z * data.Intensity, 0f, 1f));
            Vector3 origin = ObjectTransform.WorldTranslation(obj, objects);
            const float s = 0.25f;
            lines.Add(new VertexPositionColor(origin + new Vector3(-s, 0f, 0f), color));
            lines.Add(new VertexPositionColor(origin + new Vector3(s, 0f, 0f), color));
            lines.Add(new VertexPositionColor(origin + new Vector3(0f, -s, 0f), color));
            lines.Add(new VertexPositionColor(origin + new Vector3(0f, s, 0f), color));
            lines.Add(new VertexPositionColor(origin + new Vector3(0f, 0f, -s), color));
            lines.Add(new VertexPositionColor(origin + new Vector3(0f, 0f, s), color));
            if (data.Kind == SceneLightKind.Point)
            {
                continue;
            }

            LightAxes(obj, objects, out origin, out Vector3 dir, out Vector3 right, out Vector3 up);
            if (data.Kind == SceneLightKind.Spot)
            {
                float range = MathF.Max(data.Range, 0.1f);
                lines.Add(new VertexPositionColor(origin, color));
                lines.Add(new VertexPositionColor(origin + dir * range, color));
                float outer = data.OuterConeDegrees;
                float inner = data.InnerConeDegrees;
                SpotLightMarker.Append(lines, origin, dir, right, up, range, outer, color);
                if (inner + 0.25f < outer)
                {
                    Color innerColor = Color.Lerp(color, Color.White, 0.4f);
                    SpotLightMarker.Append(lines, origin, dir, right, up, range, inner, innerColor);
                }

                continue;
            }

            lines.Add(new VertexPositionColor(origin, color));
            lines.Add(new VertexPositionColor(origin + dir * 1.5f, color));
        }

        if (lines.Count == 0)
        {
            return;
        }

        foreach (EffectPass pass in _lineEffect.CurrentTechnique.Passes)
        {
            pass.Apply();
            graphicsDevice.DrawUserPrimitives(PrimitiveType.LineList, lines.ToArray(), 0, lines.Count / 2);
        }
    }

    private static void LightAxes(
        SceneObject obj,
        IReadOnlyList<SceneObject> objects,
        out Vector3 origin,
        out Vector3 dir,
        out Vector3 right,
        out Vector3 up)
    {
        Matrix world = ObjectTransform.AuthoredWorldMatrix(obj, objects);
        if (!world.Decompose(out _, out Quaternion rotation, out origin))
        {
            origin = world.Translation;
            rotation = Quaternion.Identity;
        }

        Matrix orient = Matrix.CreateFromQuaternion(rotation);
        dir = Vector3.TransformNormal(Vector3.Down, orient);
        right = Vector3.TransformNormal(Vector3.Right, orient);
        if (dir.LengthSquared() < 1e-8f)
        {
            dir = Vector3.Down;
        }
        else
        {
            dir.Normalize();
        }

        right -= dir * Vector3.Dot(right, dir);
        if (right.LengthSquared() < 1e-8f)
        {
            right = Vector3.Cross(MathF.Abs(dir.Y) > 0.94f ? Vector3.Backward : Vector3.Up, dir);
        }

        right.Normalize();
        up = Vector3.Cross(dir, right);
        if (up.LengthSquared() < 1e-8f)
        {
            up = Vector3.Forward;
        }
        else
        {
            up.Normalize();
        }
    }

    private void DrawCameraMarkers(GraphicsDevice graphicsDevice, IReadOnlyList<SceneObject> objects)
    {
        graphicsDevice.DepthStencilState = DepthStencilState.Default;
        graphicsDevice.BlendState = BlendState.Opaque;
        graphicsDevice.RasterizerState = RasterizerState.CullNone;
        List<VertexPositionColor> lines = [];
        for (int i = 0; i < objects.Count; i++)
        {
            SceneObject obj = objects[i];
            if (!obj.Render.Visible || !SceneCameras.IsCamera(obj))
            {
                continue;
            }

            Color color = SceneCameras.IsMain(obj) ? new Color(250, 220, 80) : new Color(80, 200, 230);
            Matrix world = ObjectTransform.AuthoredWorldMatrix(obj, objects);
            if (!world.Decompose(out _, out Quaternion rotation, out Vector3 eye))
            {
                eye = world.Translation;
                rotation = Quaternion.Identity;
            }

            Matrix orient = Matrix.CreateFromQuaternion(rotation);
            Vector3 look = Vector3.TransformNormal(Vector3.Forward, orient);
            Vector3 up = Vector3.TransformNormal(Vector3.Up, orient);
            Vector3 right = Vector3.TransformNormal(Vector3.Right, orient);
            if (look.LengthSquared() < 1e-8f)
            {
                look = Vector3.Forward;
            }
            else
            {
                look.Normalize();
            }

            if (up.LengthSquared() < 1e-8f)
            {
                up = Vector3.Up;
            }
            else
            {
                up.Normalize();
            }

            if (right.LengthSquared() < 1e-8f)
            {
                right = Vector3.Right;
            }
            else
            {
                right.Normalize();
            }

            const float s = 0.18f;
            lines.Add(new VertexPositionColor(eye + new Vector3(-s, 0f, 0f), color));
            lines.Add(new VertexPositionColor(eye + new Vector3(s, 0f, 0f), color));
            lines.Add(new VertexPositionColor(eye + new Vector3(0f, -s, 0f), color));
            lines.Add(new VertexPositionColor(eye + new Vector3(0f, s, 0f), color));
            lines.Add(new VertexPositionColor(eye + new Vector3(0f, 0f, -s), color));
            lines.Add(new VertexPositionColor(eye + new Vector3(0f, 0f, s), color));
            lines.Add(new VertexPositionColor(eye, color));
            lines.Add(new VertexPositionColor(eye + look * 1.2f, color));

            float fov = MathHelper.ToRadians(Math.Clamp(obj.Camera?.FovDegrees ?? SceneCameras.DefaultFovDegrees, 1f, 179f));
            float dist = GridRenderer.CameraFrustumDepth;
            float halfH = MathF.Tan(fov * 0.5f) * dist;
            float halfW = halfH * 1.4f;
            Vector3 center = eye + look * dist;
            Vector3 tl = center + up * halfH - right * halfW;
            Vector3 tr = center + up * halfH + right * halfW;
            Vector3 bl = center - up * halfH - right * halfW;
            Vector3 br = center - up * halfH + right * halfW;
            lines.Add(new VertexPositionColor(eye, color));
            lines.Add(new VertexPositionColor(tl, color));
            lines.Add(new VertexPositionColor(eye, color));
            lines.Add(new VertexPositionColor(tr, color));
            lines.Add(new VertexPositionColor(eye, color));
            lines.Add(new VertexPositionColor(bl, color));
            lines.Add(new VertexPositionColor(eye, color));
            lines.Add(new VertexPositionColor(br, color));
            lines.Add(new VertexPositionColor(tl, color));
            lines.Add(new VertexPositionColor(tr, color));
            lines.Add(new VertexPositionColor(tr, color));
            lines.Add(new VertexPositionColor(br, color));
            lines.Add(new VertexPositionColor(br, color));
            lines.Add(new VertexPositionColor(bl, color));
            lines.Add(new VertexPositionColor(bl, color));
            lines.Add(new VertexPositionColor(tl, color));
        }

        if (lines.Count == 0)
        {
            return;
        }

        foreach (EffectPass pass in _lineEffect.CurrentTechnique.Passes)
        {
            pass.Apply();
            graphicsDevice.DrawUserPrimitives(PrimitiveType.LineList, lines.ToArray(), 0, lines.Count / 2);
        }
    }

    private static void AddFace(
        List<VertexPositionNormalTexture> vertices,
        List<short> indices,
        Vector3 a,
        Vector3 b,
        Vector3 c,
        Vector3 d,
        Vector3 normal)
    {
        short start = (short)vertices.Count;
        vertices.Add(new VertexPositionNormalTexture(a, normal, Vector2.Zero));
        vertices.Add(new VertexPositionNormalTexture(b, normal, Vector2.UnitX));
        vertices.Add(new VertexPositionNormalTexture(c, normal, Vector2.One));
        vertices.Add(new VertexPositionNormalTexture(d, normal, Vector2.UnitY));
        indices.Add(start);
        indices.Add((short)(start + 1));
        indices.Add((short)(start + 2));
        indices.Add(start);
        indices.Add((short)(start + 2));
        indices.Add((short)(start + 3));
    }

    private static bool ContainsId(IReadOnlyList<string> ids, string id)
    {
        for (int i = 0; i < ids.Count; i++)
        {
            if (ids[i] == id)
            {
                return true;
            }
        }

        return false;
    }
}
