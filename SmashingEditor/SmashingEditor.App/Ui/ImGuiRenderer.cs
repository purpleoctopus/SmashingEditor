using System.Runtime.InteropServices;
using ImGuiNET;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Microsoft.Xna.Framework.Input;

namespace SmashingEditor.App;

/// <summary>
/// MonoGame renderer for ImGui.NET. Adapted from the ImGui.NET XNA sample
/// (https://github.com/ImGuiNET/ImGui.NET, MIT).
/// </summary>
internal sealed class ImGuiRenderer : IDisposable
{
    private const float WheelDelta = 120f;

    private readonly Game _game;
    private readonly GraphicsDevice _graphicsDevice;
    private readonly RasterizerState _rasterizerState;
    private readonly Dictionary<IntPtr, Texture2D> _textures = [];
    private readonly Keys[] _allKeys = Enum.GetValues<Keys>();

    private BasicEffect? _effect;
    private byte[] _vertexData = [];
    private DynamicVertexBuffer? _vertexBuffer;
    private int _vertexBufferSize;
    private byte[] _indexData = [];
    private DynamicIndexBuffer? _indexBuffer;
    private int _indexBufferSize;
    private int _textureId;
    private IntPtr? _fontTextureId;
    private int _scrollWheelValue;
    private int _horizontalScrollWheelValue;
    private bool _disposed;

    public ImGuiRenderer(Game game, bool persistLayout = true)
    {
        _game = game ?? throw new ArgumentNullException(nameof(game));
        _graphicsDevice = game.GraphicsDevice;

        IntPtr context = ImGui.CreateContext();
        ImGui.SetCurrentContext(context);
        ImGui.StyleColorsDark();

        ImGuiIOPtr io = ImGui.GetIO();
        io.ConfigFlags |= ImGuiConfigFlags.DockingEnable;
        unsafe
        {
            io.NativePtr->IniFilename = null;
        }

        if (persistLayout && File.Exists(EditorSettingsStore.IniPath))
        {
            ImGui.LoadIniSettingsFromDisk(EditorSettingsStore.IniPath);
        }

        _rasterizerState = new RasterizerState
        {
            CullMode = CullMode.None,
            DepthBias = 0,
            FillMode = FillMode.Solid,
            MultiSampleAntiAlias = false,
            ScissorTestEnable = true,
            SlopeScaleDepthBias = 0
        };
    }

    public bool WantCaptureKeyboard => ImGui.GetIO().WantCaptureKeyboard;

    public bool WantCaptureMouse => ImGui.GetIO().WantCaptureMouse;

    public bool WantTextInput => ImGui.GetIO().WantTextInput;

    public void AddInputCharacter(char character)
    {
        if (character is '\t' or '\0')
        {
            return;
        }

        ImGui.GetIO().AddInputCharacter(character);
    }

    public unsafe void RebuildFontAtlas()
    {
        ImGuiIOPtr io = ImGui.GetIO();
        io.Fonts.GetTexDataAsRGBA32(out byte* pixelData, out int width, out int height, out int bytesPerPixel);

        byte[] pixels = new byte[width * height * bytesPerPixel];
        Marshal.Copy((IntPtr)pixelData, pixels, 0, pixels.Length);

        Texture2D texture = new(_graphicsDevice, width, height, false, SurfaceFormat.Color);
        texture.SetData(pixels);

        if (_fontTextureId is IntPtr previous && _textures.Remove(previous, out Texture2D? old))
        {
            old.Dispose();
        }

        _fontTextureId = BindTexture(texture);
        io.Fonts.SetTexID(_fontTextureId.Value);
        io.Fonts.ClearTexData();
    }

    public IntPtr BindTexture(Texture2D texture)
    {
        IntPtr id = new(_textureId++);
        _textures.Add(id, texture);
        return id;
    }

    public void BeforeLayout(GameTime gameTime)
    {
        ImGui.GetIO().DeltaTime = (float)gameTime.ElapsedGameTime.TotalSeconds;
        UpdateInput();
        ImGui.NewFrame();
    }

    public void AfterLayout()
    {
        ImGui.Render();
        unsafe
        {
            RenderDrawData(ImGui.GetDrawData());
        }
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _vertexBuffer?.Dispose();
        _indexBuffer?.Dispose();
        _effect?.Dispose();
        _rasterizerState.Dispose();
        if (_fontTextureId is IntPtr fontId && _textures.Remove(fontId, out Texture2D? font))
        {
            font.Dispose();
        }

        _disposed = true;
    }

    public void SaveIni(string path)
    {
        string? directory = Path.GetDirectoryName(Path.GetFullPath(path));
        if (directory is not null)
        {
            Directory.CreateDirectory(directory);
        }

        ImGui.SaveIniSettingsToDisk(path);
    }

    private void UpdateInput()
    {
        if (!_game.IsActive)
        {
            return;
        }

        ImGuiIOPtr io = ImGui.GetIO();
        MouseState mouse = Mouse.GetState();
        KeyboardState keyboard = EditorKeyboard.GetState();

        io.AddMousePosEvent(mouse.X, mouse.Y);
        io.AddMouseButtonEvent(0, mouse.LeftButton == ButtonState.Pressed);
        io.AddMouseButtonEvent(1, mouse.RightButton == ButtonState.Pressed);
        io.AddMouseButtonEvent(2, mouse.MiddleButton == ButtonState.Pressed);
        io.AddMouseButtonEvent(3, mouse.XButton1 == ButtonState.Pressed);
        io.AddMouseButtonEvent(4, mouse.XButton2 == ButtonState.Pressed);
        io.AddMouseWheelEvent(
            (mouse.HorizontalScrollWheelValue - _horizontalScrollWheelValue) / WheelDelta,
            (mouse.ScrollWheelValue - _scrollWheelValue) / WheelDelta);
        _scrollWheelValue = mouse.ScrollWheelValue;
        _horizontalScrollWheelValue = mouse.HorizontalScrollWheelValue;

        foreach (Keys key in _allKeys)
        {
            if (TryMapKey(key, out ImGuiKey mapped))
            {
                io.AddKeyEvent(mapped, keyboard.IsKeyDown(key));
            }
        }

        io.DisplaySize = new System.Numerics.Vector2(
            _graphicsDevice.PresentationParameters.BackBufferWidth,
            _graphicsDevice.PresentationParameters.BackBufferHeight);
        io.DisplayFramebufferScale = System.Numerics.Vector2.One;
    }

    private static bool TryMapKey(Keys key, out ImGuiKey mapped)
    {
        if (key == Keys.None)
        {
            mapped = ImGuiKey.None;
            return true;
        }

        mapped = key switch
        {
            Keys.Back => ImGuiKey.Backspace,
            Keys.Tab => ImGuiKey.Tab,
            Keys.Enter => ImGuiKey.Enter,
            Keys.CapsLock => ImGuiKey.CapsLock,
            Keys.Escape => ImGuiKey.Escape,
            Keys.Space => ImGuiKey.Space,
            Keys.PageUp => ImGuiKey.PageUp,
            Keys.PageDown => ImGuiKey.PageDown,
            Keys.End => ImGuiKey.End,
            Keys.Home => ImGuiKey.Home,
            Keys.Left => ImGuiKey.LeftArrow,
            Keys.Right => ImGuiKey.RightArrow,
            Keys.Up => ImGuiKey.UpArrow,
            Keys.Down => ImGuiKey.DownArrow,
            Keys.Insert => ImGuiKey.Insert,
            Keys.Delete => ImGuiKey.Delete,
            >= Keys.D0 and <= Keys.D9 => ImGuiKey._0 + (key - Keys.D0),
            >= Keys.A and <= Keys.Z => ImGuiKey.A + (key - Keys.A),
            >= Keys.NumPad0 and <= Keys.NumPad9 => ImGuiKey.Keypad0 + (key - Keys.NumPad0),
            Keys.Multiply => ImGuiKey.KeypadMultiply,
            Keys.Add => ImGuiKey.KeypadAdd,
            Keys.Subtract => ImGuiKey.KeypadSubtract,
            Keys.Decimal => ImGuiKey.KeypadDecimal,
            Keys.Divide => ImGuiKey.KeypadDivide,
            >= Keys.F1 and <= Keys.F12 => ImGuiKey.F1 + (key - Keys.F1),
            Keys.LeftShift or Keys.RightShift => ImGuiKey.ModShift,
            Keys.LeftControl or Keys.RightControl => ImGuiKey.ModCtrl,
            Keys.LeftAlt or Keys.RightAlt => ImGuiKey.ModAlt,
            Keys.OemSemicolon => ImGuiKey.Semicolon,
            Keys.OemPlus => ImGuiKey.Equal,
            Keys.OemComma => ImGuiKey.Comma,
            Keys.OemMinus => ImGuiKey.Minus,
            Keys.OemPeriod => ImGuiKey.Period,
            Keys.OemQuestion => ImGuiKey.Slash,
            Keys.OemTilde => ImGuiKey.GraveAccent,
            Keys.OemOpenBrackets => ImGuiKey.LeftBracket,
            Keys.OemCloseBrackets => ImGuiKey.RightBracket,
            Keys.OemPipe => ImGuiKey.Backslash,
            Keys.OemQuotes => ImGuiKey.Apostrophe,
            _ => ImGuiKey.None
        };

        return mapped != ImGuiKey.None;
    }

    private void RenderDrawData(ImDrawDataPtr drawData)
    {
        Viewport lastViewport = _graphicsDevice.Viewport;
        Rectangle lastScissor = _graphicsDevice.ScissorRectangle;
        RasterizerState lastRasterizer = _graphicsDevice.RasterizerState;
        DepthStencilState lastDepth = _graphicsDevice.DepthStencilState;
        BlendState lastBlend = _graphicsDevice.BlendState;
        Color lastBlendFactor = _graphicsDevice.BlendFactor;

        _graphicsDevice.BlendFactor = Color.White;
        _graphicsDevice.BlendState = BlendState.NonPremultiplied;
        _graphicsDevice.RasterizerState = _rasterizerState;
        _graphicsDevice.DepthStencilState = DepthStencilState.DepthRead;
        _graphicsDevice.Viewport = new Viewport(
            0,
            0,
            _graphicsDevice.PresentationParameters.BackBufferWidth,
            _graphicsDevice.PresentationParameters.BackBufferHeight);

        drawData.ScaleClipRects(ImGui.GetIO().DisplayFramebufferScale);
        UpdateBuffers(drawData);
        if (drawData.TotalVtxCount > 0)
        {
            RenderCommandLists(drawData);
        }

        _graphicsDevice.Viewport = lastViewport;
        _graphicsDevice.ScissorRectangle = lastScissor;
        _graphicsDevice.RasterizerState = lastRasterizer;
        _graphicsDevice.DepthStencilState = lastDepth;
        _graphicsDevice.BlendState = lastBlend;
        _graphicsDevice.BlendFactor = lastBlendFactor;
    }

    private unsafe void UpdateBuffers(ImDrawDataPtr drawData)
    {
        if (drawData.TotalVtxCount == 0)
        {
            return;
        }

        if (drawData.TotalVtxCount > _vertexBufferSize)
        {
            _vertexBuffer?.Dispose();
            _vertexBufferSize = (int)(drawData.TotalVtxCount * 1.5f);
            _vertexBuffer = new DynamicVertexBuffer(_graphicsDevice, DrawVertDeclaration.Declaration, _vertexBufferSize, BufferUsage.None);
            _vertexData = new byte[_vertexBufferSize * DrawVertDeclaration.Size];
        }

        if (drawData.TotalIdxCount > _indexBufferSize)
        {
            _indexBuffer?.Dispose();
            _indexBufferSize = (int)(drawData.TotalIdxCount * 1.5f);
            _indexBuffer = new DynamicIndexBuffer(_graphicsDevice, IndexElementSize.SixteenBits, _indexBufferSize, BufferUsage.None);
            _indexData = new byte[_indexBufferSize * sizeof(ushort)];
        }

        int vtxOffset = 0;
        int idxOffset = 0;
        for (int n = 0; n < drawData.CmdListsCount; n++)
        {
            ImDrawListPtr cmdList = drawData.CmdLists[n];
            fixed (void* vtxDst = &_vertexData[vtxOffset * DrawVertDeclaration.Size])
            fixed (void* idxDst = &_indexData[idxOffset * sizeof(ushort)])
            {
                Buffer.MemoryCopy(
                    (void*)cmdList.VtxBuffer.Data,
                    vtxDst,
                    _vertexData.Length,
                    cmdList.VtxBuffer.Size * DrawVertDeclaration.Size);
                Buffer.MemoryCopy(
                    (void*)cmdList.IdxBuffer.Data,
                    idxDst,
                    _indexData.Length,
                    cmdList.IdxBuffer.Size * sizeof(ushort));
            }

            vtxOffset += cmdList.VtxBuffer.Size;
            idxOffset += cmdList.IdxBuffer.Size;
        }

        _vertexBuffer!.SetData(_vertexData, 0, drawData.TotalVtxCount * DrawVertDeclaration.Size, SetDataOptions.Discard);
        _indexBuffer!.SetData(_indexData, 0, drawData.TotalIdxCount * sizeof(ushort), SetDataOptions.Discard);
    }

    private void RenderCommandLists(ImDrawDataPtr drawData)
    {
        _graphicsDevice.SetVertexBuffer(_vertexBuffer);
        _graphicsDevice.Indices = _indexBuffer;

        int vtxOffset = 0;
        int idxOffset = 0;
        for (int n = 0; n < drawData.CmdListsCount; n++)
        {
            ImDrawListPtr cmdList = drawData.CmdLists[n];
            for (int cmdi = 0; cmdi < cmdList.CmdBuffer.Size; cmdi++)
            {
                ImDrawCmdPtr drawCmd = cmdList.CmdBuffer[cmdi];
                if (drawCmd.ElemCount == 0)
                {
                    continue;
                }

                if (!_textures.TryGetValue(drawCmd.TextureId, out Texture2D? texture))
                {
                    throw new InvalidOperationException($"ImGui texture id '{drawCmd.TextureId}' is not bound.");
                }

                _graphicsDevice.ScissorRectangle = new Rectangle(
                    (int)drawCmd.ClipRect.X,
                    (int)drawCmd.ClipRect.Y,
                    (int)(drawCmd.ClipRect.Z - drawCmd.ClipRect.X),
                    (int)(drawCmd.ClipRect.W - drawCmd.ClipRect.Y));

                Effect effect = UpdateEffect(texture);
                foreach (EffectPass pass in effect.CurrentTechnique.Passes)
                {
                    pass.Apply();
                    _graphicsDevice.DrawIndexedPrimitives(
                        PrimitiveType.TriangleList,
                        (int)drawCmd.VtxOffset + vtxOffset,
                        (int)drawCmd.IdxOffset + idxOffset,
                        (int)drawCmd.ElemCount / 3);
                }
            }

            vtxOffset += cmdList.VtxBuffer.Size;
            idxOffset += cmdList.IdxBuffer.Size;
        }
    }

    private Effect UpdateEffect(Texture2D texture)
    {
        ImGuiIOPtr io = ImGui.GetIO();
        _effect ??= new BasicEffect(_graphicsDevice);
        _effect.World = Matrix.Identity;
        _effect.View = Matrix.Identity;
        _effect.Projection = Matrix.CreateOrthographicOffCenter(0f, io.DisplaySize.X, io.DisplaySize.Y, 0f, -1f, 1f);
        _effect.TextureEnabled = true;
        _effect.Texture = texture;
        _effect.VertexColorEnabled = true;
        return _effect;
    }
}
