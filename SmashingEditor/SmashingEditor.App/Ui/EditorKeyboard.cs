using System.Reflection;
using System.Runtime.InteropServices;
using Microsoft.Xna.Framework.Input;

namespace SmashingEditor.App;

/// <summary>
/// Keyboard state from SDL scancodes (physical keys). MonoGame DesktopGL translates
/// SDL keycodes through a US-ASCII table, so a Ukrainian layout at window creation
/// reports letter shortcuts as <see cref="Keys.None"/>; Linux SDL also freezes that
/// keycode map until restart. Typing still uses <c>Window.TextInput</c>.
/// </summary>
internal static class EditorKeyboard
{
    private const int ScancodeCount = 512;

    private static readonly Keys[] Scancodes = CreateScancodeMap();
    private static readonly GetKeyboardStateDelegate? NativeGetState = BindGetKeyboardState();

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate IntPtr GetKeyboardStateDelegate(out int numkeys);

    public static Keys KeyFromScancode(int scancode) =>
        scancode >= 0 && scancode < Scancodes.Length ? Scancodes[scancode] : Keys.None;

    public static KeyboardState GetState()
    {
        if (NativeGetState is null)
        {
            return Keyboard.GetState();
        }

        IntPtr data = NativeGetState(out int count);
        if (data == IntPtr.Zero || count <= 0)
        {
            return Keyboard.GetState();
        }

        int n = Math.Min(count, ScancodeCount);
        Span<Keys> pressed = stackalloc Keys[32];
        int used = 0;
        bool caps = false;
        bool num = false;
        unsafe
        {
            byte* state = (byte*)data;
            for (int i = 0; i < n; i++)
            {
                if (state[i] == 0)
                {
                    continue;
                }

                Keys key = Scancodes[i];
                if (key == Keys.None)
                {
                    continue;
                }

                if (key == Keys.CapsLock)
                {
                    caps = true;
                }

                if (key == Keys.NumLock)
                {
                    num = true;
                }

                if (used < pressed.Length)
                {
                    pressed[used++] = key;
                }
            }
        }

        return new KeyboardState(pressed[..used].ToArray(), caps, num);
    }

    private static GetKeyboardStateDelegate? BindGetKeyboardState()
    {
        foreach (string name in LibraryNames())
        {
            if (TryBind(name, out GetKeyboardStateDelegate? bound))
            {
                return bound;
            }
        }

        return null;
    }

    private static bool TryBind(string name, out GetKeyboardStateDelegate? bound)
    {
        bound = null;
        IntPtr lib = IntPtr.Zero;
        try
        {
            if (!NativeLibrary.TryLoad(name, out lib)
                && !NativeLibrary.TryLoad(
                    name,
                    Assembly.GetExecutingAssembly(),
                    DllImportSearchPath.SafeDirectories | DllImportSearchPath.AssemblyDirectory,
                    out lib))
            {
                string beside = Path.Combine(AppContext.BaseDirectory, name);
                if (!NativeLibrary.TryLoad(beside, out lib))
                {
                    return false;
                }
            }

            if (!NativeLibrary.TryGetExport(lib, "SDL_GetKeyboardState", out IntPtr fn) || fn == IntPtr.Zero)
            {
                return false;
            }

            bound = Marshal.GetDelegateForFunctionPointer<GetKeyboardStateDelegate>(fn);
            return true;
        }
        catch (DllNotFoundException)
        {
            return false;
        }
        catch (EntryPointNotFoundException)
        {
            return false;
        }
    }

    private static IEnumerable<string> LibraryNames()
    {
        if (OperatingSystem.IsWindows())
        {
            yield return "SDL2.dll";
            yield return "SDL2";
            yield break;
        }

        if (OperatingSystem.IsMacOS())
        {
            yield return "libSDL2-2.0.0.dylib";
            yield return "libSDL2.dylib";
            yield break;
        }

        yield return "libSDL2-2.0.so.0";
        yield return "libSDL2-2.0.so";
        yield return "SDL2";
    }

    private static Keys[] CreateScancodeMap()
    {
        Keys[] map = new Keys[ScancodeCount];
        for (int i = 0; i < 26; i++)
        {
            map[4 + i] = Keys.A + i;
        }

        for (int i = 0; i < 9; i++)
        {
            map[30 + i] = Keys.D1 + i;
        }

        map[39] = Keys.D0;
        map[40] = Keys.Enter;
        map[41] = Keys.Escape;
        map[42] = Keys.Back;
        map[43] = Keys.Tab;
        map[44] = Keys.Space;
        map[45] = Keys.OemMinus;
        map[46] = Keys.OemPlus;
        map[47] = Keys.OemOpenBrackets;
        map[48] = Keys.OemCloseBrackets;
        map[49] = Keys.OemPipe;
        map[51] = Keys.OemSemicolon;
        map[52] = Keys.OemQuotes;
        map[53] = Keys.OemTilde;
        map[54] = Keys.OemComma;
        map[55] = Keys.OemPeriod;
        map[56] = Keys.OemQuestion;
        map[57] = Keys.CapsLock;
        for (int i = 0; i < 12; i++)
        {
            map[58 + i] = Keys.F1 + i;
        }

        map[70] = Keys.PrintScreen;
        map[71] = Keys.Scroll;
        map[72] = Keys.Pause;
        map[73] = Keys.Insert;
        map[74] = Keys.Home;
        map[75] = Keys.PageUp;
        map[76] = Keys.Delete;
        map[77] = Keys.End;
        map[78] = Keys.PageDown;
        map[79] = Keys.Right;
        map[80] = Keys.Left;
        map[81] = Keys.Down;
        map[82] = Keys.Up;
        map[83] = Keys.NumLock;
        map[84] = Keys.Divide;
        map[85] = Keys.Multiply;
        map[86] = Keys.Subtract;
        map[87] = Keys.Add;
        map[88] = Keys.Enter;
        for (int i = 0; i < 9; i++)
        {
            map[89 + i] = Keys.NumPad1 + i;
        }

        map[98] = Keys.NumPad0;
        map[99] = Keys.Decimal;
        map[224] = Keys.LeftControl;
        map[225] = Keys.LeftShift;
        map[226] = Keys.LeftAlt;
        map[227] = Keys.LeftWindows;
        map[228] = Keys.RightControl;
        map[229] = Keys.RightShift;
        map[230] = Keys.RightAlt;
        map[231] = Keys.RightWindows;
        return map;
    }
}
